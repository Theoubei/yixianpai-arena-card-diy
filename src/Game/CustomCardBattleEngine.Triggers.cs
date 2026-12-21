#if YX_GAME
using System;
using System.Collections.Generic;
using ArenaCardDiy.Core;
using Proto;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    public sealed partial class CustomCardBattleEngine
    {
        // ── 回合开始 / 回合结束 / 掉血与回复触发器 ─────────────────────────

        bool OnTurnStartViaKeYin(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                IncrementTurnNumber(owner);
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(owner, EffectCatalog.TrigTurnStart, false, _playSeq, null, null);
                }
            }
            return true;
        }

        void OnTurnEndedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            RestoreAllPendingWaives();
            RestoreAllTouchedConfigs();
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                RestoreTurnActionAgainCapDelta(owner);
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(owner, EffectCatalog.TrigTurnEnd, false, _playSeq, null, null);
                }
            }
        }

        void OnAfterHpModifyPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return;
            int hpDelta = (int)h.Args[0];
            if (hpDelta == 0) return;

            BattleCharacter target = h.Instance as BattleCharacter;
            if (target == null) return;

            if (hpDelta > 0)
            {
                // 持续效果替换器：恢复生命时替换或额外转化
                if (!_inReplaceApply && _activeReplaces.Count > 0)
                {
                    bool replaced = TryRunReplaces(target, EffectCatalog.RepHeal, 0, hpDelta);
                    if (replaced)
                    {
                        _inReplaceApply = true;
                        try { target.ModifyHp(-hpDelta, 0f, false, 0, true); }
                        finally { _inReplaceApply = false; }
                    }
                }
                return;
            }

            // hpDelta < 0：实际掉血 → 记入击伤标记与本次攻击伤害统计
            int dmg = -hpDelta;
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Dst == target)
                {
                    _cardStack[i].WoundedEnemy = true;
                }
            }
            for (int i = _calcAttackStack.Count - 1; i >= 0; i--)
            {
                if (_calcAttackStack[i].Dst == target)
                {
                    _calcAttackStack[i].Wounded = true;
                    _calcAttackStack[i].DamageDealt += dmg;
                }
            }

            if (_activeTriggers.Count == 0) return;

            FireTriggers(target, EffectCatalog.TrigOnHit, false, _playSeq, null, null);
            BattleCharacter attacker = ResolveOpponent(target);
            if (attacker != null)
            {
                FireTriggers(attacker, EffectCatalog.TrigOnWound, false, _playSeq, null, null);
            }
        }

        // ── 下一次攻击附带效果 + 虚弱/破绽倍率增减（CalculateAttack & DamageInfo.Create） ─

        bool OnCalculateAttackPrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter src = h.Instance as BattleCharacter;
            if (src == null) return true;
            BattleCharacter dst = ResolveOpponent(src);

            var frame = new CalcAttackFrame();
            frame.Src = src;
            frame.Dst = dst;

            // 匹配并消费「下一次攻击附带」附魔（对自制攻击牌与原版攻击牌全部生效！）
            if (_activeAttackEnchants.Count > 0 && h.Args != null && h.Args.Length >= 2 && (h.Args[1] is int))
            {
                int bonusDmg = 0;
                bool needIgnoreDef = false;
                int maxQiShi = 1;
                int maxJianYi = 1;

                for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                {
                    ActiveAttackEnchant enc = _activeAttackEnchants[i];
                    if (enc.Owner != src) continue;
                    if (enc.RegisteredOnPlaySeq == _playSeq && _cardStack.Count > 0 && _cardStack[_cardStack.Count - 1].Src == src)
                    {
                        // 同一张牌内的后续攻击不误吞同牌刚挂的「下一次攻击」？
                        // 若牌内先挂下次攻击再自身攻击则直接生效（允许“下次攻击+5，6攻”连写！）
                    }
                    if (enc.RemainingCharges <= 0)
                    {
                        _activeAttackEnchants.RemoveAt(i);
                        continue;
                    }

                    enc.RemainingCharges--;
                    if (enc.RemainingCharges <= 0) _activeAttackEnchants.RemoveAt(i);

                    bonusDmg += enc.BonusDamage;
                    if (enc.IgnoreDef) needIgnoreDef = true;
                    if (enc.QiShiMult > maxQiShi) maxQiShi = enc.QiShiMult;
                    if (enc.JianYiMult > maxJianYi) maxJianYi = enc.JianYiMult;
                    if (enc.OnHitSteps != null && enc.OnHitSteps.Count > 0)
                    {
                        if (frame.PendingOnHit == null) frame.PendingOnHit = new List<PendingOnHitEntry>();
                        var entry = new PendingOnHitEntry();
                        entry.Steps = enc.OnHitSteps;
                        entry.BaseCardId = enc.BaseCardId;
                        frame.PendingOnHit.Add(entry);
                    }
                }

                if (maxJianYi > 1)
                {
                    int curJy = src.GetBuffValue(BuffType.JianYi);
                    if (curJy > 0) bonusDmg += curJy * (maxJianYi - 1);
                }
                if (bonusDmg != 0)
                {
                    int curSrcAtk = (int)h.Args[1];
                    long nextAtk = (long)curSrcAtk + (long)bonusDmg;
                    if (nextAtk < 1) nextAtk = 1;
                    if (nextAtk > int.MaxValue) nextAtk = int.MaxValue;
                    h.Args[1] = (int)nextAtk;
                }
                if (needIgnoreDef)
                {
                    frame.SavedIgnoreDef = src.GetBuffValue(BuffType.WuShiFangYu);
                    frame.RestoreIgnoreDef = true;
                    if (frame.SavedIgnoreDef < 1) src.SetBuffValue(BuffType.WuShiFangYu, 1);
                }
                if (maxQiShi > 1)
                {
                    frame.SavedQiShiMult = src.GetBuffValue(BuffType.QiShiBeiLv);
                    frame.RestoreQiShiMult = true;
                    if (frame.SavedQiShiMult < maxQiShi) src.SetBuffValue(BuffType.QiShiBeiLv, maxQiShi);
                }
            }

            _calcAttackStack.Add(frame);
            return true;
        }

        void OnCalculateAttackPostfix(HookContext h)
        {
            if (_calcAttackStack.Count == 0) return;
            CalcAttackFrame frame = _calcAttackStack[_calcAttackStack.Count - 1];
            _calcAttackStack.RemoveAt(_calcAttackStack.Count - 1);

            if (frame.RestoreIgnoreDef && frame.Src != null)
            {
                int cur = frame.Src.GetBuffValue(BuffType.WuShiFangYu);
                if (cur > frame.SavedIgnoreDef) frame.Src.SetBuffValue(BuffType.WuShiFangYu, frame.SavedIgnoreDef);
            }
            if (frame.RestoreQiShiMult && frame.Src != null)
            {
                frame.Src.SetBuffValue(BuffType.QiShiBeiLv, frame.SavedQiShiMult);
            }

            if (frame.PendingOnHit != null && frame.Src != null && frame.Dst != null
                && !IsCharacterDead(frame.Src) && !IsCharacterDead(frame.Dst)
                && _triggerDepth < MaxTriggerRecursionDepth)
            {
                _triggerDepth++;
                try
                {
                    for (int i = 0; i < frame.PendingOnHit.Count; i++)
                    {
                        PendingOnHitEntry entry = frame.PendingOnHit[i];
                        var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, null, null, null, entry.BaseCardId);
                        adapter.SeedLocalContext(frame.DamageDealt, frame.Wounded);
                        var atkSink = new SecondaryAttackSink(this, frame.Src, frame.Dst);
                        EffectEvaluator.ExecuteAllSync(entry.Steps, adapter, adapter, atkSink.OnAttack);
                    }
                }
                catch (Exception ex)
                {
                    if (_ctx != null) _ctx.Log.Error("下一次攻击附带效果执行异常", ex);
                }
                finally
                {
                    _triggerDepth--;
                }
            }
        }

        bool OnDamageInfoCreatePrefix(HookContext h)
        {
            if (_calcAttackStack.Count == 0 || _activePotencies.Count == 0 || !ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 3 || !(h.Args[2] is int)) return true;

            int dmgTypeInt = -1;
            if (h.Args[1] is DamageType) dmgTypeInt = (int)(DamageType)h.Args[1];
            else if (h.Args[1] is int) dmgTypeInt = (int)h.Args[1];
            if (dmgTypeInt != (int)DamageType.Attack) return true;

            CalcAttackFrame top = _calcAttackStack[_calcAttackStack.Count - 1];
            BattleCharacter attacker = top.Src;
            BattleCharacter defender = top.Dst;
            if (attacker == null || defender == null) return true;

            bool hasXuRuo = attacker.HasBuff(BuffType.XuRuo) && !attacker.HasBuff(BuffType.WuShiXuRuo);
            bool hasPoZhan = defender.HasBuff(BuffType.PoZhan);
            if (!hasXuRuo && !hasPoZhan) return true;

            int xuruoDelta = hasXuRuo ? GetPotencyDeltaPct(attacker, EffectCatalog.PotencyXuRuo) : 0;
            int pozhanDelta = hasPoZhan ? GetPotencyDeltaPct(defender, EffectCatalog.PotencyPoZhan) : 0;
            if (xuruoDelta == 0 && pozhanDelta == 0) return true;

            double baseMult = 1.0;
            if (hasPoZhan)
            {
                double pz = defender.HasBuff(BuffType.YinFuYuJian)
                    ? (defender.GetBuffValue(BuffType.YinFuYuJian) / 100.0)
                    : 0.4;
                baseMult += pz;
            }
            if (hasXuRuo)
            {
                double xr = attacker.HasBuff(BuffType.YinFuYuJian)
                    ? (attacker.GetBuffValue(BuffType.YinFuYuJian) / 100.0)
                    : 0.4;
                baseMult -= xr;
            }
            if (defender.HasBuff(BuffType.QianDun)) baseMult -= 0.4;

            double newMult = baseMult + (pozhanDelta / 100.0) - (xuruoDelta / 100.0);
            if (baseMult < 0.05) baseMult = 0.05;
            if (newMult < 0.05) newMult = 0.05;

            int origDmg = (int)h.Args[2];
            if (origDmg <= 0) return true;
            double scaled = origDmg * (newMult / baseMult);
            int adjusted = (int)Math.Floor(scaled + 1e-6);
            if (adjusted < 1) adjusted = 1;
            h.Args[2] = adjusted;
            return true;
        }

        // ── 持续属性/Buff 增益修改器 + 持续效果替换器 ──────────────────────

        bool OnModifyTiPoPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepTiPo, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModTiPo, 0);
            return true;
        }

        bool OnModifyBuffValuePrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 2 || !(h.Args[1] is int)) return true;
            int buffId = 0;
            if (h.Args[0] is BuffType) buffId = (int)(BuffType)h.Args[0];
            else if (h.Args[0] is int) buffId = (int)h.Args[0];
            if (buffId <= 0 || buffId == EffectCatalog.BuffTiPo) return true;

            if (TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepBuff, buffId)) return true;
            if (EffectCatalog.IsDebuff(buffId) && TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepDebuffAny, buffId)) return true;

            if (!_inModifierApply && _activeModifiers.Count > 0)
            {
                ApplyModifierDelta(h, 1, EffectCatalog.ModBuff, buffId);
            }
            return true;
        }

        bool OnModifyDefPrefix(HookContext h)
        {
            if (TryHandleFallbackCastSentinel(h)) return true;
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepDef, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModDef, 0);
            return true;
        }

        bool OnModifyAnimaPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepAnima, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModAnima, 0);
            return true;
        }

        bool OnModifyMaxHpPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepMaxHp, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModMaxHp, 0);
            return true;
        }

        bool TryInterceptReplaceOnDelta(HookContext h, int deltaArgIdx, string repSourceKind, int buffId)
        {
            if (_inReplaceApply || _activeReplaces.Count == 0 || !ArenaDetector.IsInArena()) return false;
            if (h.Args == null || h.Args.Length <= deltaArgIdx || !(h.Args[deltaArgIdx] is int)) return false;
            int delta = (int)h.Args[deltaArgIdx];
            if (delta <= 0) return false;

            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return false;

            bool replaced = TryRunReplaces(owner, repSourceKind, buffId, delta);
            if (replaced)
            {
                h.Args[deltaArgIdx] = 0;
            }
            return replaced;
        }

        bool TryRunReplaces(BattleCharacter owner, string repSourceKind, int buffId, int origDelta)
        {
            if (_inReplaceApply || _activeReplaces.Count == 0 || owner == null || origDelta <= 0) return false;
            if (_triggerDepth >= MaxTriggerRecursionDepth) return false;

            BattleCharacter opponent = ResolveOpponent(owner);
            bool anyFullReplace = false;

            _inReplaceApply = true;
            _triggerDepth++;
            try
            {
                for (int i = 0; i < _activeReplaces.Count; i++)
                {
                    ActiveReplace r = _activeReplaces[i];
                    if (r.Owner != owner) continue;
                    if (!string.Equals(r.SourceKind, repSourceKind, StringComparison.Ordinal)) continue;
                    if (repSourceKind == EffectCatalog.RepBuff && r.SourceBuffId != buffId) continue;
                    if (r.MaxTriggers > 0 && r.TriggeredCount >= r.MaxTriggers) continue;

                    r.TriggeredCount++;
                    if (r.Mode == EffectCatalog.RepModeReplace) anyFullReplace = true;

                    if (r.Steps != null && r.Steps.Count > 0 && opponent != null
                        && !IsCharacterDead(owner) && !IsCharacterDead(opponent))
                    {
                        var adapter = new BattleEffectAdapter(this, owner, opponent, null, null, null, r.BaseCardId);
                        adapter.SeedLocalContext(origDelta, false);
                        var atkSink = new SecondaryAttackSink(this, owner, opponent);
                        EffectEvaluator.ExecuteAllSync(r.Steps, adapter, adapter, atkSink.OnAttack);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("持续效果替换器执行异常", ex);
            }
            finally
            {
                _triggerDepth--;
                _inReplaceApply = false;
            }
            return anyFullReplace;
        }

        void ApplyModifierDelta(HookContext h, int deltaArgIdx, string targetKind, int buffId)
        {
            if (_inModifierApply || _activeModifiers.Count == 0 || !ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length <= deltaArgIdx || !(h.Args[deltaArgIdx] is int)) return;
            int delta = (int)h.Args[deltaArgIdx];
            if (delta <= 0) return;

            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return;

            ActiveCardFrame topFrame = _cardStack.Count > 0 ? _cardStack[_cardStack.Count - 1] : null;
            CardConfig topCfg = (topFrame != null && topFrame.Src == owner && topFrame.Action != null)
                ? topFrame.Action.cardConfig
                : null;
            CardItem topItem = (topFrame != null && topFrame.Src == owner) ? topFrame.CardItem : null;

            int extra = 0;
            for (int i = 0; i < _activeModifiers.Count; i++)
            {
                ActiveModifier mod = _activeModifiers[i];
                if (mod.Owner != owner) continue;
                if (!string.Equals(mod.TargetKind, targetKind, StringComparison.Ordinal)) continue;
                if (targetKind == EffectCatalog.ModBuff && mod.BuffId != buffId) continue;
                if (!string.IsNullOrEmpty(mod.FilterName) && !MatchesCardFilter(owner, topCfg, topItem, mod.FilterName)) continue;
                if (mod.MaxTriggers > 0 && mod.TriggeredCount >= mod.MaxTriggers) continue;

                mod.TriggeredCount++;
                extra += mod.Bonus;
            }

            if (extra != 0)
            {
                long sum = (long)delta + (long)extra;
                if (sum < 0) sum = 0;
                h.Args[deltaArgIdx] = sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        // ── 规则注册与触发器派发 ──────────────────────────────────────────

        void RegisterPlayRulesFromPlan(ActiveCardFrame frame, StarEffectPlan plan)
        {
            if (frame == null || plan == null || plan.IsPassiveCard) return;
            RegisterPlanTriggers(frame.Src, frame.CardItem, plan, frame.BaseCardId, frame.PlaySeq, true);
            RegisterPlanModifiers(frame.Src, plan, true);
            RegisterPlanReplaces(frame.Src, plan, frame.BaseCardId, frame.PlaySeq, true);
            RegisterPlanPotencies(frame.Src, frame.Dst, plan, true);
        }

        void RegisterPlanTriggers(BattleCharacter owner, CardItem ci, StarEffectPlan plan, int baseId, int playSeq, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Triggers.Count == 0) return;
            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                TriggerHook th = plan.Triggers[i];
                if (th == null || th.Steps.Count == 0) continue;
                if (skipPassiveInDeck && th.PassiveInDeck) continue;
                AddActiveTrigger(owner, ci, th, baseId, playSeq);
            }
        }

        void AddActiveTrigger(BattleCharacter owner, CardItem ci, TriggerHook th, int baseId, int playSeq)
        {
            var active = new ActiveTrigger();
            active.Owner = owner;
            active.Timing = th.Timing;
            active.FilterName = th.FilterName ?? "";
            active.MaxTriggers = th.MaxTriggers;
            active.TriggeredCount = 0;
            active.Steps = th.Steps;
            active.SourceCardItem = ci;
            active.RegisteredOnPlaySeq = playSeq;
            active.BaseCardId = baseId;
            _activeTriggers.Add(active);
        }

        void RegisterPlanModifiers(BattleCharacter owner, StarEffectPlan plan, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Modifiers.Count == 0) return;
            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                StatModifierHook m = plan.Modifiers[i];
                if (m == null || m.Bonus == 0) continue;
                if (skipPassiveInDeck && m.PassiveInDeck) continue;
                AddActiveModifier(owner, m);
            }
        }

        void AddActiveModifier(BattleCharacter owner, StatModifierHook m)
        {
            var active = new ActiveModifier();
            active.Owner = owner;
            active.TargetKind = m.TargetKind;
            active.BuffId = m.BuffId;
            active.FilterName = m.FilterName ?? "";
            active.Bonus = m.Bonus;
            active.MaxTriggers = m.MaxTriggers;
            active.TriggeredCount = 0;
            _activeModifiers.Add(active);
        }

        void RegisterPlanReplaces(BattleCharacter owner, StarEffectPlan plan, int baseId, int playSeq, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Replaces.Count == 0) return;
            for (int i = 0; i < plan.Replaces.Count; i++)
            {
                EffectReplaceRule r = plan.Replaces[i];
                if (r == null || r.Steps.Count == 0) continue;
                if (skipPassiveInDeck && r.PassiveInDeck) continue;
                AddActiveReplace(owner, r, baseId, playSeq);
            }
        }

        void AddActiveReplace(BattleCharacter owner, EffectReplaceRule r, int baseId, int playSeq)
        {
            var active = new ActiveReplace();
            active.Owner = owner;
            active.SourceKind = r.SourceKind;
            active.SourceBuffId = r.SourceBuffId;
            active.FilterName = r.FilterName ?? "";
            active.Mode = r.Mode;
            active.MaxTriggers = r.MaxTriggers;
            active.TriggeredCount = 0;
            active.Steps = r.Steps;
            active.RegisteredOnPlaySeq = playSeq;
            active.BaseCardId = baseId;
            _activeReplaces.Add(active);
        }

        void RegisterPlanPotencies(BattleCharacter owner, BattleCharacter opponent, StarEffectPlan plan, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Potencies.Count == 0) return;
            for (int i = 0; i < plan.Potencies.Count; i++)
            {
                DebuffPotencyRule p = plan.Potencies[i];
                if (p == null || p.DeltaPct == 0) continue;
                if (skipPassiveInDeck && p.PassiveInDeck) continue;
                BattleCharacter target = p.Target == EffectCatalog.TargetEnemy ? opponent : owner;
                if (target != null) RegisterPotency(target, p.DebuffKind, p.DeltaPct);
            }
        }

        void RegisterPotency(BattleCharacter target, string debuffKind, int deltaPct)
        {
            if (target == null || deltaPct == 0) return;
            var p = new ActivePotency();
            p.Owner = target;
            p.DebuffKind = EffectCatalog.NormalizePotencyTarget(debuffKind);
            p.DeltaPct = deltaPct;
            _activePotencies.Add(p);
        }

        int GetPotencyDeltaPct(BattleCharacter target, string debuffKind)
        {
            if (target == null || _activePotencies.Count == 0) return 0;
            int sum = 0;
            for (int i = 0; i < _activePotencies.Count; i++)
            {
                ActivePotency p = _activePotencies[i];
                if (p.Owner == target && string.Equals(p.DebuffKind, debuffKind, StringComparison.Ordinal))
                {
                    sum += p.DeltaPct;
                }
            }
            return sum;
        }

        void FireTriggers(BattleCharacter owner, string timing, bool skipCurrentPlaySeq, int currentSeq, CardConfig playedCfg, CardItem playedItem)
        {
            if (owner == null || _triggerDepth >= MaxTriggerRecursionDepth) return;
            if (IsCharacterDead(owner)) return;

            BattleCharacter opponent = ResolveOpponent(owner);
            if (opponent == null || IsCharacterDead(opponent)) return;

            bool isCardTiming = timing == EffectCatalog.TrigBeforeCard || timing == EffectCatalog.TrigAfterCard
                || timing == EffectCatalog.TrigEnemyBeforeCard || timing == EffectCatalog.TrigEnemyAfterCard;
            BattleCharacter cardActor = (timing == EffectCatalog.TrigEnemyBeforeCard || timing == EffectCatalog.TrigEnemyAfterCard)
                ? opponent
                : owner;

            _triggerDepth++;
            try
            {
                for (int i = 0; i < _activeTriggers.Count; i++)
                {
                    ActiveTrigger trig = _activeTriggers[i];
                    if (trig.Owner != owner) continue;
                    if (!string.Equals(trig.Timing, timing, StringComparison.Ordinal)) continue;
                    if (skipCurrentPlaySeq && trig.RegisteredOnPlaySeq == currentSeq) continue;
                    if (isCardTiming)
                    {
                        // 不触发注册该持续/被动效果的那张牌自身（例如「逍遥猫爪」不误触发自己的“使用猫牌时”）
                        if (playedItem != null && trig.SourceCardItem != null && playedItem == trig.SourceCardItem) continue;
                        if (!string.IsNullOrEmpty(trig.FilterName) && !MatchesCardFilter(cardActor, playedCfg, playedItem, trig.FilterName)) continue;
                    }
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) continue;

                    trig.TriggeredCount++;

                    var adapter = new BattleEffectAdapter(this, owner, opponent, null, trig.SourceCardItem, null, trig.BaseCardId);
                    var atkSink = new SecondaryAttackSink(this, owner, opponent);
                    EffectEvaluator.ExecuteAllSync(trig.Steps, adapter, adapter, atkSink.OnAttack);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义持续触发器执行异常（" + timing + "）", ex);
            }
            finally
            {
                _triggerDepth--;
            }
        }
    }
}
#endif
