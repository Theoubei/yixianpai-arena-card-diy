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
        // ── 次级/追击攻击结算（完整同步下一次攻击附魔 + 虚弱/破绽倍率 + 木刺） ─

        internal void ExecuteSecondaryAttack(BattleCharacter src, BattleCharacter dst, ResolvedBattleOp op)
        {
            if (op == null || op.Value <= 0 || src == null) return;
            BattleCharacter target = op.TargetEnemy ? dst : src;
            if (target == null || IsCharacterDead(target)) return;

            int hits = op.Count < 1 ? 1 : op.Count;
            if (op.TargetEnemy)
            {
                ActiveCardFrame topAtStart = _cardStack.Count > 0 ? _cardStack[_cardStack.Count - 1] : null;
                if (topAtStart != null && topAtStart.Src == src) topAtStart.DidAttack = true;
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(target, EffectCatalog.TrigBeforeAttacked, false, _playSeq, null, null, false);
                    if (IsCharacterDead(src) || IsCharacterDead(target)) return;
                }
            }
            bool hasJianYiLiuZhuan = CharHasBuff(src, BuffType.JianYiLiuZhuan);
            int fengRui = CharGetBuffValue(src, BuffType.FengRui);

            for (int h = 0; h < hits; h++)
            {
                if (IsCharacterDead(src) || IsCharacterDead(target)) break;
                if (op.TargetEnemy) IncrementTurnAttackCount(src);

                int bonusDmg = 0;
                bool enchantIgnoreDef = false;
                int qiShiMult = op.QiShiMult < 1 ? 1 : op.QiShiMult;
                int jianYiMult = op.JianYiMult < 1 ? 1 : op.JianYiMult;
                List<PendingOnHitEntry> onHitList = null;

                if (op.TargetEnemy && _activeAttackEnchants.Count > 0)
                {
                    ActiveCardFrame topCard = _cardStack.Count > 0 ? _cardStack[_cardStack.Count - 1] : null;
                    bool isTopOwner = topCard != null && topCard.Src == src;
                    CardConfig topCfg = (isTopOwner && topCard.Action != null) ? topCard.Action.cardConfig : null;
                    bool isTopLianBeng = IsCardLianBengPassThrough(topCfg);
                    if (isTopOwner && h == 0) topCard.AttackHitCount++;

                    for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                    {
                        ActiveAttackEnchant enc = _activeAttackEnchants[i];
                        if (enc.Owner != src) continue;
                        if (enc.RemainingCharges <= 0) { _activeAttackEnchants.RemoveAt(i); continue; }
                        if (!string.IsNullOrEmpty(enc.FilterName))
                        {
                            if (enc.RegisteredOnPlaySeq == _playSeq) continue;
                            if (!isTopOwner || topCfg == null) continue;
                            if (h > 0 || topCard.AttackHitCount > 1) continue;
                            if (!MatchesCardFilter(src, topCfg, topCard.CardItem, enc.FilterName)) continue;
                        }
                        if (!(!string.IsNullOrEmpty(enc.FilterName) && enc.PassThroughLianBeng && isTopLianBeng))
                        {
                            enc.RemainingCharges--;
                            if (enc.RemainingCharges <= 0) _activeAttackEnchants.RemoveAt(i);
                            RefreshStatusHud(src);
                        }

                        if (enc.BonusExpr != null)
                        {
                            var dynAdapter = new BattleEffectAdapter(this, src, dst, isTopOwner ? topCard.Action : null, isTopOwner ? topCard.CardItem : null, isTopOwner ? topCard : null, enc.BaseCardId);
                            bonusDmg += EffectEvaluator.EvaluateValue(enc.BonusExpr, dynAdapter, null);
                        }
                        else
                        {
                            bonusDmg += enc.BonusDamage;
                        }
                        if (enc.IgnoreDef) enchantIgnoreDef = true;
                        if (enc.QiShiMult > qiShiMult) qiShiMult = enc.QiShiMult;
                        if (enc.JianYiMult > jianYiMult) jianYiMult = enc.JianYiMult;
                        if (enc.OnHitSteps != null && enc.OnHitSteps.Count > 0)
                        {
                            if (onHitList == null) onHitList = new List<PendingOnHitEntry>();
                            var entry = new PendingOnHitEntry();
                            entry.Steps = enc.OnHitSteps;
                            entry.BaseCardId = enc.BaseCardId;
                            onHitList.Add(entry);
                        }
                    }
                }

                long dmg = (long)op.Value + (long)bonusDmg;
                dmg += CharGetBuffValue(src, BuffType.JiaGong);
                dmg -= CharGetBuffValue(src, BuffType.JianGong);

                int qiShi = CharGetBuffValue(src, BuffType.QiShi);
                if (qiShi > 0) dmg += (long)qiShi * (long)qiShiMult;

                int jianYi = CharGetBuffValue(src, BuffType.JianYi);
                if (jianYi > 0)
                {
                    dmg += (long)jianYi * (long)jianYiMult;
                    if (!hasJianYiLiuZhuan) CharRemoveBuff(src, BuffType.JianYi);
                }

                if (dmg < 1) dmg = 1;

                // 叠加原版虚弱/破绽 + 自定义虚弱/破绽倍率增减
                double mult = 1.0;
                if (CharHasBuff(src, BuffType.XuRuo) && !CharHasBuff(src, BuffType.WuShiXuRuo))
                {
                    double xr = CharHasBuff(src, BuffType.YinFuYuJian) ? (CharGetBuffValue(src, BuffType.YinFuYuJian) / 100.0) : 0.4;
                    xr += GetPotencyDeltaPct(src, EffectCatalog.PotencyXuRuo) / 100.0;
                    mult -= xr;
                }
                if (CharHasBuff(target, BuffType.PoZhan))
                {
                    double pz = CharHasBuff(target, BuffType.YinFuYuJian) ? (CharGetBuffValue(target, BuffType.YinFuYuJian) / 100.0) : 0.4;
                    pz += GetPotencyDeltaPct(target, EffectCatalog.PotencyPoZhan) / 100.0;
                    mult += pz;
                }
                if (CharHasBuff(target, BuffType.QianDun)) mult -= 0.4;
                if (mult < 0.05) mult = 0.05;

                double finalDouble = Math.Floor(dmg * mult + 1e-6);
                int finalDmg = finalDouble < 1.0 ? 1 : (finalDouble > int.MaxValue ? int.MaxValue : (int)finalDouble);

                bool ignoreDef = op.IgnoreDef || enchantIgnoreDef;
                if (!ignoreDef && CharHasBuff(src, BuffType.WuShiFangYu))
                {
                    ignoreDef = true;
                    src.ModifyBuffValue(BuffType.WuShiFangYu, -1);
                }

                // 木刺（原生 645）：攻击时吸取等量生命
                int muCi = CharGetBuffValue(src, BuffType.MuCi);
                if (muCi > 0 && target != src)
                {
                    target.ModifyHp(-muCi, 0f, false, 0, false);
                    src.ModifyHp(muCi, 0f, false, 0, false);
                }

                int hpBefore = target.battleTempData != null ? target.battleTempData.hp : 0;
                DamageInfo info = DamageInfo.Create(
                    src,
                    DamageType.Attack,
                    finalDmg,
                    false,
                    !ignoreDef,
                    fengRui,
                    "FX_DefaultdHit");
                target.OnHit(info);
                int hpAfter = target.battleTempData != null ? target.battleTempData.hp : 0;
                int actualLoss = hpBefore > hpAfter ? (hpBefore - hpAfter) : 0;

                if (onHitList != null && !IsCharacterDead(src) && !IsCharacterDead(target) && _triggerDepth < MaxTriggerRecursionDepth)
                {
                    _triggerDepth++;
                    try
                    {
                        for (int k = 0; k < onHitList.Count; k++)
                        {
                            PendingOnHitEntry entry = onHitList[k];
                            var adapter = new BattleEffectAdapter(this, src, target, null, null, null, entry.BaseCardId);
                            adapter.SeedLocalContext(actualLoss, actualLoss > 0);
                            var atkSink = new SecondaryAttackSink(this, src, target);
                            EffectEvaluator.ExecuteAllSync(entry.Steps, adapter, adapter, atkSink.OnAttack);
                        }
                    }
                    finally
                    {
                        _triggerDepth--;
                    }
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
