#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ArenaCardDiy.Core;
using CardDiy.Core;
using Proto;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 局内实时卡面渲染钩子：
    ///   - 拦截 TranslateUtil.GetCardNameTranslate / GetCardDescTranslate，避免非中文语言或缺词条时回退空白；
    ///   - Postfix 挂接 CardItem.ApplyCardFace 与 CardItem.LoadIcon，将自定义 PNG 立绘、缩放/偏移裁剪、
    ///     5 档品质边框/全卡流光材质、富文本词条配色与 6 字竖排卡名实时应用到手牌/棋盘/图鉴/详情/战斗卡面上；
    ///   - 对象池安全：CardItem 被复用于原版卡牌时自动还原流光材质与自定义立绘缩放偏移，零串图。
    /// </summary>
    public sealed class CustomCardVisualHooks
    {
        const string CustomArtTagName = "YxArenaCustomArtState";

        readonly ModContext _ctx;
        readonly CustomCardRegistry _registry;
        readonly CardDiyBridge _cardDiy;

        static FieldInfo s_fiIconImage;
        static FieldInfo s_fiLevelBg;
        static FieldInfo s_fiFaceFlash;
        static FieldInfo s_fiNameLabel;
        static FieldInfo s_fiDescLabel;
        static bool s_fieldsProbed;

        public CustomCardVisualHooks(ModContext ctx, CustomCardRegistry registry, CardDiyBridge cardDiy)
        {
            _ctx = ctx;
            _registry = registry;
            _cardDiy = cardDiy;
        }

        public void Install()
        {
            _ctx.Hooks.TryPrefix("TranslateUtil", "GetCardNameTranslate", 1, OnGetCardName);
            _ctx.Hooks.TryPrefix("TranslateUtil", "GetCardDescTranslate", 2, OnGetCardDesc);
            _ctx.Hooks.TryPostfix("CardItem", "ApplyCardFace", 4, OnApplyCardFacePostfix);
            _ctx.Hooks.TryPostfix("CardItem", "LoadIcon", 2, OnLoadIconPostfix);
            _ctx.Hooks.TryPostfix("CardItem", "RefreshDescription", 0, OnRefreshDescriptionPostfix);
            _ctx.Hooks.TryPostfix("ConfigManager", "GetCardConfigsAllRarity", 1, OnGetCardConfigsAllRarityPostfix);
        }

        /// <summary>
        /// 保证双击预览（CardDetailPanel）查询自定义卡牌三档星级时严格按 1级 → 2级 → 3级升序排列，
        /// 彻底避免 Dictionary 槽位顺序波动导致星级倒序。
        /// </summary>
        void OnGetCardConfigsAllRarityPostfix(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return;
            int cardId = (int)h.Args[0];
            if (!PlayableCard.IsCustomCardId(cardId)) return;
            List<CardConfig> list = h.Result as List<CardConfig>;
            if (list == null || list.Count <= 1) return;

            // 简单稳定的插入排序（最多 3 项，零闭包、零泛型比较器，100% ILRuntime 安全）
            for (int i = 1; i < list.Count; i++)
            {
                CardConfig key = list[i];
                if (key == null) continue;
                int j = i - 1;
                while (j >= 0 && list[j] != null && list[j].rarity > key.rarity)
                {
                    list[j + 1] = list[j];
                    j--;
                }
                list[j + 1] = key;
            }
        }

        bool OnGetCardName(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return true;
            int cardId = (int)h.Args[0];
            if (!PlayableCard.IsCustomCardId(cardId)) return true;
            PlayableCard card = _registry.FindByRuntimeCardId(cardId);
            if (card == null) return true;
            h.Skip(card.Visual.GetDisplayName());
            return false;
        }

        bool OnGetCardDesc(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return true;
            int cardId = (int)h.Args[0];
            if (!PlayableCard.IsCustomCardId(cardId)) return true;
            PlayableCard card = _registry.FindByRuntimeCardId(cardId);
            if (card == null) return true;
            int star = PlayableCard.ExtractStar(cardId);
            h.Skip(DiyRichText.FormatPreviewForStar(card.Visual, star));
            return false;
        }

        void OnApplyCardFacePostfix(HookContext h)
        {
            CardItem item = h.Instance as CardItem;
            if (item == null || item.cardConfig == null) return;
            ApplyOrRestoreCardItem(item, true);
        }

        void OnLoadIconPostfix(HookContext h)
        {
            CardItem item = h.Instance as CardItem;
            if (item == null || item.cardConfig == null) return;
            ApplyOrRestoreCardItem(item, false);
        }

        void OnRefreshDescriptionPostfix(HookContext h)
        {
            CardItem item = h.Instance as CardItem;
            if (item == null || item.cardConfig == null) return;
            int cardId = item.cardConfig.id;
            if (!PlayableCard.IsCustomCardId(cardId)) return;
            PlayableCard card = _registry.FindByRuntimeCardId(cardId);
            if (card == null) return;

            EnsureFieldsProbed();
            TextMeshProUGUI descLabel = ReadObjectField(s_fiDescLabel, item) as TextMeshProUGUI;
            if (descLabel != null)
            {
                descLabel.richText = true;
                descLabel.text = DiyRichText.FormatPreviewForStar(card.Visual, PlayableCard.ExtractStar(cardId));
            }
        }

        public void ApplyOrRestoreCardItem(CardItem item, bool updateText)
        {
            if (item == null || item.cardConfig == null) return;
            EnsureFieldsProbed();

            int cardId = item.cardConfig.id;
            if (!PlayableCard.IsCustomCardId(cardId))
            {
                RestoreIfTouched(item);
                return;
            }

            PlayableCard card = _registry.FindByRuntimeCardId(cardId);
            if (card == null) return;

            int star = PlayableCard.ExtractStar(cardId);
            DiyCard v = card.Visual;

            Image iconImg = ReadObjectField(s_fiIconImage, item) as Image;
            Image levelBg = ReadObjectField(s_fiLevelBg, item) as Image;
            Image faceFlash = ReadObjectField(s_fiFaceFlash, item) as Image;
            TextMeshProUGUI nameLabel = ReadObjectField(s_fiNameLabel, item) as TextMeshProUGUI;
            TextMeshProUGUI descLabel = ReadObjectField(s_fiDescLabel, item) as TextMeshProUGUI;

            MarkTouched(item);

            if (updateText)
            {
                if (nameLabel != null)
                {
                    nameLabel.text = string.IsNullOrEmpty(v.GetDisplayName()) ? "未命名" : v.GetDisplayName();
                }
                if (descLabel != null)
                {
                    descLabel.richText = true;
                    descLabel.text = DiyRichText.FormatPreviewForStar(v, star);
                }
            }

            // 1. 自定义本地 PNG 立绘（共享 CardDiy/Images/ 目录）与缩放偏移
            if (iconImg != null)
            {
                if (!string.IsNullOrEmpty(v.ArtImagePath))
                {
                    Sprite sp;
                    string err;
                    if (_cardDiy.TryLoadCustomArt(v.ArtImagePath, out sp, out err) && sp != null)
                    {
                        iconImg.sprite = sp;
                        iconImg.color = Color.white;
                        iconImg.preserveAspect = true;
                        EnsureClipMaskOnParent(iconImg);
                        ApplyArtTransform(iconImg.rectTransform, v);
                    }
                    else
                    {
                        ResetArtTransform(iconImg.rectTransform);
                    }
                }
                else
                {
                    ResetArtTransform(iconImg.rectTransform);
                }
            }

            // 2. 5 档官方品质边框流光与全卡流光
            ApplyQualityMaterials(v.SkinQuality, star, levelBg, faceFlash);
        }

        static void ApplyQualityMaterials(DiySkinQuality q, int star, Image levelBg, Image faceFlash)
        {
            if (q == DiySkinQuality.Normal)
            {
                if (levelBg != null) levelBg.material = null;
                if (faceFlash != null)
                {
                    faceFlash.material = null;
                    faceFlash.gameObject.SetActive(false);
                }
                return;
            }

            string starStr = (star < 1 ? 1 : (star > 3 ? 3 : star)).ToString(CultureInfo.InvariantCulture);
            if (levelBg != null)
            {
                string frameMatPath = q == DiySkinQuality.YiHua
                    ? ("CardFrameFlash_2_" + starStr)
                    : ("CardFrameFlash_1_" + starStr);
                Material frameMat = EffectFactory.TryLoadMaterial(frameMatPath);
                levelBg.material = frameMat;
            }

            if (faceFlash != null)
            {
                bool showFace = q == DiySkinQuality.YiPin || q == DiySkinQuality.XianPin || q == DiySkinQuality.YiHua;
                if (showFace)
                {
                    string faceMatPath = q == DiySkinQuality.XianPin ? "CardFaceFlash_1_4" : "CardFaceFlash_1";
                    Material faceMat = EffectFactory.TryLoadMaterial(faceMatPath);
                    faceFlash.material = faceMat;
                    faceFlash.gameObject.SetActive(faceMat != null);
                }
                else
                {
                    faceFlash.material = null;
                    faceFlash.gameObject.SetActive(false);
                }
            }
        }

        static void EnsureClipMaskOnParent(Image iconImg)
        {
            Transform parent = iconImg.transform.parent;
            if (parent == null) return;
            RectMask2D mask = parent.GetComponent(typeof(RectMask2D)) as RectMask2D;
            if (mask == null)
            {
                parent.gameObject.AddComponent(typeof(RectMask2D));
            }
        }

        static void ApplyArtTransform(RectTransform rt, DiyCard v)
        {
            if (rt == null || v == null) return;
            float s = v.ArtScale;
            if (s < 0.25f) s = 0.25f;
            if (s > 4.0f) s = 4.0f;
            rt.localScale = new Vector3(s, s, 1f);
            rt.anchoredPosition = new Vector2(v.ArtOffsetX, v.ArtOffsetY);
        }

        static void ResetArtTransform(RectTransform rt)
        {
            if (rt == null) return;
            rt.localScale = Vector3.one;
            rt.anchoredPosition = Vector2.zero;
        }

        static void MarkTouched(CardItem item)
        {
            if (item == null || item.transform == null) return;
            if (item.transform.Find(CustomArtTagName) == null)
            {
                var marker = new GameObject(CustomArtTagName);
                marker.transform.SetParent(item.transform, false);
                marker.SetActive(false);
            }
        }

        static void RestoreIfTouched(CardItem item)
        {
            if (item == null || item.transform == null) return;
            Transform marker = item.transform.Find(CustomArtTagName);
            if (marker == null) return;
            UnityEngine.Object.Destroy(marker.gameObject);

            Image iconImg = ReadObjectField(s_fiIconImage, item) as Image;
            if (iconImg != null) ResetArtTransform(iconImg.rectTransform);
            Image levelBg = ReadObjectField(s_fiLevelBg, item) as Image;
            if (levelBg != null) levelBg.material = null;
            Image faceFlash = ReadObjectField(s_fiFaceFlash, item) as Image;
            if (faceFlash != null)
            {
                faceFlash.material = null;
                faceFlash.gameObject.SetActive(false);
            }
        }

        static void EnsureFieldsProbed()
        {
            if (s_fieldsProbed) return;
            s_fieldsProbed = true;
            try
            {
                Type t = typeof(CardItem);
                BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                s_fiIconImage = t.GetField("m_IconImage", flags);
                s_fiLevelBg = t.GetField("m_LevelBG", flags);
                s_fiFaceFlash = t.GetField("m_FaceFlashImage", flags);
                s_fiNameLabel = t.GetField("m_NameLabel", flags);
                s_fiDescLabel = t.GetField("m_DescLabel", flags);
            }
            catch (Exception) { }
        }

        static object ReadObjectField(FieldInfo fi, object instance)
        {
            if (fi == null || instance == null) return null;
            try { return fi.GetValue(instance); }
            catch (Exception) { return null; }
        }
    }
}
#endif
