using System;
using System.Collections.Generic;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 只读战斗状态查询接口（非泛型接口，符合 YX011 / YX012）。
    /// 纯 Core 单测用内存假状态实现，实机由 BattleCharacter 状态适配器实现。
    /// </summary>
    public interface IBattleEffectState
    {
        int GetHp(bool enemy);
        int GetMaxHp(bool enemy);
        int GetDef(bool enemy);
        int GetAnima(bool enemy);
        int GetTiPo(bool enemy);
        int GetTiPoMax(bool enemy);
        int GetBuff(bool enemy, int buffId);
        int GetDebuffCount(bool enemy);
        int GetDebuffTypeCount(bool enemy);
        int GetWuXingActiveCount();
        int GetZongZiCount(bool enemy);
        bool IsLianYun();
        bool IsXianJi();
        bool IsXianShou();
        bool IsHouZhao();
        bool IsXingWei();
        int GetSlotIndex(); // 1..8（0 表示未知/非牌槽触发）
        int GetTurnNumber(); // 1 起算
        string GetNeighborCardName(bool next);
        bool MatchesNeighbor(bool next, string keyword);
        string GetLastSkippedCardName();
        bool IsWuXingActive(int buffId);
        bool HasWoundedThisCard();
        int GetLastDelta();
        int GetGrowthValue();
        int GetPlayCount();
        int GetKeywordPlayedCount(bool enemy, string filterName);
        int GetUniqueKeywordPlayedCount(bool enemy, string filterName);
        int GetDeckKeywordCount(bool enemy, string filterName);
        int GetLastPlayedCardAttacked(bool enemy);
        int GetRecentUnattackedCount(bool enemy, int lookback);
        int GetTurnAttackCount(bool enemy);
        int GetTurnPlayCount(bool enemy);
        int GetPrevTurnDefGained(bool enemy);
        int GetEnchantGap();
        int RollRandomPercent(bool useGuaXiang);
        int RollRandomRange(int minInclusive, int maxInclusive);
    }

    /// <summary>
    /// 单条已求值的具体战斗操作（供实时步进器或单测日志消费）。
    /// </summary>
    public sealed class ResolvedBattleOp
    {
        public string Kind;
        public bool TargetEnemy;
        public int Value;
        public int Count;
        public int BuffId;
        public bool IgnoreDef;
        public bool NoOverflowDef;
        public int QiShiMult = 1;
        public int JianYiMult = 1;
        public string Mode;
        public string FilterName;
        public int GridA;
        public int GridB;
    }

    /// <summary>
    /// 战斗状态写入接口（立即执行非攻击类状态变更，以便后续步骤实时读到最新属性/Buff）。
    /// </summary>
    public interface IBattleEffectSink
    {
        int ApplyDef(bool enemy, int delta);
        void ApplyAnima(bool enemy, int delta);
        void ApplyHeal(bool enemy, int amount);
        void ApplyDirectDamage(bool enemy, int amount);
        void ApplyDealDamage(bool enemy, int amount);
        int ApplyLoseHpAndMaxHp(bool enemy, int amount);
        void ApplyMaxHp(bool enemy, int delta);
        void ApplyTiPo(bool enemy, int delta);
        void ApplyMaxTiPo(bool enemy, int delta);
        void ModifyBuff(bool enemy, int buffId, int delta);
        int ModifyBuffNoOverflowDef(bool enemy, int buffId, int delta);
        void RemoveBuff(bool enemy, int buffId);
        int TransferBuff(bool toEnemy, string mode, int buffId, int amount);
        int CleanseDebuff(bool enemy, int count);
        int HalveDebuffs(bool enemy);
        int SpendResource(string resource, int buffId, int amount, bool exact);
        void SetLastDelta(int delta);
        void AddGrowth(int delta);
        void RegisterEnchantNext(string filterName, int count, bool passThroughLianBeng, bool beforeCard, List<EffectStep> steps);
        void RegisterEnchantNextAttack(int count, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, string filterName, bool passThroughLianBeng, ValueExpr bonusExpr, List<EffectStep> onHitSteps);
        void RegisterStatAlias(bool enemy, string sourceStat, int targetBuffId, int durationTurns);
        void RegisterCostSub(string filterName, string resource, int buffId, int costAmount, int durationTurns);
        void RegisterTimedTrigger(string timing, string filterName, int threshold, int durationTurns, int maxTriggers, int seedDelta, string sharedKey, List<EffectStep> steps);
        void RegisterDamageReduce(bool enemy, int charges, int reduceAmount, int durationTurns);
        void ActivateNextWuXing();
        int ActivateUnattackedWuXing();
        void GrantActionAgain();
        void ModifyActionAgainCap(bool enemy, int delta, bool turnOnly);
        void SkipTurn(bool enemy, int turns);
        int SkipNextCard(bool enemy, int count);
        void JumpToSlot(bool enemy, string mode, int slotOrCount, string filterName);
        void ReversePlayOrder(bool enemy);
        void SwapCards(bool enemy, string mode, int gridA, int gridB);
        void AddDebuffPotency(bool enemy, string debuffKind, int deltaPct);
        void AddXingWei(string mode);
        void UpgradeDeckCard(int count);
    }

    /// <summary>
    /// 帧/步骤栈游标：将嵌套的 EffectStep 树（含 If / Spend / Repeat / HalveDebuffs / EnchantNext / EnchantNextAttack）按执行顺序逐步展开，
    /// 每次调用 NextOp 在执行前实时求值条件与动态倍率；遇到 Attack 时返回攻击操作，
    /// 供游戏侧等待原版攻击结算后再继续推进后续步骤（可实时检测击伤状态，且无需 async/await 或 yield）。
    /// </summary>
    public sealed class EffectStepCursor
    {
        sealed class Frame
        {
            public List<EffectStep> Steps;
            public int Index;
            public int RemainingRepeats;
        }

        const int MaxTotalOps = 160;
        const int MaxRepeatIterations = 20;

        readonly List<Frame> _stack = new List<Frame>();
        int _emittedOps;
        int _cardAtkBonus;
        int _convHpMaxNum;
        int _convHpMaxDen;

        public EffectStepCursor(List<EffectStep> rootSteps)
        {
            PushSteps(rootSteps, 1);
        }

        public bool IsFinished
        {
            get { return _stack.Count == 0 || _emittedOps >= MaxTotalOps; }
        }

        void PushSteps(List<EffectStep> steps, int repeats)
        {
            if (steps == null || steps.Count == 0 || repeats <= 0) return;
            var f = new Frame();
            f.Steps = steps;
            f.Index = 0;
            f.RemainingRepeats = repeats;
            _stack.Add(f);
        }

        public ResolvedBattleOp NextOp(IBattleEffectState state, IBattleEffectSink sink)
        {
            while (_stack.Count > 0 && _emittedOps < MaxTotalOps)
            {
                Frame top = _stack[_stack.Count - 1];
                if (top.Steps == null || top.Index >= top.Steps.Count)
                {
                    if (top.RemainingRepeats > 1)
                    {
                        top.RemainingRepeats--;
                        top.Index = 0;
                        continue;
                    }
                    _stack.RemoveAt(_stack.Count - 1);
                    continue;
                }

                EffectStep step = top.Steps[top.Index];
                top.Index++;
                if (step == null) continue;

                // 1. 条件分支
                if (step.Kind == EffectCatalog.ActIf)
                {
                    bool matched = EffectEvaluator.EvaluateCondition(step.Condition, state);
                    List<EffectStep> branch = matched ? step.ThenSteps : step.ElseSteps;
                    PushSteps(branch, 1);
                    continue;
                }

                // 2. 重复 N 次块
                if (step.Kind == EffectCatalog.ActRepeat)
                {
                    int times = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    if (times > MaxRepeatIterations) times = MaxRepeatIterations;
                    if (times > 0 && step.ThenSteps.Count > 0)
                    {
                        PushSteps(step.ThenSteps, times);
                    }
                    continue;
                }

                // 3. 消耗资源/Buff 条件块（支持可选免耗条件：满足条件时不扣除资源但仍视作消耗成功）
                if (step.Kind == EffectCatalog.ActSpend)
                {
                    int want = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    bool exact = step.SpendMode != EffectCatalog.SpendUpTo;
                    bool waived = step.UseWaiveCondition
                        && step.Condition != null
                        && EffectEvaluator.EvaluateCondition(step.Condition, state);
                    int spent;
                    bool ok;
                    if (waived)
                    {
                        spent = want > 0 ? want : 1;
                        ok = true;
                    }
                    else
                    {
                        spent = sink != null
                            ? sink.SpendResource(step.SpendResource, step.BuffId, want, exact)
                            : -1;
                        ok = exact ? (spent >= 0) : (spent > 0);
                    }
                    if (sink != null) sink.SetLastDelta(spent > 0 ? spent : 0);
                    PushSteps(ok ? step.ThenSteps : step.ElseSteps, 1);
                    continue;
                }

                // 4. 所有负面状态减半（把实际减少的总层数记入 LastDelta，并可执行嵌套 ThenSteps）
                if (step.Kind == EffectCatalog.ActHalveDebuffs)
                {
                    bool enemy = step.Target == EffectCatalog.TargetEnemy;
                    int removed = sink != null ? sink.HalveDebuffs(enemy) : 0;
                    if (sink != null) sink.SetLastDelta(removed > 0 ? removed : 0);
                    if (step.ThenSteps.Count > 0) PushSteps(step.ThenSteps, 1);
                    var halveOp = new ResolvedBattleOp();
                    halveOp.Kind = EffectCatalog.ActHalveDebuffs;
                    halveOp.TargetEnemy = enemy;
                    halveOp.Value = removed;
                    halveOp.Count = 1;
                    _emittedOps++;
                    return halveOp;
                }

                // 5. 成长（本牌成长计数 +Amount）
                if (step.Kind == EffectCatalog.ActGrowth)
                {
                    int delta = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    if (delta != 0 && sink != null) sink.AddGrowth(delta);
                    var growthOp = new ResolvedBattleOp();
                    growthOp.Kind = EffectCatalog.ActGrowth;
                    growthOp.TargetEnemy = false;
                    growthOp.Value = delta;
                    growthOp.Count = 1;
                    _emittedOps++;
                    return growthOp;
                }

                // 6. 下张牌 / 下张含关键词牌附魔效果（支持崩拳·连顺延传导与出牌前/后时机）
                if (step.Kind == EffectCatalog.ActEnchantNext)
                {
                    int charges = step.Count < 1 ? 1 : step.Count;
                    if (sink != null && step.ThenSteps.Count > 0)
                    {
                        sink.RegisterEnchantNext(step.FilterName ?? "", charges, step.PassThroughLianBeng, step.BeforeCard, step.ThenSteps);
                    }
                    var encOp = new ResolvedBattleOp();
                    encOp.Kind = EffectCatalog.ActEnchantNext;
                    encOp.TargetEnemy = false;
                    encOp.Value = charges;
                    encOp.Count = charges;
                    _emittedOps++;
                    return encOp;
                }

                // 7. 下一次攻击附带效果（额外伤害 / 无视防御 / 多倍气势剑意 / 关键词动态攻 / 攻击结算后追加积木）
                if (step.Kind == EffectCatalog.ActEnchantNextAttack)
                {
                    int charges = step.Count < 1 ? 1 : step.Count;
                    int bonusDmg = (step.Amount != null && step.Amount.HasScaling && !string.IsNullOrEmpty(step.FilterName))
                        ? 0
                        : EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    ValueExpr dynExpr = (step.Amount != null && step.Amount.HasScaling && !string.IsNullOrEmpty(step.FilterName))
                        ? step.Amount.Clone()
                        : null;
                    if (sink != null)
                    {
                        sink.RegisterEnchantNextAttack(
                            charges,
                            bonusDmg,
                            step.IgnoreDef,
                            step.QiShiMult < 1 ? 1 : step.QiShiMult,
                            step.JianYiMult < 1 ? 1 : step.JianYiMult,
                            step.FilterName ?? "",
                            step.PassThroughLianBeng,
                            dynExpr,
                            step.ThenSteps);
                    }
                    var encAtkOp = new ResolvedBattleOp();
                    encAtkOp.Kind = EffectCatalog.ActEnchantNextAttack;
                    encAtkOp.TargetEnemy = false;
                    encAtkOp.Value = bonusDmg;
                    encAtkOp.Count = charges;
                    encAtkOp.IgnoreDef = step.IgnoreDef;
                    encAtkOp.QiShiMult = step.QiShiMult;
                    encAtkOp.JianYiMult = step.JianYiMult;
                    encAtkOp.FilterName = step.FilterName ?? "";
                    _emittedOps++;
                    return encAtkOp;
                }

                // 8. 本牌攻击修正 / 转化为减生命及上限（作用于本牌后续 ActAttack）
                if (step.Kind == EffectCatalog.ActCardAtkMod)
                {
                    int val = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    if (step.Scope == EffectCatalog.AtkModConvertHpMax)
                    {
                        if (val > 0)
                        {
                            _convHpMaxNum = val;
                            _convHpMaxDen = step.Count < 1 ? 1 : step.Count;
                        }
                    }
                    else
                    {
                        _cardAtkBonus += val;
                    }
                    continue;
                }

                // 9. 属性视为 Buff（如「灵气视为水势，持续3回合」）
                if (step.Kind == EffectCatalog.ActStatAlias)
                {
                    bool enemy = step.Target == EffectCatalog.TargetEnemy;
                    if (sink != null && step.BuffId > 0)
                    {
                        sink.RegisterStatAlias(enemy, step.SpendResource ?? EffectCatalog.ResAnima, step.BuffId, step.DurationTurns);
                    }
                    var aliasOp = new ResolvedBattleOp();
                    aliasOp.Kind = EffectCatalog.ActStatAlias;
                    aliasOp.TargetEnemy = enemy;
                    aliasOp.BuffId = step.BuffId;
                    aliasOp.Value = step.DurationTurns;
                    aliasOp.Mode = step.SpendResource ?? EffectCatalog.ResAnima;
                    aliasOp.Count = 1;
                    _emittedOps++;
                    return aliasOp;
                }

                // 10. 耗灵改耗其他资源/Buff（如「“木灵”牌耗灵气时改为消耗1层加攻，持续3回合」）
                if (step.Kind == EffectCatalog.ActCostSub)
                {
                    int costAmt = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    if (costAmt < 1) costAmt = 1;
                    if (sink != null)
                    {
                        sink.RegisterCostSub(step.FilterName ?? "", step.SpendResource ?? EffectCatalog.ResBuff, step.BuffId, costAmt, step.DurationTurns);
                    }
                    var subOp = new ResolvedBattleOp();
                    subOp.Kind = EffectCatalog.ActCostSub;
                    subOp.TargetEnemy = false;
                    subOp.BuffId = step.BuffId;
                    subOp.Value = costAmt;
                    subOp.Count = step.DurationTurns;
                    subOp.Mode = step.SpendResource ?? EffectCatalog.ResBuff;
                    subOp.FilterName = step.FilterName ?? "";
                    _emittedOps++;
                    return subOp;
                }

                // 11. 条件/限时/限次挂起触发器（如「每失去3防造成1伤害」「对方下张牌后失去X生命」「下次加灵气或星力后再动」）
                if (step.Kind == EffectCatalog.ActAddTrigger)
                {
                    int rawVal = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    bool isDefLoss = step.Timing == EffectCatalog.TrigOnDefLoss;
                    int thr = isDefLoss ? (rawVal < 1 ? 1 : rawVal) : 1;
                    int seedDelta = isDefLoss ? 0 : (rawVal < 0 ? 0 : rawVal);
                    if (sink != null && step.ThenSteps.Count > 0)
                    {
                        sink.RegisterTimedTrigger(step.Timing, step.FilterName ?? "", thr, step.DurationTurns, step.MaxTriggers, seedDelta, step.SharedKey ?? "", step.ThenSteps);
                    }
                    var trigOp = new ResolvedBattleOp();
                    trigOp.Kind = EffectCatalog.ActAddTrigger;
                    trigOp.TargetEnemy = false;
                    trigOp.Value = isDefLoss ? thr : seedDelta;
                    trigOp.Count = step.DurationTurns;
                    trigOp.Mode = step.Timing;
                    trigOp.FilterName = step.FilterName ?? "";
                    _emittedOps++;
                    return trigOp;
                }

                // 12. 减伤次数盾（下 N 次受到的攻击或伤害减少 X，最低为 1）
                if (step.Kind == EffectCatalog.ActDamageReduce)
                {
                    bool enemy = step.Target == EffectCatalog.TargetEnemy;
                    int charges = step.Count < 1 ? 1 : step.Count;
                    int reduceAmt = EffectEvaluator.EvaluateValue(step.Amount, state, sink);
                    if (reduceAmt > 0 && sink != null)
                    {
                        sink.RegisterDamageReduce(enemy, charges, reduceAmt, step.DurationTurns);
                    }
                    var drOp = new ResolvedBattleOp();
                    drOp.Kind = EffectCatalog.ActDamageReduce;
                    drOp.TargetEnemy = enemy;
                    drOp.Value = reduceAmt;
                    drOp.Count = charges;
                    _emittedOps++;
                    return drOp;
                }

                // 13. 激活后 1 格牌的五行
                if (step.Kind == EffectCatalog.ActActivateNextWuXing)
                {
                    if (sink != null) sink.ActivateNextWuXing();
                    var nwOp = new ResolvedBattleOp();
                    nwOp.Kind = EffectCatalog.ActActivateNextWuXing;
                    nwOp.TargetEnemy = false;
                    nwOp.Value = 1;
                    nwOp.Count = 1;
                    _emittedOps++;
                    return nwOp;
                }

                // 14. 激活本场自身用过且未攻击牌所属五行（每种限 1 次），并将本次激活种数写入 LastDelta
                if (step.Kind == EffectCatalog.ActActivateUnattackedWuXing)
                {
                    int activated = sink != null ? sink.ActivateUnattackedWuXing() : 0;
                    if (sink != null) sink.SetLastDelta(activated > 0 ? activated : 0);
                    var uwOp = new ResolvedBattleOp();
                    uwOp.Kind = EffectCatalog.ActActivateUnattackedWuXing;
                    uwOp.TargetEnemy = false;
                    uwOp.Value = activated;
                    uwOp.Count = 1;
                    _emittedOps++;
                    return uwOp;
                }

                ResolvedBattleOp op = EffectEvaluator.ResolveLeafStep(step, state, sink);
                if (op != null)
                {
                    if (op.Kind == EffectCatalog.ActAttack)
                    {
                        if (_cardAtkBonus != 0)
                        {
                            long boosted = (long)op.Value + (long)_cardAtkBonus;
                            op.Value = boosted < 0 ? 0 : (boosted > int.MaxValue ? int.MaxValue : (int)boosted);
                        }
                        if (_convHpMaxNum > 0 && _convHpMaxDen > 0 && op.Value > 0)
                        {
                            long totalAtk = (long)op.Value * (long)(op.Count < 1 ? 1 : op.Count);
                            long loss = (totalAtk * (long)_convHpMaxNum) / _convHpMaxDen;
                            op.Kind = EffectCatalog.ActLoseHpMaxHp;
                            op.Value = loss < 0 ? 0 : (loss > int.MaxValue ? int.MaxValue : (int)loss);
                            op.Count = 1;
                        }
                    }
                    _emittedOps++;
                    return op;
                }
            }
            return null;
        }
    }

    /// <summary>
    /// 纯 Core 效果求值引擎（v3）：动态四则缩放、双源算术、自定义公式解析、来源消耗、条件判定与同步执行。
    /// </summary>
    public static class EffectEvaluator
    {
        public static int EvaluateValue(ValueExpr expr, IBattleEffectState state, IBattleEffectSink consumeSink)
        {
            if (expr == null) return 0;

            // 高级四则公式优先
            if (expr.HasFormula)
            {
                int formulaVal;
                if (FormulaEvaluator.TryEvaluate(expr.Formula, state, out formulaVal))
                {
                    if (expr.ScaleCap > 0)
                    {
                        if (formulaVal > expr.ScaleCap) formulaVal = expr.ScaleCap;
                        if (formulaVal < -expr.ScaleCap) formulaVal = -expr.ScaleCap;
                    }
                    return formulaVal;
                }
            }

            long total = expr.Base;
            if (state == null) return ClampInt(total);

            if (expr.HasTerm1)
            {
                int srcVal = ReadScaleSource(expr.ScaleSource, expr.ScaleBuffId, expr.ScaleFilter, state);
                if (srcVal < 0) srcVal = 0;

                int den = expr.ScaleDenominator < 1 ? 1 : expr.ScaleDenominator;
                long scaledLong = ((long)srcVal * (long)expr.ScaleNumerator) / den;
                int scaled = ClampInt(scaledLong);

                if (expr.ScaleCap > 0)
                {
                    if (scaled > expr.ScaleCap) scaled = expr.ScaleCap;
                    if (scaled < -expr.ScaleCap) scaled = -expr.ScaleCap;
                }

                if (expr.ConsumeSource && srcVal > 0 && consumeSink != null)
                {
                    ConsumeScaleSource(expr.ScaleSource, expr.ScaleBuffId, srcVal, consumeSink);
                    consumeSink.SetLastDelta(srcVal);
                }

                total = ApplyArith(total, expr.ScaleOp, scaled);
            }

            if (expr.HasTerm2)
            {
                int srcVal2 = ReadScaleSource(expr.ScaleSource2, expr.ScaleBuffId2, expr.ScaleFilter2, state);
                if (srcVal2 < 0) srcVal2 = 0;
                int den2 = expr.ScaleDenominator2 < 1 ? 1 : expr.ScaleDenominator2;
                long scaled2 = ((long)srcVal2 * (long)expr.ScaleNumerator2) / den2;
                total = ApplyArith(total, expr.ScaleOp2, ClampInt(scaled2));
            }

            return ClampInt(total);
        }

        static long ApplyArith(long lhs, string op, long rhs)
        {
            if (op == EffectCatalog.ArithSub) return lhs - rhs;
            if (op == EffectCatalog.ArithMul) return lhs * rhs;
            if (op == EffectCatalog.ArithDiv) return rhs == 0 ? 0 : (lhs / rhs);
            return lhs + rhs;
        }

        public static bool EvaluateCondition(ConditionSpec cond, IBattleEffectState state)
        {
            if (cond == null || state == null) return true;
            bool raw = EvaluateConditionRaw(cond, state);
            return cond.Negate ? !raw : raw;
        }

        static bool EvaluateConditionRaw(ConditionSpec cond, IBattleEffectState state)
        {
            string k = cond.Kind;
            if (k == EffectCatalog.CondAlways) return true;
            if (k == EffectCatalog.CondLianYun) return state.IsLianYun();
            if (k == EffectCatalog.CondXianJi) return state.IsXianJi();
            if (k == EffectCatalog.CondXianShou) return state.IsXianShou();
            if (k == EffectCatalog.CondHouZhao) return state.IsHouZhao();
            if (k == EffectCatalog.CondXingWei) return state.IsXingWei();
            if (k == EffectCatalog.CondSlotOdd)
            {
                int slot = state.GetSlotIndex();
                return slot > 0 && (slot % 2 == 1);
            }
            if (k == EffectCatalog.CondSlotEven)
            {
                int slot = state.GetSlotIndex();
                return slot > 0 && (slot % 2 == 0);
            }
            if (k == EffectCatalog.CondSlotIndexCmp)
            {
                return Compare(state.GetSlotIndex(), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondTurnCmp)
            {
                return Compare(state.GetTurnNumber(), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondNeighborName)
            {
                string kw = cond.TextArg ?? "";
                if (string.IsNullOrEmpty(kw)) return false;
                if (cond.Stat == "skipped")
                {
                    string sn = state.GetLastSkippedCardName() ?? "";
                    return sn.IndexOf(kw, StringComparison.Ordinal) >= 0;
                }
                if (cond.Stat == "next")
                {
                    return state.MatchesNeighbor(true, kw);
                }
                if (cond.Stat == "either")
                {
                    return state.MatchesNeighbor(false, kw) || state.MatchesNeighbor(true, kw);
                }
                return state.MatchesNeighbor(false, kw);
            }
            if (k == EffectCatalog.CondWounded) return state.HasWoundedThisCard();
            if (k == EffectCatalog.CondLastDeltaCmp)
            {
                return Compare(state.GetLastDelta(), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondWuXingActive)
            {
                if (!string.IsNullOrEmpty(cond.TextArg))
                {
                    if (cond.BuffId > 0 && state.IsWuXingActive(cond.BuffId)) return true;
                    string[] parts = cond.TextArg.Split(new char[] { '|', ',' });
                    for (int i = 0; i < parts.Length; i++)
                    {
                        int id = ParseWuXingToken(parts[i]);
                        if (id > 0 && state.IsWuXingActive(id)) return true;
                    }
                    return false;
                }
                if (cond.BuffId <= 0) return state.GetWuXingActiveCount() > 0;
                return state.IsWuXingActive(cond.BuffId);
            }
            if (k == EffectCatalog.CondFormulaCmp)
            {
                int fv;
                if (!FormulaEvaluator.TryEvaluate(cond.TextArg, state, out fv)) return false;
                return Compare(fv, cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondSelfBuffCmp)
            {
                return Compare(state.GetBuff(false, cond.BuffId), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondEnemyBuffCmp)
            {
                return Compare(state.GetBuff(true, cond.BuffId), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondSelfStatCmp)
            {
                return Compare(ReadStat(false, cond.Stat, state), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondEnemyStatCmp)
            {
                return Compare(ReadStat(true, cond.Stat, state), cond.Op, cond.Threshold);
            }
            if (k == EffectCatalog.CondGuaChance)
            {
                int roll = state.RollRandomPercent(true);
                return roll < cond.Threshold;
            }
            return true;
        }

        public static ResolvedBattleOp ResolveLeafStep(EffectStep step, IBattleEffectState state, IBattleEffectSink consumeSink)
        {
            if (step == null) return null;
            string k = step.Kind;
            bool enemy = step.Target == EffectCatalog.TargetEnemy;
            int val = EvaluateValue(step.Amount, state, consumeSink);

            if ((k == EffectCatalog.ActAttack || k == EffectCatalog.ActDef || k == EffectCatalog.ActBuff)
                && (step.Amount == null || !step.Amount.HasScaling)
                && state != null)
            {
                int rMax = (step.RandomMaxExpr != null && (step.RandomMaxExpr.HasScaling || step.RandomMaxExpr.Base > 0))
                    ? EvaluateValue(step.RandomMaxExpr, state, null)
                    : step.RandomMax;
                if (rMax > val)
                {
                    val = state.RollRandomRange(val, rMax);
                    if (consumeSink != null) consumeSink.SetLastDelta(val);
                }
            }

            if (k == EffectCatalog.ActBuff && step.RaiseTo)
            {
                int cur = state != null ? state.GetBuff(enemy, step.BuffId) : 0;
                val = val > cur ? (val - cur) : 0;
            }

            int count = step.Count < 1 ? 1 : step.Count;
            if (k == EffectCatalog.ActAttack && step.CountExpr != null && step.CountExpr.HasScaling)
            {
                count = EvaluateValue(step.CountExpr, state, consumeSink);
                if (count < 1) count = 1;
                if (count > 20) count = 20;
            }

            var op = new ResolvedBattleOp();
            op.Kind = k;
            op.TargetEnemy = enemy;
            op.Value = val;
            op.Count = count;
            op.BuffId = step.BuffId;
            op.IgnoreDef = step.IgnoreDef;
            op.NoOverflowDef = step.NoOverflowDef;
            op.QiShiMult = step.QiShiMult < 1 ? 1 : step.QiShiMult;
            op.JianYiMult = step.JianYiMult < 1 ? 1 : step.JianYiMult;
            if (k == EffectCatalog.ActTransferBuff) op.Mode = step.TransferMode;
            else if (k == EffectCatalog.ActDebuffPotency) op.Mode = step.PotencyTarget;
            else if (k == EffectCatalog.ActActionAgainCap || k == EffectCatalog.ActDirectDamage || k == EffectCatalog.ActAddXingWei) op.Mode = step.Scope;
            else if (k == EffectCatalog.ActSwapCards)
            {
                op.Mode = step.SwapMode;
                op.GridA = step.GridA;
                op.GridB = step.GridB;
            }
            else if (k == EffectCatalog.ActJumpSlot)
            {
                op.Mode = step.JumpMode;
                op.FilterName = step.FilterName ?? "";
            }
            return op;
        }

        /// <summary>
        /// 应用单条非攻击型操作到 IBattleEffectSink；返回 true 表示需要给攻击执行器处理。
        /// </summary>
        public static bool ApplyNonAttackOp(ResolvedBattleOp op, IBattleEffectSink sink)
        {
            if (op == null || sink == null) return false;
            string k = op.Kind;
            if (k == EffectCatalog.ActAttack) return true;

            if (k == EffectCatalog.ActDef)
            {
                if (op.Value != 0)
                {
                    int actual = sink.ApplyDef(op.TargetEnemy, op.Value);
                    if (op.Value > 0) sink.SetLastDelta(actual > 0 ? actual : 0);
                }
            }
            else if (k == EffectCatalog.ActAnima)
            {
                if (op.Value != 0) sink.ApplyAnima(op.TargetEnemy, op.Value);
            }
            else if (k == EffectCatalog.ActHeal)
            {
                if (op.Value > 0) sink.ApplyHeal(op.TargetEnemy, op.Value);
            }
            else if (k == EffectCatalog.ActDirectDamage)
            {
                if (op.Value > 0)
                {
                    if (op.Mode == EffectCatalog.DmgModeHitDef) sink.ApplyDealDamage(op.TargetEnemy, op.Value);
                    else sink.ApplyDirectDamage(op.TargetEnemy, op.Value);
                }
            }
            else if (k == EffectCatalog.ActLoseHpMaxHp)
            {
                if (op.Value > 0)
                {
                    int lost = sink.ApplyLoseHpAndMaxHp(op.TargetEnemy, op.Value);
                    sink.SetLastDelta(lost > 0 ? lost : 0);
                }
                else
                {
                    sink.SetLastDelta(0);
                }
            }
            else if (k == EffectCatalog.ActMaxHp)
            {
                if (op.Value != 0) sink.ApplyMaxHp(op.TargetEnemy, op.Value);
            }
            else if (k == EffectCatalog.ActTiPo)
            {
                if (op.Value != 0) sink.ApplyTiPo(op.TargetEnemy, op.Value);
            }
            else if (k == EffectCatalog.ActMaxTiPo)
            {
                if (op.Value != 0) sink.ApplyMaxTiPo(op.TargetEnemy, op.Value);
            }
            else if (k == EffectCatalog.ActBuff)
            {
                if (op.NoOverflowDef)
                {
                    int over = (op.Value > 0 && op.BuffId > 0)
                        ? sink.ModifyBuffNoOverflowDef(op.TargetEnemy, op.BuffId, op.Value)
                        : 0;
                    sink.SetLastDelta(over > 0 ? over : 0);
                }
                else if (op.Value != 0 && op.BuffId > 0)
                {
                    sink.ModifyBuff(op.TargetEnemy, op.BuffId, op.Value);
                }
            }
            else if (k == EffectCatalog.ActRemoveBuff)
            {
                if (op.BuffId > 0) sink.RemoveBuff(op.TargetEnemy, op.BuffId);
            }
            else if (k == EffectCatalog.ActTransferBuff)
            {
                int moved = sink.TransferBuff(op.TargetEnemy, op.Mode ?? EffectCatalog.TransferSpecific, op.BuffId, op.Value);
                if (moved >= 0) sink.SetLastDelta(moved);
            }
            else if (k == EffectCatalog.ActCleanseDebuff)
            {
                int cleansed = sink.CleanseDebuff(op.TargetEnemy, op.Value <= 0 ? -1 : op.Value);
                if (cleansed >= 0) sink.SetLastDelta(cleansed);
            }
            else if (k == EffectCatalog.ActActionAgain)
            {
                sink.GrantActionAgain();
            }
            else if (k == EffectCatalog.ActActionAgainCap)
            {
                if (op.Value != 0) sink.ModifyActionAgainCap(op.TargetEnemy, op.Value, op.Mode == EffectCatalog.ScopeTurn);
            }
            else if (k == EffectCatalog.ActSkipTurn)
            {
                int turns = op.Value <= 0 ? 1 : op.Value;
                sink.SkipTurn(op.TargetEnemy, turns);
            }
            else if (k == EffectCatalog.ActSkipNextCard)
            {
                int skipCnt = op.Value <= 0 ? 1 : op.Value;
                int skippedStar = sink.SkipNextCard(op.TargetEnemy, skipCnt);
                if (skippedStar > 0) sink.SetLastDelta(skippedStar);
            }
            else if (k == EffectCatalog.ActJumpSlot)
            {
                sink.JumpToSlot(op.TargetEnemy, op.Mode ?? EffectCatalog.JumpToSlot, op.Value, op.FilterName ?? "");
            }
            else if (k == EffectCatalog.ActReverseOrder)
            {
                sink.ReversePlayOrder(op.TargetEnemy);
            }
            else if (k == EffectCatalog.ActSwapCards)
            {
                sink.SwapCards(op.TargetEnemy, op.Mode ?? EffectCatalog.SwapNext, op.GridA, op.GridB);
            }
            else if (k == EffectCatalog.ActDebuffPotency)
            {
                if (op.Value != 0) sink.AddDebuffPotency(op.TargetEnemy, op.Mode ?? EffectCatalog.PotencyXuRuo, op.Value);
            }
            else if (k == EffectCatalog.ActAddXingWei)
            {
                sink.AddXingWei(op.Mode ?? "self");
            }
            else if (k == EffectCatalog.ActUpgradeDeckCard)
            {
                if (op.Value > 0) sink.UpgradeDeckCard(op.Value);
            }
            return false;
        }

        /// <summary>
        /// 静态检测指定星级效果方案的出牌积木中是否包含任何「对敌方发起的攻击」步骤。
        /// </summary>
        public static bool PlanContainsEnemyAttack(StarEffectPlan plan)
        {
            if (plan == null || plan.OnPlay == null || plan.OnPlay.Count == 0) return false;
            return StepsContainEnemyAttack(plan.OnPlay, 0);
        }

        public static bool StepsContainEnemyAttack(List<EffectStep> steps, int depth)
        {
            if (steps == null || depth > EffectStep.MaxNestingDepth + 1) return false;
            for (int i = 0; i < steps.Count; i++)
            {
                EffectStep s = steps[i];
                if (s == null) continue;
                if (s.Kind == EffectCatalog.ActAttack)
                {
                    if (string.IsNullOrEmpty(s.Target) || s.Target == EffectCatalog.TargetEnemy)
                    {
                        return true;
                    }
                    continue;
                }
                if (s.Kind == EffectCatalog.ActEnchantNext || s.Kind == EffectCatalog.ActEnchantNextAttack
                    || s.Kind == EffectCatalog.ActAddTrigger)
                {
                    continue;
                }
                if (s.ThenSteps != null && s.ThenSteps.Count > 0
                    && StepsContainEnemyAttack(s.ThenSteps, depth + 1))
                {
                    return true;
                }
                if (s.ElseSteps != null && s.ElseSteps.Count > 0
                    && StepsContainEnemyAttack(s.ElseSteps, depth + 1))
                {
                    return true;
                }
            }
            return false;
        }

        public static List<ResolvedBattleOp> ExecuteAllSync(
            List<EffectStep> steps,
            IBattleEffectState state,
            IBattleEffectSink sink,
            Action<ResolvedBattleOp> attackHandler)
        {
            var executed = new List<ResolvedBattleOp>();
            var cursor = new EffectStepCursor(steps);
            while (!cursor.IsFinished)
            {
                ResolvedBattleOp op = cursor.NextOp(state, sink);
                if (op == null) break;
                executed.Add(op);
                if (ApplyNonAttackOp(op, sink))
                {
                    if (attackHandler != null) attackHandler(op);
                }
            }
            return executed;
        }

        static int ReadScaleSource(string source, int buffId, string filter, IBattleEffectState state)
        {
            if (source == EffectCatalog.ScaleSelfBuff) return state.GetBuff(false, buffId);
            if (source == EffectCatalog.ScaleEnemyBuff) return state.GetBuff(true, buffId);
            if (source == EffectCatalog.ScaleSelfAnima) return state.GetAnima(false);
            if (source == EffectCatalog.ScaleEnemyAnima) return state.GetAnima(true);
            if (source == EffectCatalog.ScaleSelfDef) return state.GetDef(false);
            if (source == EffectCatalog.ScaleEnemyDef) return state.GetDef(true);
            if (source == EffectCatalog.ScaleSelfHp) return state.GetHp(false);
            if (source == EffectCatalog.ScaleEnemyHp) return state.GetHp(true);
            if (source == EffectCatalog.ScaleSelfMaxHp) return state.GetMaxHp(false);
            if (source == EffectCatalog.ScaleEnemyMaxHp) return state.GetMaxHp(true);
            if (source == EffectCatalog.ScaleSelfLostHp)
            {
                int lost = state.GetMaxHp(false) - state.GetHp(false);
                return lost > 0 ? lost : 0;
            }
            if (source == EffectCatalog.ScaleEnemyLostHp)
            {
                int lost = state.GetMaxHp(true) - state.GetHp(true);
                return lost > 0 ? lost : 0;
            }
            if (source == EffectCatalog.ScaleSelfTiPo) return state.GetTiPo(false);
            if (source == EffectCatalog.ScaleSelfTiPoMax) return state.GetTiPoMax(false);
            if (source == EffectCatalog.ScaleEnemyTiPo) return state.GetTiPo(true);
            if (source == EffectCatalog.ScaleMaxHpDiff) return AbsDiff(state.GetMaxHp(false), state.GetMaxHp(true));
            if (source == EffectCatalog.ScaleHpDiff) return AbsDiff(state.GetHp(false), state.GetHp(true));
            if (source == EffectCatalog.ScaleTiPoDiff) return AbsDiff(state.GetTiPo(false), state.GetTiPo(true));
            if (source == EffectCatalog.ScaleSelfDebuffCount) return state.GetDebuffCount(false);
            if (source == EffectCatalog.ScaleEnemyDebuffCount) return state.GetDebuffCount(true);
            if (source == EffectCatalog.ScaleSelfDebuffTypes) return state.GetDebuffTypeCount(false);
            if (source == EffectCatalog.ScaleEnemyDebuffTypes) return state.GetDebuffTypeCount(true);
            if (source == EffectCatalog.ScaleBothDebuffCount) return state.GetDebuffCount(false) + state.GetDebuffCount(true);
            if (source == EffectCatalog.ScaleWuXingActiveCount) return state.GetWuXingActiveCount();
            if (source == EffectCatalog.ScaleSelfZongZiCount) return state.GetZongZiCount(false);
            if (source == EffectCatalog.ScaleEnemyZongZiCount) return state.GetZongZiCount(true);
            if (source == EffectCatalog.ScaleSlotIndex) return state.GetSlotIndex();
            if (source == EffectCatalog.ScaleTurnNumber) return state.GetTurnNumber();
            if (source == EffectCatalog.ScaleLastDelta) return state.GetLastDelta();
            if (source == EffectCatalog.ScaleGrowth) return state.GetGrowthValue();
            if (source == EffectCatalog.ScalePlayCount) return state.GetPlayCount();
            if (source == EffectCatalog.ScaleKeywordPlayed) return state.GetKeywordPlayedCount(false, filter ?? "");
            if (source == EffectCatalog.ScaleUniqueKeywordPlayed) return state.GetUniqueKeywordPlayedCount(false, filter ?? "");
            if (source == EffectCatalog.ScaleDeckKeyword) return state.GetDeckKeywordCount(false, filter ?? "");
            return 0;
        }

        static void ConsumeScaleSource(string source, int buffId, int amount, IBattleEffectSink sink)
        {
            if (source == EffectCatalog.ScaleSelfBuff)
            {
                if (buffId == EffectCatalog.BuffGuaXiang)
                {
                    sink.SpendResource(EffectCatalog.ResBuff, EffectCatalog.BuffGuaXiang, 0, false);
                }
                else
                {
                    sink.RemoveBuff(false, buffId);
                }
            }
            else if (source == EffectCatalog.ScaleEnemyBuff) sink.RemoveBuff(true, buffId);
            else if (source == EffectCatalog.ScaleSelfAnima) sink.ApplyAnima(false, -amount);
            else if (source == EffectCatalog.ScaleEnemyAnima) sink.ApplyAnima(true, -amount);
            else if (source == EffectCatalog.ScaleSelfDef) sink.ApplyDef(false, -amount);
            else if (source == EffectCatalog.ScaleEnemyDef) sink.ApplyDef(true, -amount);
            else if (source == EffectCatalog.ScaleSelfTiPo) sink.ApplyTiPo(false, -amount);
        }

        static int ReadStat(bool enemy, string stat, IBattleEffectState state)
        {
            if (stat == EffectCatalog.StatHp) return state.GetHp(enemy);
            if (stat == EffectCatalog.StatMaxHp) return state.GetMaxHp(enemy);
            if (stat == EffectCatalog.StatHpPct)
            {
                int maxHp = state.GetMaxHp(enemy);
                if (maxHp <= 0) return 0;
                return (int)((long)state.GetHp(enemy) * 100L / maxHp);
            }
            if (stat == EffectCatalog.StatDef) return state.GetDef(enemy);
            if (stat == EffectCatalog.StatAnima) return state.GetAnima(enemy);
            if (stat == EffectCatalog.StatTiPo) return state.GetTiPo(enemy);
            if (stat == EffectCatalog.StatTiPoMax) return state.GetTiPoMax(enemy);
            if (stat == EffectCatalog.StatMaxHpDiff) return AbsDiff(state.GetMaxHp(false), state.GetMaxHp(true));
            if (stat == EffectCatalog.StatTiPoDiff) return AbsDiff(state.GetTiPo(false), state.GetTiPo(true));
            if (stat == EffectCatalog.StatDebuffCount) return state.GetDebuffCount(enemy);
            if (stat == EffectCatalog.StatDebuffTypes) return state.GetDebuffTypeCount(enemy);
            if (stat == EffectCatalog.StatWuXingCount) return state.GetWuXingActiveCount();
            if (stat == EffectCatalog.StatZongZiCount) return state.GetZongZiCount(enemy);
            return 0;
        }

        static int AbsDiff(int a, int b)
        {
            long d = (long)a - (long)b;
            if (d < 0) d = -d;
            return ClampInt(d);
        }

        static int ParseWuXingToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return 0;
            string t = raw.Trim().ToLowerInvariant();
            if (t == "237" || t == "jin" || t == "metal" || t == "金" || t == "金灵") return EffectCatalog.BuffJiHuoJinLing;
            if (t == "238" || t == "mu" || t == "wood" || t == "木" || t == "木灵") return EffectCatalog.BuffJiHuoMuLing;
            if (t == "239" || t == "shui" || t == "water" || t == "水" || t == "水灵") return EffectCatalog.BuffJiHuoShuiLing;
            if (t == "240" || t == "huo" || t == "fire" || t == "火" || t == "火灵") return EffectCatalog.BuffJiHuoHuoLing;
            if (t == "241" || t == "tu" || t == "earth" || t == "土" || t == "土灵") return EffectCatalog.BuffJiHuoTuLing;
            return 0;
        }

        static bool Compare(int lhs, string op, int rhs)
        {
            if (op == EffectCatalog.OpGt) return lhs > rhs;
            if (op == EffectCatalog.OpEq) return lhs == rhs;
            if (op == EffectCatalog.OpLe) return lhs <= rhs;
            if (op == EffectCatalog.OpLt) return lhs < rhs;
            return lhs >= rhs;
        }

        static int ClampInt(long v)
        {
            if (v > int.MaxValue) return int.MaxValue;
            if (v < int.MinValue) return int.MinValue;
            return (int)v;
        }
    }
}
