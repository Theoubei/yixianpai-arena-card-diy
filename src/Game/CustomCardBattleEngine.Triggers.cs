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

        const int BuffJiLuHuiHeShu = 795;

        void OnTurnStartConfirmed(BattleCharacter owner)
        {
            if (owner == null) return;
            IncrementTurnNumber(owner);
            ResetTurnAttackCount(owner);
            ResetTurnPlayCount(owner);
            RotateTurnDefGained(owner);
            ClearSharedFiredForOwner(owner);
            AddAwaitingPostDefTurnStart(owner);
            if (GetTurnNumber(owner) > 1)
            {
                TickTimedRulesForOwner(owner);
            }
            if (_activeTriggers.Count > 0)
            {
                FireTriggers(owner, EffectCatalog.TrigTurnStart, false, _playSeq, null, null, false);
            }
        }

        void OnTurnEndedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            RestoreAllPendingWaives();
            RestoreAllTouchedConfigs();
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                ConsumeAwaitingPostDefTurnStart(owner);
                RestoreTurnActionAgainCapDelta(owner);
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(owner, EffectCatalog.TrigTurnEnd, false, _playSeq, null, null, false);
                }
                ClearSharedFiredForOwner(owner);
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

            FireTriggers(target, EffectCatalog.TrigOnHit, false, _playSeq, null, null, false);
            BattleCharacter attacker = ResolveOpponent(target);
            if (attacker != null)
            {
                FireTriggers(attacker, EffectCatalog.TrigOnWound, false, _playSeq, null, null, false);
            }
        }

        // ── 下一次攻击附带效果 + 虚弱/破绽倍率增减（CalculateAttack & DamageInfo.Create） ─

        bool OnCalculateAttackPrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter src = h.Instance as BattleCharacter;
            if (src == null) return true;
            TrackBattleChar(src);
            BattleCharacter dst = (h.Args != null && h.Args.Length >= 2) ? (h.Args[1] as BattleCharacter) : null;
            if (dst == null) dst = ResolveOpponent(src);
            TrackBattleChar(dst);

            var frame = new CalcAttackFrame();
            frame.Src = src;
            frame.Dst = dst;

            ActiveCardFrame topCard = _cardStack.Count > 0 ? _cardStack[_cardStack.Count - 1] : null;
            bool isTopOwner = topCard != null && topCard.Src == src;
            if (isTopOwner)
            {
                topCard.AttackHitCount++;
                topCard.DidAttack = true;
            }
            IncrementTurnAttackCount(src);

            // 被攻击前抢先触发器（如金灵·听风：自身下1次被攻击时，先发动1次攻；若击杀攻击者则中止本次受击）
            if (dst != null && _activeTriggers.Count > 0)
            {
                FireTriggers(dst, EffectCatalog.TrigBeforeAttacked, false, _playSeq, null, null, false);
                if (IsCharacterDead(src))
                {
                    frame.Skipped = true;
                    _calcAttackStack.Add(frame);
                    h.Skip(null);
                    return false;
                }
            }

            CardConfig topCfg = (isTopOwner && topCard.Action != null) ? topCard.Action.cardConfig : null;
            bool isTopLianBeng = IsCardLianBengPassThrough(topCfg);

            // 匹配并消费「下一次攻击附带」附魔（2026-12-31 新签名：CalculateAttack(CardExecutionContext, BattleCharacter, int) -> Args[2] 为伤害）
            if (_activeAttackEnchants.Count > 0 && h.Args != null && h.Args.Length >= 3 && (h.Args[2] is int))
            {
                int bonusDmg = 0;
                bool needIgnoreDef = false;
                int maxQiShi = 1;
                int maxJianYi = 1;

                for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                {
                    ActiveAttackEnchant enc = _activeAttackEnchants[i];
                    if (enc.Owner != src) continue;
                    if (enc.RemainingCharges <= 0)
                    {
                        _activeAttackEnchants.RemoveAt(i);
                        continue;
                    }
                    if (!string.IsNullOrEmpty(enc.FilterName))
                    {
                        if (enc.RegisteredOnPlaySeq == _playSeq) continue;
                        if (!isTopOwner || topCfg == null) continue;
                        if (topCard.AttackHitCount > 1) continue;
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
                    int curJy = CharGetBuffValue(src, BuffType.JianYi);
                    if (curJy > 0) bonusDmg += curJy * (maxJianYi - 1);
                }
                if (bonusDmg != 0)
                {
                    int curSrcAtk = (int)h.Args[2];
                    long nextAtk = (long)curSrcAtk + (long)bonusDmg;
                    if (nextAtk < 1) nextAtk = 1;
                    if (nextAtk > int.MaxValue) nextAtk = int.MaxValue;
                    h.Args[2] = (int)nextAtk;
                }
                if (needIgnoreDef)
                {
                    frame.SavedIgnoreDef = CharGetBuffValue(src, BuffType.WuShiFangYu);
                    frame.RestoreIgnoreDef = true;
                    if (frame.SavedIgnoreDef < 1) CharSetBuffValue(src, BuffType.WuShiFangYu, 1);
                }
                if (maxQiShi > 1)
                {
                    frame.SavedQiShiMult = CharGetBuffValue(src, BuffType.QiShiBeiLv);
                    frame.RestoreQiShiMult = true;
                    if (frame.SavedQiShiMult < maxQiShi) CharSetBuffValue(src, BuffType.QiShiBeiLv, maxQiShi);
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
            if (frame.Skipped) return;

            if (frame.RestoreIgnoreDef && frame.Src != null)
            {
                int cur = CharGetBuffValue(frame.Src, BuffType.WuShiFangYu);
                if (cur > frame.SavedIgnoreDef) CharSetBuffValue(frame.Src, BuffType.WuShiFangYu, frame.SavedIgnoreDef);
            }
            if (frame.RestoreQiShiMult && frame.Src != null)
            {
                CharSetBuffValue(frame.Src, BuffType.QiShiBeiLv, frame.SavedQiShiMult);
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
            if ((_activePotencies.Count == 0 && _activeDamageReduces.Count == 0) || !ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 3 || !(h.Args[2] is int)) return true;

            int dmgTypeInt = -1;
            if (h.Args[1] is DamageType) dmgTypeInt = (int)(DamageType)h.Args[1];
            else if (h.Args[1] is int) dmgTypeInt = (int)h.Args[1];

            int origDmg = (int)h.Args[2];
            if (origDmg <= 0) return true;

            BattleCharacter attacker = null;
            BattleCharacter defender = null;
            if (_calcAttackStack.Count > 0 && dmgTypeInt == (int)DamageType.Attack)
            {
                CalcAttackFrame top = _calcAttackStack[_calcAttackStack.Count - 1];
                attacker = top.Src;
                defender = top.Dst;
            }
            else
            {
                attacker = h.Args[0] as BattleCharacter;
                defender = ResolveOpponent(attacker);
            }

            // 1. 虚弱 / 破绽倍率增减（仅原生攻击路径；次级攻击已在 ExecuteSecondaryAttack 中结算，避免重复缩放）
            if (_calcAttackStack.Count > 0 && dmgTypeInt == (int)DamageType.Attack && _activePotencies.Count > 0 && attacker != null && defender != null)
            {
                bool hasXuRuo = CharHasBuff(attacker, BuffType.XuRuo) && !CharHasBuff(attacker, BuffType.WuShiXuRuo);
                bool hasPoZhan = CharHasBuff(defender, BuffType.PoZhan);
                if (hasXuRuo || hasPoZhan)
                {
                    int xuruoDelta = hasXuRuo ? GetPotencyDeltaPct(attacker, EffectCatalog.PotencyXuRuo) : 0;
                    int pozhanDelta = hasPoZhan ? GetPotencyDeltaPct(defender, EffectCatalog.PotencyPoZhan) : 0;
                    if (xuruoDelta != 0 || pozhanDelta != 0)
                    {
                        double baseMult = 1.0;
                        if (hasPoZhan)
                        {
                            double pz = CharHasBuff(defender, BuffType.YinFuYuJian)
                                ? (CharGetBuffValue(defender, BuffType.YinFuYuJian) / 100.0)
                                : 0.4;
                            baseMult += pz;
                        }
                        if (hasXuRuo)
                        {
                            double xr = CharHasBuff(attacker, BuffType.YinFuYuJian)
                                ? (CharGetBuffValue(attacker, BuffType.YinFuYuJian) / 100.0)
                                : 0.4;
                            baseMult -= xr;
                        }
                        if (CharHasBuff(defender, BuffType.QianDun)) baseMult -= 0.4;

                        double newMult = baseMult + (pozhanDelta / 100.0) - (xuruoDelta / 100.0);
                        if (baseMult < 0.05) baseMult = 0.05;
                        if (newMult < 0.05) newMult = 0.05;

                        double scaled = origDmg * (newMult / baseMult);
                        int adjusted = (int)Math.Floor(scaled + 1e-6);
                        if (adjusted < 1) adjusted = 1;
                        origDmg = adjusted;
                        h.Args[2] = origDmg;
                    }
                }
            }

            // 2. 减伤次数盾（下 N 次受到的攻击或伤害减 X，最低为 1；覆盖 Attack / Damage / ReflectDamage）
            if (_activeDamageReduces.Count > 0 && defender != null
                && (dmgTypeInt == (int)DamageType.Attack || dmgTypeInt == (int)DamageType.Damage || dmgTypeInt == (int)DamageType.ReflectDamage))
            {
                int totalReduce = 0;
                bool hudChanged = false;
                for (int i = _activeDamageReduces.Count - 1; i >= 0; i--)
                {
                    ActiveDamageReduce dr = _activeDamageReduces[i];
                    if (dr.Owner != defender) continue;
                    if (dr.RemainingCharges <= 0)
                    {
                        _activeDamageReduces.RemoveAt(i);
                        continue;
                    }
                    totalReduce += dr.ReduceAmount;
                    dr.RemainingCharges--;
                    if (dr.RemainingCharges <= 0) _activeDamageReduces.RemoveAt(i);
                    hudChanged = true;
                }
                if (totalReduce > 0)
                {
                    int nextDmg = origDmg - totalReduce;
                    if (nextDmg < 1) nextDmg = 1;
                    h.Args[2] = nextDmg;
                }
                if (hudChanged) RefreshStatusHud(defender);
            }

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
            int buffId = 0;
            int beforeVal = 0;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (h.Args != null && h.Args.Length >= 2)
            {
                if (h.Args[0] is BuffType) buffId = (int)(BuffType)h.Args[0];
                else if (h.Args[0] is int) buffId = (int)h.Args[0];
            }
            if (owner != null) TrackBattleChar(owner);
            if (owner != null && buffId > 0)
            {
                bool prevRead = _inAliasRead;
                _inAliasRead = true;
                try { beforeVal = CharGetBuffValue(owner, (BuffType)buffId); }
                finally { _inAliasRead = prevRead; }
            }
            if (_buffBeforeDepth < _buffBeforeStack.Length)
            {
                _buffBeforeStack[_buffBeforeDepth] = beforeVal;
                _buffIdStack[_buffBeforeDepth] = buffId;
            }
            _buffBeforeDepth++;

            if (!ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 2 || !(h.Args[1] is int)) return true;
            if (buffId <= 0 || buffId == EffectCatalog.BuffTiPo) return true;

            // BattleCharacter.OnTurnStarted 首条无条件调用 ModifyBuffValue(795, +1)：
            // 零新增钩子、同步触发、无刻印牌或无法行动时也 100% 稳定触发每回合开始与限时规则倒计时
            if (buffId == BuffJiLuHuiHeShu && (int)h.Args[1] > 0)
            {
                if (owner != null) OnTurnStartConfirmed(owner);
                return true;
            }

            if (TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepBuff, buffId)) return true;
            if (EffectCatalog.IsDebuff(buffId) && TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepDebuffAny, buffId)) return true;

            if (!_inModifierApply && _activeModifiers.Count > 0)
            {
                ApplyModifierDelta(h, 1, EffectCatalog.ModBuff, buffId);
            }
            return true;
        }

        void OnModifyBuffValuePostfix(HookContext h)
        {
            int beforeVal = 0;
            int buffId = 0;
            if (_buffBeforeDepth > 0)
            {
                _buffBeforeDepth--;
                if (_buffBeforeDepth < _buffBeforeStack.Length)
                {
                    beforeVal = _buffBeforeStack[_buffBeforeDepth];
                    buffId = _buffIdStack[_buffBeforeDepth];
                }
            }
            if (!ArenaDetector.IsInArena() || _activeTriggers.Count == 0 || buffId <= 0) return;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return;
            int afterVal;
            bool prevRead = _inAliasRead;
            _inAliasRead = true;
            try { afterVal = CharGetBuffValue(owner, (BuffType)buffId); }
            finally { _inAliasRead = prevRead; }
            int gained = afterVal - beforeVal;
            if (gained > 0)
            {
                FireGainTriggers(owner, false, buffId, gained);
            }
        }

        bool OnModifyDefPrefix(HookContext h)
        {
            BattleCharacter owner = h.Instance as BattleCharacter;
            int beforeDef = (owner != null && owner.battleTempData != null) ? owner.battleTempData.def : 0;
            if (_defBeforeDepth < _defBeforeStack.Length) _defBeforeStack[_defBeforeDepth] = beforeDef;
            _defBeforeDepth++;
            if (owner != null && owner == _suppressQiShiOverflowOwner
                && h.Args != null && h.Args.Length >= 1 && (h.Args[0] is int) && (int)h.Args[0] > 0)
            {
                _capturedQiShiOverflow += (int)h.Args[0];
                h.Skip(null);
                return false;
            }
            if (TryHandleFallbackCastSentinel(h)) return true;
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepDef, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModDef, 0);
            return true;
        }

        void OnModifyDefPostfix(HookContext h)
        {
            int beforeDef = 0;
            if (_defBeforeDepth > 0)
            {
                _defBeforeDepth--;
                if (_defBeforeDepth < _defBeforeStack.Length) beforeDef = _defBeforeStack[_defBeforeDepth];
            }
            if (!ArenaDetector.IsInArena()) return;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null || owner.battleTempData == null) return;
            int diff = owner.battleTempData.def - beforeDef;
            if (diff > 0)
            {
                AddCurTurnDefGained(owner, diff);
                return;
            }
            int lost = -diff;
            if (lost > 0 && _activeTriggers.Count > 0)
            {
                FireDefLossTriggers(owner, lost);
            }
        }

        void OnHasBuffPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            object mgr = h.Instance;
            if (mgr == null) return;
            if (_awaitingPostDefTurnStart.Count > 0
                && h.Args != null && h.Args.Length >= 1 && ReadBuffIdArg(h.Args[0]) == 209)
            {
                BattleCharacter postOwner = ResolveOwnerByBuffManager(mgr);
                if (postOwner != null && ConsumeAwaitingPostDefTurnStart(postOwner) && _activeTriggers.Count > 0)
                {
                    FireTriggers(postOwner, EffectCatalog.TrigTurnStartAfterDef, false, _playSeq, null, null, false);
                }
            }
            if (_activeStatAliases.Count == 0 || _inAliasRead) return;
            if (h.Result is bool && (bool)h.Result) return;
            BattleCharacter owner = ResolveOwnerByBuffManager(mgr);
            if (owner == null || h.Args == null || h.Args.Length < 1) return;
            int buffId = ReadBuffIdArg(h.Args[0]);
            if (buffId <= 0) return;
            if (GetStatAliasBonus(owner, buffId) > 0) h.Result = true;
        }

        void OnGetBuffValuePostfix(HookContext h)
        {
            if (_activeStatAliases.Count == 0 || _inAliasRead || !ArenaDetector.IsInArena()) return;
            BattleCharacter owner = ResolveOwnerByBuffManager(h.Instance);
            if (owner == null || h.Args == null || h.Args.Length < 1) return;
            int buffId = ReadBuffIdArg(h.Args[0]);
            if (buffId <= 0) return;
            int bonus = GetStatAliasBonus(owner, buffId);
            if (bonus <= 0) return;
            int baseVal = (h.Result is int) ? (int)h.Result : 0;
            long sum = (long)baseVal + (long)bonus;
            h.Result = sum > int.MaxValue ? int.MaxValue : (int)sum;
        }

        static int ReadBuffIdArg(object arg)
        {
            if (arg is BuffType) return (int)(BuffType)arg;
            if (arg is int) return (int)arg;
            return 0;
        }

        int GetStatAliasBonus(BattleCharacter owner, int targetBuffId)
        {
            int total = 0;
            _inAliasRead = true;
            try
            {
                for (int i = 0; i < _activeStatAliases.Count; i++)
                {
                    ActiveStatAlias a = _activeStatAliases[i];
                    if (a.Owner != owner || a.TargetBuffId != targetBuffId) continue;
                    int v = ReadAliasSourceStat(owner, a.SourceStat);
                    if (v > 0) total += v;
                }
            }
            finally
            {
                _inAliasRead = false;
            }
            return total;
        }

        static int ReadAliasSourceStat(BattleCharacter c, string sourceStat)
        {
            if (c == null || c.battleTempData == null) return 0;
            if (sourceStat == EffectCatalog.ResDef) return c.battleTempData.def;
            if (sourceStat == EffectCatalog.ResHp) return c.battleTempData.hp;
            if (sourceStat == EffectCatalog.ResTiPo) return CharGetBuffValue(c, BuffType.TiPo);
            return c.battleTempData.anima;
        }

        bool OnModifyAnimaPrefix(HookContext h)
        {
            BattleCharacter owner = h.Instance as BattleCharacter;
            int beforeAnima = (owner != null && owner.battleTempData != null) ? owner.battleTempData.anima : 0;
            if (_animaBeforeDepth < _animaBeforeStack.Length) _animaBeforeStack[_animaBeforeDepth] = beforeAnima;
            _animaBeforeDepth++;
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepAnima, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModAnima, 0);
            return true;
        }

        void OnModifyAnimaPostfix(HookContext h)
        {
            int beforeAnima = 0;
            if (_animaBeforeDepth > 0)
            {
                _animaBeforeDepth--;
                if (_animaBeforeDepth < _animaBeforeStack.Length) beforeAnima = _animaBeforeStack[_animaBeforeDepth];
            }
            if (!ArenaDetector.IsInArena()) return;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null || owner.battleTempData == null) return;
            if (beforeAnima > 0 && owner.battleTempData.anima == 0 && _cardStack.Count > 0)
            {
                ActiveCardFrame top = _cardStack[_cardStack.Count - 1];
                if (top.Src == owner) top.DepletedAnima = true;
            }
            if (_activeTriggers.Count == 0) return;
            int gained = owner.battleTempData.anima - beforeAnima;
            if (gained > 0)
            {
                FireGainTriggers(owner, true, 0, gained);
            }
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
            active.RemainingTurns = th.DurationTurns;
            active.Threshold = th.Threshold < 1 ? 1 : th.Threshold;
            active.Accum = 0;
            active.SharedKey = th.SharedKey ?? "";
            active.Steps = th.Steps;
            active.SourceCardItem = ci;
            active.RegisteredOnPlaySeq = playSeq;
            active.BaseCardId = baseId;
            _activeTriggers.Add(active);
            RefreshStatusHud(owner);
        }

        void RegisterTimedTrigger(BattleCharacter owner, CardItem ci, string timing, string filterName, int threshold, int durationTurns, int maxTriggers, int seedDelta, string sharedKey, List<EffectStep> steps, int baseId)
        {
            if (owner == null || steps == null || steps.Count == 0) return;
            var active = new ActiveTrigger();
            active.Owner = owner;
            active.Timing = EffectCatalog.NormalizeTiming(timing);
            active.FilterName = filterName ?? "";
            active.MaxTriggers = maxTriggers < 0 ? 0 : maxTriggers;
            active.TriggeredCount = 0;
            active.RemainingTurns = durationTurns < 0 ? 0 : durationTurns;
            active.Threshold = threshold < 1 ? 1 : threshold;
            active.Accum = 0;
            active.SeedDelta = seedDelta < 0 ? 0 : seedDelta;
            active.SharedKey = sharedKey ?? "";
            active.Steps = steps;
            active.SourceCardItem = ci;
            active.RegisteredOnPlaySeq = _playSeq;
            active.BaseCardId = baseId;
            _activeTriggers.Add(active);
            RefreshStatusHud(owner);
        }

        void RegisterDamageReduce(BattleCharacter owner, int charges, int reduceAmount, int durationTurns)
        {
            if (owner == null || charges <= 0 || reduceAmount <= 0) return;
            for (int i = 0; i < _activeDamageReduces.Count; i++)
            {
                ActiveDamageReduce ex = _activeDamageReduces[i];
                if (ex.Owner == owner && ex.ReduceAmount == reduceAmount && ex.RemainingTurns == durationTurns)
                {
                    ex.RemainingCharges += charges;
                    RefreshStatusHud(owner);
                    return;
                }
            }
            var dr = new ActiveDamageReduce();
            dr.Owner = owner;
            dr.RemainingCharges = charges;
            dr.ReduceAmount = reduceAmount;
            dr.RemainingTurns = durationTurns < 0 ? 0 : durationTurns;
            _activeDamageReduces.Add(dr);
            RefreshStatusHud(owner);
        }

        void RegisterStatAlias(BattleCharacter owner, string sourceStat, int targetBuffId, int durationTurns)
        {
            if (owner == null || targetBuffId <= 0) return;
            string src = EffectCatalog.NormalizeSpendResource(sourceStat);
            for (int i = 0; i < _activeStatAliases.Count; i++)
            {
                ActiveStatAlias ex = _activeStatAliases[i];
                if (ex.Owner == owner && ex.TargetBuffId == targetBuffId && ex.SourceStat == src)
                {
                    if (durationTurns <= 0) ex.RemainingTurns = 0;
                    else if (ex.RemainingTurns > 0) ex.RemainingTurns += durationTurns;
                    RefreshStatusHud(owner);
                    return;
                }
            }
            var a = new ActiveStatAlias();
            a.Owner = owner;
            a.SourceStat = src;
            a.TargetBuffId = targetBuffId;
            a.RemainingTurns = durationTurns < 0 ? 0 : durationTurns;
            _activeStatAliases.Add(a);
            RefreshStatusHud(owner);
        }

        void RegisterCostSub(BattleCharacter owner, string filterName, string resource, int buffId, int costAmount, int durationTurns)
        {
            if (owner == null || costAmount <= 0) return;
            string fl = filterName ?? "";
            string res = EffectCatalog.NormalizeSpendResource(resource);
            for (int i = 0; i < _activeCostSubs.Count; i++)
            {
                ActiveCostSub ex = _activeCostSubs[i];
                if (ex.Owner == owner && ex.FilterName == fl && ex.Resource == res && ex.BuffId == buffId && ex.CostAmount == costAmount)
                {
                    if (durationTurns <= 0) ex.RemainingTurns = 0;
                    else if (ex.RemainingTurns > 0) ex.RemainingTurns += durationTurns;
                    RefreshStatusHud(owner);
                    return;
                }
            }
            var s = new ActiveCostSub();
            s.Owner = owner;
            s.FilterName = fl;
            s.Resource = res;
            s.BuffId = buffId;
            s.CostAmount = costAmount;
            s.RemainingTurns = durationTurns < 0 ? 0 : durationTurns;
            _activeCostSubs.Add(s);
            RefreshStatusHud(owner);
        }

        void TickTimedRulesForOwner(BattleCharacter owner)
        {
            if (owner == null) return;
            bool changed = false;
            for (int i = _activeTriggers.Count - 1; i >= 0; i--)
            {
                ActiveTrigger t = _activeTriggers[i];
                if (t.Owner != owner || t.RemainingTurns <= 0) continue;
                t.RemainingTurns--;
                if (t.RemainingTurns <= 0) _activeTriggers.RemoveAt(i);
                changed = true;
            }
            for (int i = _activeStatAliases.Count - 1; i >= 0; i--)
            {
                ActiveStatAlias a = _activeStatAliases[i];
                if (a.Owner != owner || a.RemainingTurns <= 0) continue;
                a.RemainingTurns--;
                if (a.RemainingTurns <= 0) _activeStatAliases.RemoveAt(i);
                changed = true;
            }
            for (int i = _activeCostSubs.Count - 1; i >= 0; i--)
            {
                ActiveCostSub s = _activeCostSubs[i];
                if (s.Owner != owner || s.RemainingTurns <= 0) continue;
                s.RemainingTurns--;
                if (s.RemainingTurns <= 0) _activeCostSubs.RemoveAt(i);
                changed = true;
            }
            for (int i = _activeDamageReduces.Count - 1; i >= 0; i--)
            {
                ActiveDamageReduce dr = _activeDamageReduces[i];
                if (dr.Owner != owner || dr.RemainingTurns <= 0) continue;
                dr.RemainingTurns--;
                if (dr.RemainingTurns <= 0) _activeDamageReduces.RemoveAt(i);
                changed = true;
            }
            if (changed) RefreshStatusHud(owner);
        }

        void FireGainTriggers(BattleCharacter owner, bool isAnima, int buffId, int gained)
        {
            if (owner == null || gained <= 0 || _triggerDepth >= MaxTriggerRecursionDepth) return;
            if (IsCharacterDead(owner)) return;
            BattleCharacter opponent = ResolveOpponent(owner);
            if (opponent == null || IsCharacterDead(opponent)) return;

            bool hasActiveCard = _cardStack.Count > 0;
            int activeCardSeq = hasActiveCard ? _cardStack[_cardStack.Count - 1].PlaySeq : -1;
            _triggerDepth++;
            bool hudChangedSelf = false;
            bool hudChangedOpp = false;
            try
            {
                for (int i = 0; i < _activeTriggers.Count; i++)
                {
                    ActiveTrigger trig = _activeTriggers[i];
                    bool isSelfGain = trig.Owner == owner && trig.Timing == EffectCatalog.TrigOnGain;
                    bool isEnemyGain = trig.Owner == opponent && trig.Timing == EffectCatalog.TrigEnemyOnGain;
                    if (!isSelfGain && !isEnemyGain) continue;
                    if (isSelfGain && hasActiveCard && trig.RegisteredOnPlaySeq == activeCardSeq && activeCardSeq > 0) continue;
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) continue;
                    if (!MatchesGainFilter(trig.FilterName, isAnima, buffId)) continue;

                    trig.TriggeredCount++;
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers)
                    {
                        if (isSelfGain) hudChangedSelf = true; else hudChangedOpp = true;
                    }

                    BattleCharacter trigSrc = isSelfGain ? owner : opponent;
                    BattleCharacter trigDst = isSelfGain ? opponent : owner;
                    var adapter = new BattleEffectAdapter(this, trigSrc, trigDst, null, trig.SourceCardItem, null, trig.BaseCardId);
                    adapter.SeedLocalContext(gained, false);
                    var atkSink = new SecondaryAttackSink(this, trigSrc, trigDst);
                    EffectEvaluator.ExecuteAllSync(trig.Steps, adapter, adapter, atkSink.OnAttack);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("获得资源/Buff 触发器执行异常", ex);
            }
            finally
            {
                _triggerDepth--;
                if (hudChangedSelf) RefreshStatusHud(owner);
                if (hudChangedOpp) RefreshStatusHud(opponent);
            }
        }

        static bool MatchesGainFilter(string filterName, bool isAnima, int buffId)
        {
            if (string.IsNullOrEmpty(filterName)) return true;
            string[] parts = filterName.Split(new char[] { '|', ',' });
            for (int i = 0; i < parts.Length; i++)
            {
                string t = parts[i].Trim().ToLowerInvariant();
                if (t.Length == 0) continue;
                if (isAnima)
                {
                    if (t == "anima" || t == "qi" || t == "灵气") return true;
                }
                else
                {
                    if (t.StartsWith("buff:", StringComparison.Ordinal))
                    {
                        int parsed;
                        if (int.TryParse(t.Substring(5), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out parsed) && parsed == buffId)
                            return true;
                    }
                    else
                    {
                        int parsedNum;
                        if (int.TryParse(t, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out parsedNum) && parsedNum == buffId)
                            return true;
                        if (string.Equals(EffectCatalog.GetBuffDisplayName(buffId), parts[i].Trim(), StringComparison.Ordinal))
                            return true;
                    }
                }
            }
            return false;
        }

        void FireDefLossTriggers(BattleCharacter owner, int lostDef)
        {
            if (owner == null || lostDef <= 0 || _triggerDepth >= MaxTriggerRecursionDepth) return;
            if (IsCharacterDead(owner)) return;
            BattleCharacter opponent = ResolveOpponent(owner);
            if (opponent == null || IsCharacterDead(opponent)) return;

            _triggerDepth++;
            try
            {
                for (int i = 0; i < _activeTriggers.Count; i++)
                {
                    ActiveTrigger trig = _activeTriggers[i];
                    if (trig.Owner != owner || trig.Timing != EffectCatalog.TrigOnDefLoss) continue;
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) continue;

                    int thr = trig.Threshold < 1 ? 1 : trig.Threshold;
                    trig.Accum += lostDef;
                    int fires = trig.Accum / thr;
                    if (fires <= 0) continue;
                    trig.Accum -= fires * thr;

                    for (int f = 0; f < fires; f++)
                    {
                        if (IsCharacterDead(owner) || IsCharacterDead(opponent)) break;
                        if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) break;
                        trig.TriggeredCount++;
                        var adapter = new BattleEffectAdapter(this, owner, opponent, null, trig.SourceCardItem, null, trig.BaseCardId);
                        adapter.SeedLocalContext(lostDef, false);
                        var atkSink = new SecondaryAttackSink(this, owner, opponent);
                        EffectEvaluator.ExecuteAllSync(trig.Steps, adapter, adapter, atkSink.OnAttack);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("失去防御触发器执行异常", ex);
            }
            finally
            {
                _triggerDepth--;
            }
        }

        void RefreshStatusHud(BattleCharacter owner)
        {
            if (_statusHud == null || owner == null) return;
            bool isRight = owner.battleExecuter != null && owner == owner.battleExecuter.rightCharacter;
            var lines = new List<string>();
            for (int i = 0; i < _activeStatAliases.Count; i++)
            {
                ActiveStatAlias a = _activeStatAliases[i];
                if (a.Owner != owner) continue;
                string dur = a.RemainingTurns > 0 ? ("(" + N(a.RemainingTurns) + "回合)") : "(持续)";
                lines.Add(EffectCatalog.SpendResourceDisplay(a.SourceStat, 0) + "→" + EffectCatalog.GetBuffDisplayName(a.TargetBuffId) + " " + dur);
            }
            for (int i = 0; i < _activeCostSubs.Count; i++)
            {
                ActiveCostSub s = _activeCostSubs[i];
                if (s.Owner != owner) continue;
                string tag = string.IsNullOrEmpty(s.FilterName) ? "牌" : ("「" + s.FilterName + "」");
                string dur = s.RemainingTurns > 0 ? ("(" + N(s.RemainingTurns) + "回合)") : "(持续)";
                lines.Add(tag + "改耗" + N(s.CostAmount) + EffectCatalog.SpendResourceDisplay(s.Resource, s.BuffId) + " " + dur);
            }
            for (int i = 0; i < _activeTriggers.Count; i++)
            {
                ActiveTrigger t = _activeTriggers[i];
                if (t.Owner != owner) continue;
                if (t.MaxTriggers > 0 && t.TriggeredCount >= t.MaxTriggers) continue;
                string label = t.Timing == EffectCatalog.TrigOnDefLoss
                    ? ("每失" + N(t.Threshold < 1 ? 1 : t.Threshold) + "防触发")
                    : EffectCatalog.TimingDisplay(t.Timing, t.FilterName);
                string dur = t.RemainingTurns > 0 ? ("(" + N(t.RemainingTurns) + "回合)") : "(持续)";
                lines.Add(label + " " + dur);
            }
            for (int i = 0; i < _activeModifiers.Count; i++)
            {
                ActiveModifier m = _activeModifiers[i];
                if (m.Owner != owner) continue;
                lines.Add(EffectCatalog.ModifierTargetDisplay(m.TargetKind, m.BuffId) + (m.Bonus >= 0 ? "+" : "") + N(m.Bonus));
            }
            for (int i = 0; i < _activeReplaces.Count; i++)
            {
                ActiveReplace r = _activeReplaces[i];
                if (r.Owner != owner) continue;
                lines.Add(EffectCatalog.ReplaceSourceDisplay(r.SourceKind, r.SourceBuffId, r.FilterName) + "替换");
            }
            for (int i = 0; i < _activeEnchants.Count; i++)
            {
                ActiveEnchant e = _activeEnchants[i];
                if (e.Owner != owner || e.RemainingCharges <= 0) continue;
                string tag = string.IsNullOrEmpty(e.FilterName) ? "牌" : ("「" + e.FilterName + "」");
                lines.Add("下" + N(e.RemainingCharges) + "张" + tag + "附魔");
            }
            for (int i = 0; i < _activeAttackEnchants.Count; i++)
            {
                ActiveAttackEnchant ae = _activeAttackEnchants[i];
                if (ae.Owner != owner || ae.RemainingCharges <= 0) continue;
                string tag = string.IsNullOrEmpty(ae.FilterName) ? "" : ("「" + ae.FilterName + "」");
                string amt = ae.BonusExpr != null ? "动态攻" : ("+" + N(ae.BonusDamage));
                lines.Add("下" + N(ae.RemainingCharges) + "次" + tag + "攻" + amt);
            }
            for (int i = 0; i < _activeDamageReduces.Count; i++)
            {
                ActiveDamageReduce dr = _activeDamageReduces[i];
                if (dr.Owner != owner || dr.RemainingCharges <= 0) continue;
                lines.Add("下" + N(dr.RemainingCharges) + "次受伤-" + N(dr.ReduceAmount));
            }
            _statusHud.UpdateSide(isRight, lines);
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
            RefreshStatusHud(owner);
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
            RefreshStatusHud(owner);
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

        void FireTriggers(BattleCharacter owner, string timing, bool skipCurrentPlaySeq, int currentSeq, CardConfig playedCfg, CardItem playedItem, bool depletedAnima)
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
            bool hudChanged = false;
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
                        if (!string.IsNullOrEmpty(trig.FilterName) && !MatchesCardFilter(cardActor, playedCfg, playedItem, trig.FilterName, depletedAnima)) continue;
                    }
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) continue;
                    if (!string.IsNullOrEmpty(trig.SharedKey) && HasSharedFiredThisTurn(owner, trig.SharedKey)) continue;

                    trig.TriggeredCount++;
                    if (!string.IsNullOrEmpty(trig.SharedKey)) MarkSharedFiredThisTurn(owner, trig.SharedKey);
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) hudChanged = true;

                    var adapter = new BattleEffectAdapter(this, owner, opponent, null, trig.SourceCardItem, null, trig.BaseCardId);
                    if (trig.SeedDelta > 0)
                    {
                        adapter.SeedLocalContext(trig.SeedDelta, false);
                    }
                    else if (isCardTiming && playedCfg != null && playedCfg.hpCost > 0)
                    {
                        adapter.SeedLocalContext(playedCfg.hpCost, false);
                    }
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
                if (hudChanged) RefreshStatusHud(owner);
            }
        }
    }
}
#endif
