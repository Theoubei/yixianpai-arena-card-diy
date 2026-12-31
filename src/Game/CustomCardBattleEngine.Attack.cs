#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using ArenaCardDiy.Core;
using Proto;

namespace ArenaCardDiy.Game
{
    public sealed partial class CustomCardBattleEngine
    {
        // 每条追加攻击独立结算，多段共用该次攻击的上下文。
        // 原生 CalculateAttack 会处理木刺、攻击增减等，再经 ApplyDamage 扣防和触发击伤。
        // 自定义附魔、无视防御和倍率只由 CalculateAttack 的钩子合并一次。
        SecondaryAttackScope _secondaryAttacks;

        ResolvedBattleOp SecondaryFor(object context)
        {
            return _secondaryAttacks == null ? null : _secondaryAttacks.For(context);
        }

        internal void ExecuteSecondaryAttack(BattleCharacter src, BattleCharacter dst, ResolvedBattleOp op)
        {
            if (op == null || op.Value <= 0 || src == null || IsCharacterDead(src)) return;
            BattleCharacter target = op.TargetEnemy ? dst : src;
            if (target == null || IsCharacterDead(target)) return;

            if (_secondaryAttacks == null) _secondaryAttacks = NativeBattle.BindSecondaryAttack();
            object context = _secondaryAttacks.CreateContext(src, target);
            int hits = op.Count < 1 ? 1 : op.Count;
            for (int i = 0; i < hits; i++)
            {
                if (IsCharacterDead(src) || IsCharacterDead(target)) break;
                int depth = _calcAttackStack.Count;
                try
                {
                    _secondaryAttacks.Hit(context, src, target, op);
                }
                finally
                {
                    // 原生方法抛出异常时不会运行后置钩子，保留进入前的外层攻击。
                    if (_calcAttackStack.Count > depth) UnwindAttackFrames(depth);
                }
            }
        }

        // ── 帧与计数辅助 ──────────────────────────────────────────────────

        ActiveCardFrame PopMatchingFrame(CardActionBase action, object execution)
        {
            if (_cardStack.Count == 0) return null;
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Action == action && _cardStack[i].Execution == execution)
                {
                    ActiveCardFrame f = _cardStack[i];
                    _cardStack.RemoveAt(i);
                    return f;
                }
            }
            return null;
        }

        static void RestoreFrameTempState(ActiveCardFrame frame)
        {
            if (frame == null) return;
            frame.PendingFallbackCast = false;
            if (frame.TouchedConfig != null)
            {
                ResetConfigCombatFields(frame.TouchedConfig);
                frame.TouchedConfig = null;
            }
            if (frame.PendingRestoreIgnoreDef)
            {
                frame.PendingRestoreIgnoreDef = false;
                if (frame.Src != null)
                {
                    int cur = frame.Src.GetBuffValue(BuffType.WuShiFangYu);
                    if (cur > frame.SavedIgnoreDefStacks)
                    {
                        frame.Src.SetBuffValue(BuffType.WuShiFangYu, frame.SavedIgnoreDefStacks);
                    }
                }
            }
        }

        void RestoreAllTouchedConfigs()
        {
            for (int i = 0; i < _cardStack.Count; i++)
            {
                RestoreFrameTempState(_cardStack[i]);
            }
        }

        static void ResetConfigCombatFields(CardConfig cfg)
        {
            if (cfg == null) return;
            cfg.attack = 0;
            cfg.attackCount = 0;
            cfg.randomAttack = 0;
            cfg.def = 0;
            cfg.randomDef = 0;
            cfg.jianYi = 0;
            cfg.guaXiang = 0;
        }

        int IncrementCardItemPlayCount(CardItem item)
        {
            if (item == null) return 0;
            for (int i = 0; i < _cardItemPlays.Count; i++)
            {
                if (_cardItemPlays[i].Item == item)
                {
                    _cardItemPlays[i].Count++;
                    return _cardItemPlays[i].Count;
                }
            }
            var entry = new CardItemPlayCounter();
            entry.Item = item;
            entry.Count = 1;
            _cardItemPlays.Add(entry);
            return 1;
        }

        int GetTurnNumber(BattleCharacter owner)
        {
            if (owner == null) return 1;
            for (int i = 0; i < _turnCounts.Count; i++)
            {
                if (_turnCounts[i].Owner == owner) return _turnCounts[i].Value > 0 ? _turnCounts[i].Value : 1;
            }
            return 1;
        }

        void IncrementTurnNumber(BattleCharacter owner)
        {
            if (owner == null) return;
            for (int i = 0; i < _turnCounts.Count; i++)
            {
                if (_turnCounts[i].Owner == owner)
                {
                    _turnCounts[i].Value++;
                    return;
                }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = 1;
            _turnCounts.Add(entry);
        }

        void AddTurnActionAgainCapDelta(BattleCharacter owner, int delta)
        {
            if (owner == null || delta == 0) return;
            for (int i = 0; i < _turnActionAgainCapDeltas.Count; i++)
            {
                if (_turnActionAgainCapDeltas[i].Owner == owner)
                {
                    _turnActionAgainCapDeltas[i].Value += delta;
                    return;
                }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = delta;
            _turnActionAgainCapDeltas.Add(entry);
        }

        void RestoreTurnActionAgainCapDelta(BattleCharacter owner)
        {
            if (owner == null || owner.battleTempData == null) return;
            for (int i = _turnActionAgainCapDeltas.Count - 1; i >= 0; i--)
            {
                if (_turnActionAgainCapDeltas[i].Owner != owner) continue;
                int d = _turnActionAgainCapDeltas[i].Value;
                _turnActionAgainCapDeltas.RemoveAt(i);
                int next = owner.battleTempData.actionAgainPerRound - d;
                if (next < 1) next = 1;
                if (next > 8) next = 8;
                owner.battleTempData.actionAgainPerRound = next;
            }
        }

        CardProgressEntry GetOrCreateProgress(BattleCharacter owner, int baseCardId)
        {
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e;
            }
            var created = new CardProgressEntry();
            created.Owner = owner;
            created.BaseCardId = baseCardId;
            _cardProgress.Add(created);
            return created;
        }

        int GetCardGrowth(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return 0;
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e.GrowthValue;
            }
            return 0;
        }

        void AddCardGrowth(BattleCharacter owner, int baseCardId, int delta)
        {
            if (owner == null || baseCardId <= 0 || delta == 0) return;
            CardProgressEntry e = GetOrCreateProgress(owner, baseCardId);
            long next = (long)e.GrowthValue + (long)delta;
            if (next < 0) next = 0;
            if (next > 99999) next = 99999;
            e.GrowthValue = (int)next;
        }

        int GetCardPlayCount(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return 0;
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e.PlayCount;
            }
            return 0;
        }

        void IncrementCardPlayCount(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return;
            CardProgressEntry e = GetOrCreateProgress(owner, baseCardId);
            e.PlayCount++;
        }

        void RecordPlayedCard(BattleCharacter owner, CardConfig cfg)
        {
            if (owner == null || cfg == null) return;
            var rec = new PlayedCardRecord();
            rec.Owner = owner;
            rec.Config = cfg;
            _playedCards.Add(rec);
        }

        int GetKeywordPlayedCount(BattleCharacter owner, string filterName)
        {
            if (owner == null) return 0;
            int cnt = 0;
            for (int i = 0; i < _playedCards.Count; i++)
            {
                PlayedCardRecord rec = _playedCards[i];
                if (rec.Owner != owner) continue;
                if (string.IsNullOrEmpty(filterName) || MatchesCardFilter(owner, rec.Config, null, filterName))
                {
                    cnt++;
                }
            }
            // 与原版 BuffType.KuangJian (305) 互通：若仙命/秘术直接修改了原生狂剑计数，取较大值
            if (string.Equals(filterName, "狂剑", StringComparison.Ordinal))
            {
                int nativeKj = owner.GetBuffValue(BuffType.KuangJian);
                if (nativeKj > cnt) cnt = nativeKj;
            }
            return cnt;
        }

        int GetDeckKeywordCount(BattleCharacter owner, string filterName)
        {
            if (owner == null) return 0;
            List<CardItem> deck = owner.GetBattleDeckCardItemList();
            if (deck == null || deck.Count == 0) return 0;
            int cnt = 0;
            for (int i = 0; i < deck.Count; i++)
            {
                CardItem ci = deck[i];
                if (ci == null || ci.cardConfig == null) continue;
                if (string.IsNullOrEmpty(filterName) || MatchesCardFilter(owner, ci.cardConfig, ci, filterName))
                {
                    cnt++;
                }
            }
            return cnt;
        }

        static string GetCharacterUid(BattleCharacter c)
        {
            if (c == null || c.battleTempData == null || c.battleTempData.playerData == null
                || c.battleTempData.playerData.publicData == null)
            {
                return "";
            }
            return c.battleTempData.playerData.publicData.uid ?? "";
        }

        static BattleCharacter ResolveOpponent(BattleCharacter c)
        {
            if (c == null) return null;
            if (c.defaultOpponentTarget != null) return c.defaultOpponentTarget;
            BattleExecuter ex = c.battleExecuter;
            if (ex == null) return null;
            return c == ex.leftCharacter ? ex.rightCharacter : ex.leftCharacter;
        }

        static bool IsCharacterDead(BattleCharacter c)
        {
            return c != null && c.battleTempData != null && c.battleTempData.hp <= 0;
        }

        static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }
    }
}
#endif
