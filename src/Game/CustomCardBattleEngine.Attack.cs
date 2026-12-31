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
        // ── 次级/追击攻击结算（走原生 CalculateAttack -> ApplyDamage 扣防，与主攻统一倍率/附魔/减伤） ─

        internal void ExecuteSecondaryAttack(BattleCharacter src, BattleCharacter dst, ResolvedBattleOp op)
        {
            if (op == null || op.Value <= 0 || src == null || IsCharacterDead(src)) return;
            BattleCharacter target = op.TargetEnemy ? dst : src;
            if (target == null || IsCharacterDead(target)) return;

            SecondaryAttackScope scope = EnsureNativeScope();
            object context = scope.CreateContext(src, target);
            if (context == null) return;

            int hits = op.Count < 1 ? 1 : op.Count;
            for (int h = 0; h < hits; h++)
            {
                if (IsCharacterDead(src) || IsCharacterDead(target)) break;
                int depth = _calcAttackStack.Count;
                try
                {
                    scope.Hit(context, src, target, op);
                }
                catch (Exception ex)
                {
                    if (_ctx != null) _ctx.Log.Error("追加攻击调用原生 CalculateAttack 异常", ex);
                    break;
                }
                finally
                {
                    if (_calcAttackStack.Count > depth) UnwindAttackFrames(depth);
                }
            }
        }

        // ── 帧与计数辅助 ──────────────────────────────────────────────────

        ActiveCardFrame PopMatchingFrame(CardActionBase action)
        {
            if (_cardStack.Count == 0) return null;
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Action == action)
                {
                    ActiveCardFrame f = _cardStack[i];
                    _cardStack.RemoveAt(i);
                    return f;
                }
            }
            ActiveCardFrame top = _cardStack[_cardStack.Count - 1];
            _cardStack.RemoveAt(_cardStack.Count - 1);
            return top;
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
                    int cur = CharGetBuffValue(frame.Src, BuffType.WuShiFangYu);
                    if (cur > frame.SavedIgnoreDefStacks)
                    {
                        CharSetBuffValue(frame.Src, BuffType.WuShiFangYu, frame.SavedIgnoreDefStacks);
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

        void RecordPlayedCard(BattleCharacter owner, CardConfig cfg, bool didAttack)
        {
            if (owner == null || cfg == null) return;
            var rec = new PlayedCardRecord();
            rec.Owner = owner;
            rec.Config = cfg;
            rec.DidAttack = didAttack;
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
                if (string.IsNullOrEmpty(filterName) || MatchesCardFilter(owner, rec.Config, null, filterName, false))
                {
                    cnt++;
                }
            }
            // 与原版 BuffType.KuangJian (305) 互通：若仙命/秘术直接修改了原生狂剑计数，取较大值
            if (string.Equals(filterName, "狂剑", StringComparison.Ordinal))
            {
                int nativeKj = CharGetBuffValue(owner, BuffType.KuangJian);
                if (nativeKj > cnt) cnt = nativeKj;
            }
            return cnt;
        }

        int GetUniqueKeywordPlayedCount(BattleCharacter owner, string filterName)
        {
            if (owner == null) return 0;
            var seenNames = new List<string>();
            for (int i = 0; i < _playedCards.Count; i++)
            {
                PlayedCardRecord rec = _playedCards[i];
                if (rec.Owner != owner || rec.Config == null) continue;
                if (!string.IsNullOrEmpty(filterName) && !MatchesCardFilter(owner, rec.Config, null, filterName, false))
                    continue;
                string key = !string.IsNullOrEmpty(rec.Config.name)
                    ? rec.Config.name
                    : N(CardFactory.GetBaseCardId(rec.Config.id));
                bool dup = false;
                for (int k = 0; k < seenNames.Count; k++)
                {
                    if (string.Equals(seenNames[k], key, StringComparison.Ordinal)) { dup = true; break; }
                }
                if (!dup) seenNames.Add(key);
            }
            return seenNames.Count;
        }

        int GetLastPlayedCardAttacked(BattleCharacter owner)
        {
            if (owner == null) return -1;
            for (int i = _playedCards.Count - 1; i >= 0; i--)
            {
                if (_playedCards[i].Owner == owner)
                {
                    return _playedCards[i].DidAttack ? 1 : 0;
                }
            }
            return -1;
        }

        int GetRecentUnattackedCount(BattleCharacter owner, int lookback)
        {
            if (owner == null || lookback <= 0) return 0;
            int checkedCnt = 0;
            int unattacked = 0;
            for (int i = _playedCards.Count - 1; i >= 0 && checkedCnt < lookback; i--)
            {
                if (_playedCards[i].Owner != owner) continue;
                checkedCnt++;
                if (!_playedCards[i].DidAttack) unattacked++;
            }
            return unattacked;
        }

        int ActivateUnattackedWuXing(BattleCharacter owner)
        {
            if (owner == null) return 0;
            bool[] found = new bool[5];
            for (int i = 0; i < _playedCards.Count; i++)
            {
                PlayedCardRecord rec = _playedCards[i];
                if (rec.Owner != owner || rec.DidAttack || rec.Config == null) continue;
                string nm = rec.Config.name ?? "";
                if (nm.IndexOf("金灵", StringComparison.Ordinal) >= 0) found[0] = true;
                if (nm.IndexOf("木灵", StringComparison.Ordinal) >= 0) found[1] = true;
                if (nm.IndexOf("水灵", StringComparison.Ordinal) >= 0) found[2] = true;
                if (nm.IndexOf("火灵", StringComparison.Ordinal) >= 0) found[3] = true;
                if (nm.IndexOf("土灵", StringComparison.Ordinal) >= 0) found[4] = true;
            }
            int[] wxBuffs = new int[]
            {
                EffectCatalog.BuffJiHuoJinLing,
                EffectCatalog.BuffJiHuoMuLing,
                EffectCatalog.BuffJiHuoShuiLing,
                EffectCatalog.BuffJiHuoHuoLing,
                EffectCatalog.BuffJiHuoTuLing
            };
            int activated = 0;
            for (int j = 0; j < 5; j++)
            {
                if (!found[j]) continue;
                owner.ModifyBuffValue((BuffType)wxBuffs[j], 1);
                activated++;
            }
            return activated;
        }

        int GetCounterValue(List<CharacterCounter> list, BattleCharacter owner)
        {
            if (owner == null) return 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Owner == owner) return list[i].Value;
            }
            return 0;
        }

        void SetCounterValue(List<CharacterCounter> list, BattleCharacter owner, int val)
        {
            if (owner == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Owner == owner) { list[i].Value = val; return; }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = val;
            list.Add(entry);
        }

        void AddCounterValue(List<CharacterCounter> list, BattleCharacter owner, int delta)
        {
            if (owner == null || delta == 0) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Owner == owner) { list[i].Value += delta; return; }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = delta;
            list.Add(entry);
        }

        int GetTurnAttackCount(BattleCharacter owner) { return GetCounterValue(_turnAttackCounts, owner); }
        void IncrementTurnAttackCount(BattleCharacter owner) { AddCounterValue(_turnAttackCounts, owner, 1); }
        void ResetTurnAttackCount(BattleCharacter owner) { SetCounterValue(_turnAttackCounts, owner, 0); }

        int GetTurnPlayCount(BattleCharacter owner) { return GetCounterValue(_turnPlayCounts, owner); }
        void IncrementTurnPlayCount(BattleCharacter owner) { AddCounterValue(_turnPlayCounts, owner, 1); }
        void ResetTurnPlayCount(BattleCharacter owner) { SetCounterValue(_turnPlayCounts, owner, 0); }

        int GetPrevTurnDefGained(BattleCharacter owner) { return GetCounterValue(_prevTurnDefGained, owner); }
        void AddCurTurnDefGained(BattleCharacter owner, int delta) { AddCounterValue(_curTurnDefGained, owner, delta); }
        void RotateTurnDefGained(BattleCharacter owner)
        {
            int cur = GetCounterValue(_curTurnDefGained, owner);
            SetCounterValue(_prevTurnDefGained, owner, cur);
            SetCounterValue(_curTurnDefGained, owner, 0);
        }

        void AddAwaitingPostDefTurnStart(BattleCharacter owner)
        {
            if (owner == null) return;
            for (int i = 0; i < _awaitingPostDefTurnStart.Count; i++)
            {
                if (_awaitingPostDefTurnStart[i] == owner) return;
            }
            _awaitingPostDefTurnStart.Add(owner);
        }

        bool ConsumeAwaitingPostDefTurnStart(BattleCharacter owner)
        {
            for (int i = _awaitingPostDefTurnStart.Count - 1; i >= 0; i--)
            {
                if (_awaitingPostDefTurnStart[i] == owner)
                {
                    _awaitingPostDefTurnStart.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }

        bool HasSharedFiredThisTurn(BattleCharacter owner, string key)
        {
            for (int i = 0; i < _sharedFiredThisTurn.Count; i++)
            {
                if (_sharedFiredThisTurn[i].Owner == owner
                    && string.Equals(_sharedFiredThisTurn[i].Key, key, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        void MarkSharedFiredThisTurn(BattleCharacter owner, string key)
        {
            if (owner == null || string.IsNullOrEmpty(key) || HasSharedFiredThisTurn(owner, key)) return;
            var e = new SharedFireEntry();
            e.Owner = owner;
            e.Key = key;
            _sharedFiredThisTurn.Add(e);
        }

        void ClearSharedFiredForOwner(BattleCharacter owner)
        {
            for (int i = _sharedFiredThisTurn.Count - 1; i >= 0; i--)
            {
                if (_sharedFiredThisTurn[i].Owner == owner) _sharedFiredThisTurn.RemoveAt(i);
            }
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
