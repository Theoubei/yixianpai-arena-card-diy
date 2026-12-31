#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using ArenaCardDiy.Core;
using CardDiy.Core;
using CardDiy.Game;
using Proto;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 局内实时卡面渲染钩子（v0.4.0）：
    ///   - 完整同步 CardDiy v0.5.0「两卡融合（自定义斜切角度与位置、双槽原版/PNG/缩放/偏移/镜像/旋转）」与梦境卡面；
    ///   - 非阻塞 256px 异步立绘缓存 + 流光材质缓存，彻底消除打开自定义图鉴时的掉帧卡顿；
    ///   - 对象池安全：CardItem 复用于原版卡牌时自动还原所有变换与融合层，零串图；
    ///   - 保证双击预览 1/2/3 级严格按升序排列。
    /// </summary>
    public sealed class CustomCardVisualHooks
    {
        const string CustomArtTagName = "YxArenaCustomArtState";
        const float FusionMaskWidth = 320f;
        const float FusionMaskHeight = 640f;

        sealed class ArtApplyBinder
        {
            readonly Image _img;
            readonly CardItem _item;
            readonly int _expectedCardId;
            readonly bool _isFusion;
            readonly bool _isSlotB;
            readonly DiyCard _visual;

            public ArtApplyBinder(Image img, CardItem item, int expectedCardId, bool isFusion, bool isSlotB, DiyCard visual)
            {
                _img = img;
                _item = item;
                _expectedCardId = expectedCardId;
                _isFusion = isFusion;
                _isSlotB = isSlotB;
                _visual = visual;
            }

            public void OnLoaded(Sprite sp)
            {
                if (_img == null || sp == null || _item == null || _item.cardConfig == null) return;
                if (_item.cardConfig.id != _expectedCardId) return;
                _img.enabled = true;
                _img.sprite = sp;
                _img.color = Color.white;
                _img.preserveAspect = true;
                if (!_isFusion)
                {
                    EnsureClipMaskOnParent(_img);
                    ApplySingleArtTransform(_img.rectTransform, _visual);
                }
            }
        }

        readonly ModContext _ctx;
        readonly CustomCardRegistry _registry;
        readonly CardDiyBridge _cardDiy;
        readonly Dictionary<string, Material> _matCache = new Dictionary<string, Material>();

        static FieldInfo s_fiIconImage;
        static FieldInfo s_fiSectBg;
        static FieldInfo s_fiLevelBg;
        static FieldInfo s_fiFaceFlash;
        static FieldInfo s_fiNameLabel;
        static FieldInfo s_fiDescLabel;
        static FieldInfo s_fiMixedRoot;
        static FieldInfo s_fiLeftRoot;
        static FieldInfo s_fiRightRoot;
        static FieldInfo s_fiLeftFace;
        static FieldInfo s_fiRightFace;
        static FieldInfo s_fiCtsIcon;
        static FieldInfo s_fiCardContext;
        static FieldInfo s_fiCtxZhaoShiId;
        static bool s_fieldsProbed;

        static void ClearZhaoShiEnhancement(CardItem item)
        {
            if (item == null || s_fiCardContext == null) return;
            try
            {
                object ctxBox = s_fiCardContext.GetValue(item);
                if (ctxBox == null) return;
                if (s_fiCtxZhaoShiId == null)
                {
                    s_fiCtxZhaoShiId = ctxBox.GetType().GetField("zhaoShiEnhancementId", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                if (s_fiCtxZhaoShiId == null) return;
                object cur = s_fiCtxZhaoShiId.GetValue(ctxBox);
                if (cur is int && (int)cur != 0)
                {
                    s_fiCtxZhaoShiId.SetValue(ctxBox, 0);
                    s_fiCardContext.SetValue(item, ctxBox);
                }
            }
            catch (Exception) { }
        }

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

        void OnGetCardConfigsAllRarityPostfix(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return;
            int cardId = (int)h.Args[0];
            if (!PlayableCard.IsCustomCardId(cardId)) return;
            List<CardConfig> list = h.Result as List<CardConfig>;
            if (list == null || list.Count <= 1) return;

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
            h.Skip(DiyRichText.FormatPreviewForStar(card.Visual, PlayableCard.ExtractStar(cardId)));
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
            ClearZhaoShiEnhancement(item);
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

            // 防止对象池复用原版带「招式强化词缀」的 CardItem 时把词缀残留到自定义牌上
            ClearZhaoShiEnhancement(item);

            int star = PlayableCard.ExtractStar(cardId);
            DiyCard v = card.Visual;

            Image iconImg = ReadObjectField(s_fiIconImage, item) as Image;
            Image sectBg = ReadObjectField(s_fiSectBg, item) as Image;
            Image levelBg = ReadObjectField(s_fiLevelBg, item) as Image;
            Image faceFlash = ReadObjectField(s_fiFaceFlash, item) as Image;
            TextMeshProUGUI nameLabel = ReadObjectField(s_fiNameLabel, item) as TextMeshProUGUI;
            TextMeshProUGUI descLabel = ReadObjectField(s_fiDescLabel, item) as TextMeshProUGUI;

            MarkTouched(item);

            if (updateText)
            {
                if (nameLabel != null)
                {
                    string dn = v.GetDisplayName();
                    nameLabel.text = string.IsNullOrEmpty(dn) ? "未命名" : dn;
                }
                if (descLabel != null)
                {
                    descLabel.richText = true;
                    descLabel.text = DiyRichText.FormatPreviewForStar(v, star);
                }
            }

            if (sectBg != null && v.IsDream)
            {
                sectBg.gameObject.SetActive(false);
            }

            // 1. 两卡融合 or 单卡立绘渲染
            GameObject mixedRoot = ReadObjectField(s_fiMixedRoot, item) as GameObject;
            if (v.FusionEnabled && mixedRoot != null)
            {
                if (iconImg != null) iconImg.enabled = false;
                ApplyFusionCardFace(item, cardId, v, mixedRoot);
            }
            else
            {
                if (mixedRoot != null && mixedRoot.activeSelf) mixedRoot.SetActive(false);
                if (iconImg != null)
                {
                    iconImg.enabled = true;
                    if (!string.IsNullOrEmpty(v.ArtImagePath))
                    {
                        var binder = new ArtApplyBinder(iconImg, item, cardId, false, false, v);
                        _cardDiy.RequestInGameArtAsync(v.ArtImagePath, iconImg, binder.OnLoaded);
                    }
                    else
                    {
                        EnsureClipMaskOnParent(iconImg);
                        ApplySingleArtTransform(iconImg.rectTransform, v);
                    }
                }
            }

            // 2. 5 档官方品质边框流光与全卡流光（带本地材质缓存）
            ApplyQualityMaterials(v.SkinQuality, star, levelBg, faceFlash);
        }

        void ApplyFusionCardFace(CardItem item, int cardId, DiyCard v, GameObject mixedRoot)
        {
            mixedRoot.SetActive(true);
            RectTransform mixedRect = mixedRoot.transform as RectTransform;
            RectTransform leftRoot = ReadObjectField(s_fiLeftRoot, item) as RectTransform;
            RectTransform rightRoot = ReadObjectField(s_fiRightRoot, item) as RectTransform;
            Image leftFace = ReadObjectField(s_fiLeftFace, item) as Image;
            Image rightFace = ReadObjectField(s_fiRightFace, item) as Image;
            RectTransform lineRect = mixedRoot.transform.Find("Line") as RectTransform;

            PrepareFusionMaskSlot(leftRoot, leftFace);
            PrepareFusionMaskSlot(rightRoot, rightFace);

            float w = (mixedRect != null && mixedRect.rect.width > 10f) ? mixedRect.rect.width : 125f;
            float h = (mixedRect != null && mixedRect.rect.height > 10f) ? mixedRect.rect.height : 150f;
            float angle = DiyCard.ClampFusionSplitAngle(v.FusionSplitAngle);
            float offsetPct = DiyCard.ClampFusionSplitOffset(v.FusionSplitOffset);
            float rad = angle * 0.0174532925f;
            float cosA = Mathf.Cos(rad);
            float sinA = Mathf.Sin(rad);
            float ux = cosA;
            float uy = -sinA;
            float halfSpan = 0.5f * (w * Mathf.Abs(ux) + h * Mathf.Abs(uy));
            float d = (offsetPct / 50f) * halfSpan;

            Vector2 leftRootPos = new Vector2(ux * (d - FusionMaskWidth * 0.5f), uy * (d - FusionMaskWidth * 0.5f));
            Vector2 rightRootPos = new Vector2(ux * (d + FusionMaskWidth * 0.5f), uy * (d + FusionMaskWidth * 0.5f));

            if (leftRoot != null)
            {
                leftRoot.sizeDelta = new Vector2(FusionMaskWidth, FusionMaskHeight);
                leftRoot.anchoredPosition = leftRootPos;
                leftRoot.localEulerAngles = new Vector3(0f, 0f, -angle);
            }
            if (rightRoot != null)
            {
                rightRoot.sizeDelta = new Vector2(FusionMaskWidth, FusionMaskHeight);
                rightRoot.anchoredPosition = rightRootPos;
                rightRoot.localEulerAngles = new Vector3(0f, 0f, -angle);
            }

            if (leftFace != null)
            {
                ApplyFusionHalfTransform(leftFace.rectTransform, leftRootPos, angle, cosA, sinA,
                    v.ArtScale, v.ArtOffsetX, v.ArtOffsetY, v.ArtFlipX, v.ArtFlipY, v.ArtRotation);
                LoadFusionSlotSprite(item, cardId, leftFace, v, false);
            }
            if (rightFace != null)
            {
                ApplyFusionHalfTransform(rightFace.rectTransform, rightRootPos, angle, cosA, sinA,
                    v.ArtBScale, v.ArtBOffsetX, v.ArtBOffsetY, v.ArtBFlipX, v.ArtBFlipY, v.ArtBRotation);
                LoadFusionSlotSprite(item, cardId, rightFace, v, true);
            }

            if (lineRect != null)
            {
                bool showLine = Mathf.Abs(offsetPct) < 49.5f;
                lineRect.gameObject.SetActive(showLine);
                if (showLine)
                {
                    lineRect.anchoredPosition = new Vector2(ux * d, uy * d);
                    lineRect.localEulerAngles = new Vector3(0f, 0f, -(angle - DiyCard.DefaultFusionSplitAngle));
                }
            }
        }

        void LoadFusionSlotSprite(CardItem item, int cardId, Image faceImg, DiyCard v, bool isSlotB)
        {
            string imgPath = isSlotB ? v.ArtBImagePath : v.ArtImagePath;
            if (!string.IsNullOrEmpty(imgPath))
            {
                var binder = new ArtApplyBinder(faceImg, item, cardId, true, isSlotB, v);
                _cardDiy.RequestInGameArtAsync(imgPath, faceImg, binder.OnLoaded);
                return;
            }
            int artId = isSlotB ? v.ArtBCardId : v.ArtCardId;
            int skinId = isSlotB ? v.ArtBSkinId : v.ArtSkinId;
            if (artId > 0)
            {
                CancellationTokenSource cts = ReadObjectField(s_fiCtsIcon, item) as CancellationTokenSource;
                CancellationToken token = cts != null ? cts.Token : CancellationToken.None;
                faceImg.enabled = true;
                NativeCardArtBridge.LoadOfficialCardArt(_ctx, artId, skinId, faceImg, token);
            }
        }

        static void PrepareFusionMaskSlot(RectTransform rootRect, Image faceImg)
        {
            if (rootRect != null)
            {
                rootRect.anchorMin = rootRect.anchorMax = rootRect.pivot = new Vector2(0.5f, 0.5f);
                rootRect.localScale = Vector3.one;
                Image maskImg = rootRect.GetComponent(typeof(Image)) as Image;
                if (maskImg != null) { maskImg.sprite = null; maskImg.color = Color.white; maskImg.raycastTarget = false; }
                Mask mask = rootRect.GetComponent(typeof(Mask)) as Mask;
                if (mask != null) mask.showMaskGraphic = false;
            }
            if (faceImg != null)
            {
                faceImg.preserveAspect = true;
                RectTransform fr = faceImg.rectTransform;
                if (fr != null) fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0.5f, 0.5f);
            }
        }

        static void ApplyFusionHalfTransform(
            RectTransform rt, Vector2 rootPos, float splitAngle, float cosA, float sinA,
            float scale, float offX, float offY, bool flipX, bool flipY, float rotationDeg)
        {
            if (rt == null) return;
            float s = ClampScale(scale);
            float userRot = DiyCard.NormalizeRotation(rotationDeg);
            float dx = offX - rootPos.x;
            float dy = offY - rootPos.y;
            rt.anchoredPosition = new Vector2(dx * cosA - dy * sinA, dx * sinA + dy * cosA);
            rt.localEulerAngles = new Vector3(0f, 0f, splitAngle - userRot);
            rt.localScale = new Vector3(s * (flipX ? -1f : 1f), s * (flipY ? -1f : 1f), 1f);
        }

        void ApplyQualityMaterials(DiySkinQuality q, int star, Image levelBg, Image faceFlash)
        {
            if (q == DiySkinQuality.Normal)
            {
                if (levelBg != null && levelBg.material != null) levelBg.material = null;
                if (faceFlash != null)
                {
                    if (faceFlash.material != null) faceFlash.material = null;
                    if (faceFlash.gameObject.activeSelf) faceFlash.gameObject.SetActive(false);
                }
                return;
            }

            string starStr = (star < 1 ? 1 : (star > 3 ? 3 : star)).ToString(CultureInfo.InvariantCulture);
            if (levelBg != null)
            {
                string frameMatPath = q == DiySkinQuality.YiHua
                    ? ("CardFrameFlash_2_" + starStr)
                    : ("CardFrameFlash_1_" + starStr);
                levelBg.material = LoadMaterialCached(frameMatPath);
            }

            if (faceFlash != null)
            {
                bool showFace = q == DiySkinQuality.YiPin || q == DiySkinQuality.XianPin || q == DiySkinQuality.YiHua;
                if (showFace)
                {
                    string faceMatPath = q == DiySkinQuality.XianPin ? "CardFaceFlash_1_4" : "CardFaceFlash_1";
                    Material faceMat = LoadMaterialCached(faceMatPath);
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

        Material LoadMaterialCached(string path)
        {
            Material mat;
            if (_matCache.TryGetValue(path, out mat) && mat != null) return mat;
            mat = EffectFactory.TryLoadMaterial(path);
            if (mat != null) _matCache[path] = mat;
            return mat;
        }

        static void EnsureClipMaskOnParent(Image iconImg)
        {
            Transform parent = iconImg.transform.parent;
            if (parent == null) return;
            RectMask2D mask = parent.GetComponent(typeof(RectMask2D)) as RectMask2D;
            if (mask == null) parent.gameObject.AddComponent(typeof(RectMask2D));
        }

        static void ApplySingleArtTransform(RectTransform rt, DiyCard v)
        {
            if (rt == null || v == null) return;
            float s = ClampScale(v.ArtScale);
            float rot = DiyCard.NormalizeRotation(v.ArtRotation);
            rt.localScale = new Vector3(s * (v.ArtFlipX ? -1f : 1f), s * (v.ArtFlipY ? -1f : 1f), 1f);
            rt.anchoredPosition = new Vector2(v.ArtOffsetX, v.ArtOffsetY);
            rt.localEulerAngles = new Vector3(0f, 0f, -rot);
        }

        static float ClampScale(float s)
        {
            return s < DiyCard.MinArtScale ? DiyCard.MinArtScale : (s > DiyCard.MaxArtScale ? DiyCard.MaxArtScale : s);
        }

        static void ResetArtTransform(RectTransform rt)
        {
            if (rt == null) return;
            rt.localScale = Vector3.one;
            rt.anchoredPosition = Vector2.zero;
            rt.localEulerAngles = Vector3.zero;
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
            if (iconImg != null)
            {
                iconImg.enabled = true;
                ResetArtTransform(iconImg.rectTransform);
            }
            Image sectBg = ReadObjectField(s_fiSectBg, item) as Image;
            if (sectBg != null) sectBg.gameObject.SetActive(true);
            GameObject mixedRoot = ReadObjectField(s_fiMixedRoot, item) as GameObject;
            if (mixedRoot != null) mixedRoot.SetActive(false);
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
                s_fiSectBg = t.GetField("m_SectBG", flags);
                s_fiLevelBg = t.GetField("m_LevelBG", flags);
                s_fiFaceFlash = t.GetField("m_FaceFlashImage", flags);
                s_fiNameLabel = t.GetField("m_NameLabel", flags);
                s_fiDescLabel = t.GetField("m_DescLabel", flags);
                s_fiMixedRoot = t.GetField("m_MixedCardFaceRoot", flags);
                s_fiLeftRoot = t.GetField("m_LeftCardFaceRoot", flags);
                s_fiRightRoot = t.GetField("m_RightCardFaceRoot", flags);
                s_fiLeftFace = t.GetField("m_LeftCardFace", flags);
                s_fiRightFace = t.GetField("m_RightCardFace", flags);
                s_fiCtsIcon = t.GetField("m_CtsIcon", flags);
                s_fiCardContext = t.GetField("m_CardContext", flags);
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
