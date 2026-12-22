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
            bool hasJianYiLiuZhuan = src.HasBuff(BuffType.JianYiLiuZhuan);
            int fengRui = src.GetBuffValue(BuffType.FengRui);

            for (int h = 0; h < hits; h++)
            {
                if (IsCharacterDead(src) || IsCharacterDead(target)) break;

                int bonusDmg = 0;
                bool enchantIgnoreDef = false;
                int qiShiMult = op.QiShiMult < 1 ? 1 : op.QiShiMult;
                int jianYiMult = op.JianYiMult < 1 ? 1 : op.JianYiMult;
                List<PendingOnHitEntry> onHitList = null;

                if (op.TargetEnemy && _activeAttackEnchants.Count > 0)
                {
                    for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                    {
                        ActiveAttackEnchant enc = _activeAttackEnchants[i];
                        if (enc.Owner != src) continue;
                        if (enc.RemainingCharges <= 0) { _activeAttackEnchants.RemoveAt(i); continue; }
                        enc.RemainingCharges--;
                        if (enc.RemainingCharges <= 0) _activeAttackEnchants.RemoveAt(i);

                        bonusDmg += enc.BonusDamage;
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
                dmg += src.GetBuffValue(BuffType.JiaGong);
                dmg -= src.GetBuffValue(BuffType.JianGong);

                int qiShi = src.GetBuffValue(BuffType.QiShi);
                if (qiShi > 0) dmg += (long)qiShi * (long)qiShiMult;

                int jianYi = src.GetBuffValue(BuffType.JianYi);
                if (jianYi > 0)
                {
                    dmg += (long)jianYi * (long)jianYiMult;
                    if (!hasJianYiLiuZhuan) src.RemoveBuff(BuffType.JianYi);
                }

                if (dmg < 1) dmg = 1;

                // 叠加原版虚弱/破绽 + 自定义虚弱/破绽倍率增减
                double mult = 1.0;
                if (src.HasBuff(BuffType.XuRuo) && !src.HasBuff(BuffType.WuShiXuRuo))
                {
                    double xr = src.HasBuff(BuffType.YinFuYuJian) ? (src.GetBuffValue(BuffType.YinFuYuJian) / 100.0) : 0.4;
                    xr += GetPotencyDeltaPct(src, EffectCatalog.PotencyXuRuo) / 100.0;
                    mult -= xr;
                }
                if (target.HasBuff(BuffType.PoZhan))
                {
                    double pz = target.HasBuff(BuffType.YinFuYuJian) ? (target.GetBuffValue(BuffType.YinFuYuJian) / 100.0) : 0.4;
                    pz += GetPotencyDeltaPct(target, EffectCatalog.PotencyPoZhan) / 100.0;
                    mult += pz;
                }
                if (target.HasBuff(BuffType.QianDun)) mult -= 0.4;
                if (mult < 0.05) mult = 0.05;

                double finalDouble = Math.Floor(dmg * mult + 1e-6);
                int finalDmg = finalDouble < 1.0 ? 1 : (finalDouble > int.MaxValue ? int.MaxValue : (int)finalDouble);

                bool ignoreDef = op.IgnoreDef || enchantIgnoreDef;
                if (!ignoreDef && src.HasBuff(BuffType.WuShiFangYu))
                {
                    ignoreDef = true;
                    src.ModifyBuffValue(BuffType.WuShiFangYu, -1);
                }

                // 木刺（原生 645）：攻击时吸取等量生命
                int muCi = src.GetBuffValue(BuffType.MuCi);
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
