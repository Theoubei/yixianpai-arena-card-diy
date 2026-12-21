#if YX_GAME
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using ArenaCardDiy.Core;
using CardDiy.Core;
using Proto;
using Yx.ModSdk;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场自定义卡牌运行时注册表：
    ///   - 仅在练习场激活期间将启用的 PlayableCard（1/2/3 星三档）注入 ConfigManager.cardConfigDict 与 s_CardConfigs；
    ///   - 原地覆写已存在星级键（不先 Remove 再插），避免 .NET Dictionary 空槽 LIFO 导致 GetCardConfigsAllRarity 顺序颠倒；
    ///   - 同步写入原生 chargeQi（蓄灵）与 NativeSubcategoryOverride（甜粽/咸粽/马牌等）；
    ///   - 退出练习场回大厅或 Mod 停用时完整卸载全部注入项并清理缓存，确保正常对局零残留。
    /// </summary>
    public sealed class CustomCardRegistry
    {
        readonly ModContext _ctx;
        readonly PlayableCardLibrary _library;
        readonly List<int> _injectedIds = new List<int>();
        readonly List<PlayableCard> _injectedCards = new List<PlayableCard>();

        static FieldInfo s_cardConfigsField;
        static FieldInfo s_cardConfigsCacheField;
        static bool s_fieldsProbed;

        bool _isInjected;

        public CustomCardRegistry(ModContext ctx, PlayableCardLibrary library)
        {
            _ctx = ctx;
            _library = library;
        }

        public bool IsInjected { get { return _isInjected; } }
        public int InjectedCardCount { get { return _injectedIds.Count; } }

        public PlayableCard FindByRuntimeCardId(int cardId)
        {
            if (!PlayableCard.IsCustomCardId(cardId)) return null;
            int baseId = PlayableCard.ExtractBaseId(cardId);
            for (int i = 0; i < _injectedCards.Count; i++)
            {
                if (_injectedCards[i].RuntimeBaseId == baseId) return _injectedCards[i];
            }
            return _library.FindByRuntimeCardId(cardId);
        }

        public List<int> GetEnabledBaseIds()
        {
            var ids = new List<int>();
            List<PlayableCard> all = _library.GetAllSnapshot();
            for (int i = 0; i < all.Count; i++)
            {
                PlayableCard c = all[i];
                if (c != null && c.EnabledInArena && c.RuntimeBaseId >= PlayableCard.BaseIdStart)
                {
                    ids.Add(c.RuntimeBaseId);
                }
            }
            return ids;
        }

        public void SyncInjectionState(bool arenaActive)
        {
            if (arenaActive)
            {
                if (!_isInjected) InjectAll();
            }
            else
            {
                if (_isInjected) UnloadAll();
            }
        }

        public void ReloadIfInjected()
        {
            if (_isInjected)
            {
                InjectAll();
            }
        }

        public void InjectAll()
        {
            Dictionary<int, CardConfig> dict = ConfigManager.cardConfigDict;
            if (dict == null) return;

            List<CardConfig> listField = GetCardConfigListField();
            if (listField != null)
            {
                for (int i = listField.Count - 1; i >= 0; i--)
                {
                    CardConfig c = listField[i];
                    if (c != null && PlayableCard.IsCustomCardId(c.id))
                    {
                        listField.RemoveAt(i);
                    }
                }
            }

            // 收集本次仍启用的全部自定义星级 ID，按 1→2→3 顺序原地更新字典（不先 Remove 再插，保持 1/2/3 顺序稳定）
            var prevIds = new List<int>(_injectedIds.Count);
            for (int i = 0; i < _injectedIds.Count; i++) prevIds.Add(_injectedIds[i]);
            _injectedIds.Clear();
            _injectedCards.Clear();

            List<PlayableCard> all = _library.GetAllSnapshot();
            int cardCount = 0;

            for (int i = 0; i < all.Count; i++)
            {
                PlayableCard card = all[i];
                if (card == null || !card.EnabledInArena || card.RuntimeBaseId < PlayableCard.BaseIdStart)
                    continue;

                card.Normalize();
                for (int star = 1; star <= 3; star++)
                {
                    int runtimeId = card.GetRuntimeCardId(star);
                    if (runtimeId <= 0) continue;

                    if (dict.ContainsKey(runtimeId) && !PlayableCard.IsCustomCardId(runtimeId))
                        continue;

                    CardConfig cfg = BuildNativeCardConfig(card, star, runtimeId);
                    dict[runtimeId] = cfg;
                    _injectedIds.Add(runtimeId);
                    if (listField != null) listField.Add(cfg);
                }
                _injectedCards.Add(card);
                cardCount++;
            }

            // 仅移除已经删除或停用的旧自定义 ID
            for (int i = 0; i < prevIds.Count; i++)
            {
                int oldId = prevIds[i];
                if (!ContainsInt(_injectedIds, oldId))
                {
                    dict.Remove(oldId);
                }
            }

            ClearCardConfigsCache();
            _isInjected = true;
            if (_ctx != null)
            {
                _ctx.Log.Info("练习场自定义牌已注入：" + cardCount.ToString(CultureInfo.InvariantCulture)
                    + " 张（共 " + _injectedIds.Count.ToString(CultureInfo.InvariantCulture) + " 个星级条目）");
            }
        }

        public void UnloadAll()
        {
            Dictionary<int, CardConfig> dict = ConfigManager.cardConfigDict;
            if (dict != null)
            {
                RemoveInjectedFromConfig(dict);
            }
            else
            {
                _injectedIds.Clear();
                _injectedCards.Clear();
            }
            ClearCardConfigsCache();
            if (_isInjected && _ctx != null)
            {
                _ctx.Log.Info("已离开练习场，自定义卡牌配置已完整卸载");
            }
            _isInjected = false;
        }

        void RemoveInjectedFromConfig(Dictionary<int, CardConfig> dict)
        {
            List<CardConfig> listField = GetCardConfigListField();
            if (listField != null)
            {
                for (int i = listField.Count - 1; i >= 0; i--)
                {
                    CardConfig c = listField[i];
                    if (c != null && PlayableCard.IsCustomCardId(c.id))
                    {
                        listField.RemoveAt(i);
                    }
                }
            }

            for (int i = 0; i < _injectedIds.Count; i++)
            {
                dict.Remove(_injectedIds[i]);
            }
            _injectedIds.Clear();
            _injectedCards.Clear();
        }

        static bool ContainsInt(List<int> list, int target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == target) return true;
            }
            return false;
        }

        static CardConfig BuildNativeCardConfig(PlayableCard card, int star, int runtimeId)
        {
            DiyCard v = card.Visual;
            int resolvedStar;
            StarEffectPlan plan = card.Effects != null
                ? card.Effects.ResolvePlanForStar(star, out resolvedStar)
                : null;

            var cfg = new CardConfig();
            cfg.id = runtimeId;
            cfg.name = string.IsNullOrEmpty(v.Name) ? "未命名" : v.Name;
            cfg.desc = DiyRichText.FormatPreviewForStar(v, star);
            cfg.sect = (Sect)(int)v.Sect;
            cfg.career = (Career)(int)v.Career;
            cfg.level = (Level)(int)v.Realm;
            cfg.rarity = star - 1;
            cfg.cardType = (CardType)(int)v.CardType;
            int subcatOverride = card.Effects != null ? card.Effects.NativeSubcategoryOverride : 0;
            cfg.subcategory = subcatOverride > 0
                ? (Subcategory)subcatOverride
                : (v.IsDream ? Subcategory.DreamCard : (Subcategory)(int)v.Subcategory);
            cfg.anima = -v.GetAnimaCostForStar(star);
            cfg.hpCost = v.GetHpCostForStar(star);
            cfg.chargeQi = plan != null ? plan.ChargeQi : 0;
            cfg.attack = 0;
            cfg.attackCount = 0;
            cfg.randomAttack = 0;
            cfg.def = 0;
            cfg.jianYi = 0;
            cfg.guaXiang = 0;
            cfg.actionAgain = v.ActionAgain;
            cfg.noUpgrade = star >= 3;
            cfg.hidden = false;
            cfg.obsolete = false;
            cfg.estimateTime = 0.6f;

            if (v.FusionEnabled)
            {
                int artBaseA = v.ArtCardId > 0 ? CardFactory.GetBaseCardId(v.ArtCardId) : 0;
                int artBaseB = v.ArtBCardId > 0 ? CardFactory.GetBaseCardId(v.ArtBCardId) : 0;
                if (artBaseA > 0 && artBaseB > 0)
                {
                    cfg.overrideSpriteIds.Add(artBaseA);
                    cfg.overrideSpriteIds.Add(artBaseB);
                }
                else if (artBaseA > 0)
                {
                    cfg.overrideSpriteIds.Add(artBaseA);
                }
            }
            else if (v.ArtCardId > 0)
            {
                int artBase = CardFactory.GetBaseCardId(v.ArtCardId);
                if (artBase > 0)
                {
                    cfg.overrideSpriteIds.Add(artBase);
                }
            }
            return cfg;
        }

        static void EnsureFieldsProbed()
        {
            if (s_fieldsProbed) return;
            s_fieldsProbed = true;
            try
            {
                Type cmType = typeof(ConfigManager);
                s_cardConfigsField = cmType.GetField("s_CardConfigs", BindingFlags.Static | BindingFlags.NonPublic);
                s_cardConfigsCacheField = cmType.GetField("s_CardConfigsCache", BindingFlags.Static | BindingFlags.NonPublic);
            }
            catch (Exception) { }
        }

        static List<CardConfig> GetCardConfigListField()
        {
            EnsureFieldsProbed();
            if (s_cardConfigsField == null) return null;
            try
            {
                return s_cardConfigsField.GetValue(null) as List<CardConfig>;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static void ClearCardConfigsCache()
        {
            EnsureFieldsProbed();
            if (s_cardConfigsCacheField == null) return;
            try
            {
                var cache = s_cardConfigsCacheField.GetValue(null) as IDictionary;
                if (cache != null) cache.Clear();
            }
            catch (Exception) { }
        }
    }
}
#endif
