using System.Collections.Generic;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 动态数值表达式（v3）：
    ///   - 支持常规四则运算：Base (Op: +|-|*|/) clamp(floor(Source1 * Num1 / Den1), Cap) (Op2: +|-|*|/) floor(Source2 * Num2 / Den2)；
    ///   - 支持可选高级四则公式 Formula（完整支持 + - * / % 括号、min/max、单一/全部负面计数、任意 Buff ID 与全部属性变量）；
    ///   - 支持可选消耗来源（如「消耗全部灵气，每点+4攻」「消耗全部卦象」）。
    /// </summary>
    public sealed class ValueExpr
    {
        public int Base = 0;
        public string ScaleOp = EffectCatalog.ArithAdd; // "+" | "-" | "*" | "/"
        public string ScaleSource = EffectCatalog.ScaleNone;
        public int ScaleBuffId = EffectCatalog.BuffJianYi;
        public string ScaleFilter = "";
        public int ScaleNumerator = 1;
        public int ScaleDenominator = 1;
        public int ScaleCap = 0; // <= 0 表示无上限
        public bool ConsumeSource = false;

        // 可选第二动态项（支持多来源自由加减乘除，如 敌方内伤*2 + 敌方破绽*3）
        public string ScaleOp2 = EffectCatalog.ArithAdd;
        public string ScaleSource2 = EffectCatalog.ScaleNone;
        public int ScaleBuffId2 = EffectCatalog.BuffNeiShang;
        public string ScaleFilter2 = "";
        public int ScaleNumerator2 = 1;
        public int ScaleDenominator2 = 1;

        // 可选高级四则公式（非空时优先于可视化单/双项缩放求值，例如 "(enemy_debuff + self_buff(100)) * 2 / 3"）
        public string Formula = "";

        public static ValueExpr Fixed(int value)
        {
            var e = new ValueExpr();
            e.Base = value;
            return e;
        }

        public ValueExpr Clone()
        {
            var copy = new ValueExpr();
            copy.Base = Base;
            copy.ScaleOp = ScaleOp;
            copy.ScaleSource = ScaleSource;
            copy.ScaleBuffId = ScaleBuffId;
            copy.ScaleFilter = ScaleFilter ?? "";
            copy.ScaleNumerator = ScaleNumerator;
            copy.ScaleDenominator = ScaleDenominator;
            copy.ScaleCap = ScaleCap;
            copy.ConsumeSource = ConsumeSource;
            copy.ScaleOp2 = ScaleOp2;
            copy.ScaleSource2 = ScaleSource2;
            copy.ScaleBuffId2 = ScaleBuffId2;
            copy.ScaleFilter2 = ScaleFilter2 ?? "";
            copy.ScaleNumerator2 = ScaleNumerator2;
            copy.ScaleDenominator2 = ScaleDenominator2;
            copy.Formula = Formula ?? "";
            return copy;
        }

        public void Normalize()
        {
            if (Base < -99999) Base = -99999;
            if (Base > 99999) Base = 99999;
            ScaleOp = EffectCatalog.NormalizeArithOp(ScaleOp);
            ScaleSource = EffectCatalog.NormalizeScaleSource(ScaleSource);
            if (ScaleBuffId <= 0) ScaleBuffId = EffectCatalog.BuffJianYi;
            ScaleFilter = ScaleFilter != null ? ScaleFilter.Trim() : "";
            if (ScaleFilter.Length > 24) ScaleFilter = ScaleFilter.Substring(0, 24);
            if (ScaleNumerator < -999) ScaleNumerator = -999;
            if (ScaleNumerator > 999) ScaleNumerator = 999;
            if (ScaleDenominator < 1) ScaleDenominator = 1;
            if (ScaleDenominator > 999) ScaleDenominator = 999;
            if (ScaleCap < 0) ScaleCap = 0;
            if (ScaleCap > 99999) ScaleCap = 99999;

            ScaleOp2 = EffectCatalog.NormalizeArithOp(ScaleOp2);
            ScaleSource2 = EffectCatalog.NormalizeScaleSource(ScaleSource2);
            if (ScaleBuffId2 <= 0) ScaleBuffId2 = EffectCatalog.BuffNeiShang;
            ScaleFilter2 = ScaleFilter2 != null ? ScaleFilter2.Trim() : "";
            if (ScaleFilter2.Length > 24) ScaleFilter2 = ScaleFilter2.Substring(0, 24);
            if (ScaleNumerator2 < -999) ScaleNumerator2 = -999;
            if (ScaleNumerator2 > 999) ScaleNumerator2 = 999;
            if (ScaleDenominator2 < 1) ScaleDenominator2 = 1;
            if (ScaleDenominator2 > 999) ScaleDenominator2 = 999;

            Formula = Formula != null ? Formula.Trim() : "";
            if (Formula.Length > 200) Formula = Formula.Substring(0, 200);
        }

        public bool HasFormula
        {
            get { return !string.IsNullOrEmpty(Formula); }
        }

        public bool HasTerm1
        {
            get { return ScaleSource != EffectCatalog.ScaleNone && ScaleNumerator != 0; }
        }

        public bool HasTerm2
        {
            get { return ScaleSource2 != EffectCatalog.ScaleNone && ScaleNumerator2 != 0; }
        }

        public bool HasScaling
        {
            get { return HasFormula || HasTerm1 || HasTerm2; }
        }
    }

    /// <summary>
    /// 条件分支判定规则（支持连云、先机、先手、后招、星位、奇偶格/指定格号、回合数、相邻牌名、五行激活、击伤、上次变动值、属性/Buff/负面计数阈值、卦象概率与取反）。
    /// </summary>
    public sealed class ConditionSpec
    {
        public string Kind = EffectCatalog.CondAlways;
        public string Op = EffectCatalog.OpGe;
        public string Stat = EffectCatalog.StatHp;
        public int BuffId = EffectCatalog.BuffJianYi;
        public int Threshold = 1;
        public string TextArg = ""; // CondNeighborName：匹配相邻牌名关键词（Stat="prev"|"next"|"either"）
        public bool Negate = false;

        public ConditionSpec Clone()
        {
            var c = new ConditionSpec();
            c.Kind = Kind;
            c.Op = Op;
            c.Stat = Stat;
            c.BuffId = BuffId;
            c.Threshold = Threshold;
            c.TextArg = TextArg ?? "";
            c.Negate = Negate;
            return c;
        }

        public void Normalize()
        {
            Kind = EffectCatalog.NormalizeConditionKind(Kind);
            Op = EffectCatalog.NormalizeOp(Op);
            if (Kind == EffectCatalog.CondNeighborName)
            {
                string s = Stat != null ? Stat.Trim().ToLowerInvariant() : "prev";
                Stat = (s == "next" || s == "either" || s == "skipped") ? s : "prev";
            }
            else
            {
                Stat = EffectCatalog.NormalizeStat(Stat);
            }
            if (BuffId < 0) BuffId = 0;
            TextArg = TextArg != null ? TextArg.Trim() : "";
            int maxTextLen = (Kind == EffectCatalog.CondFormulaCmp || Kind == EffectCatalog.CondWuXingActive) ? 120 : 24;
            if (TextArg.Length > maxTextLen) TextArg = TextArg.Substring(0, maxTextLen);
            if (Kind == EffectCatalog.CondGuaChance)
            {
                if (Threshold < 1) Threshold = 1;
                if (Threshold > 99) Threshold = 99;
            }
            else
            {
                if (Threshold < -99999) Threshold = -99999;
                if (Threshold > 99999) Threshold = 99999;
            }
        }
    }

    /// <summary>
    /// 单条可视化效果积木（基础动作、条件分支、消耗分支、重复块、负面减半、转移 Buff、停止回合、跳牌、再动上限、反转/换位、虚弱/破绽倍率、成长、下张牌/下次攻击附魔）。
    /// </summary>
    public sealed class EffectStep
    {
        public const int MaxNestingDepth = 4;

        public string Kind = EffectCatalog.ActAttack;
        public string Target = EffectCatalog.TargetEnemy;
        public ValueExpr Amount = ValueExpr.Fixed(6);
        public int Count = 1;           // 攻击段数 / 附魔生效张数或攻击次数（1..20）
        public ValueExpr CountExpr;     // 可选：动态攻击段数（如每 X 体魄多 1 段）
        public int RandomMax = 0;       // 随机额外上限（> 0 时表示「基础~随机上限」）
        public ValueExpr RandomMaxExpr; // 可选：动态随机上限（如星弈·倒扑「1~(3+失去*2)星力」）
        public bool IgnoreDef = false;  // 攻击 / 下次攻击附魔是否无视防御
        public int QiShiMult = 1;       // 攻击气势倍率（1=原版，2=双倍气势）
        public int JianYiMult = 1;      // 攻击剑意倍率（1=原版，2=双倍剑意）
        public int BuffId = EffectCatalog.BuffJianYi;
        public string SpendResource = EffectCatalog.ResBuff;
        public string SpendMode = EffectCatalog.SpendExact;
        public string FilterName = "";          // ActEnchantNext：目标牌名/类别关键词（空=任意下张牌；支持「崩拳」「云剑」「狂剑」「灵剑」「后招」）
        public bool PassThroughLianBeng = true; // ActEnchantNext：遇到「崩拳·连」时是否顺延保留给再下一张牌
        public bool BeforeCard = false;         // ActEnchantNext：是否在目标牌出牌前结算（默认 false = 出牌后）
        public bool NoOverflowDef = false;      // ActBuff(气势)：超出上限部分不转为防，并将溢出量写入 LastDelta
        public string SharedKey = "";           // ActAddTrigger：同名共享单回合最多触发 1 次防重键
        public string TransferMode = EffectCatalog.TransferSpecific; // ActTransferBuff：specific | one_debuff | all_debuffs
        public string PotencyTarget = EffectCatalog.PotencyXuRuo;    // ActDebuffPotency：xuruo | pozhan
        public string Scope = EffectCatalog.ScopeBattle;             // ActActionAgainCap：battle | turn
        public string SwapMode = EffectCatalog.SwapNext;             // ActSwapCards：next | prev | first_last | custom
        public string JumpMode = EffectCatalog.JumpToSlot;           // ActJumpSlot：slot | prev | next | keyword
        public int GridA = 1;                                        // ActSwapCards(custom)：1..8
        public int GridB = 2;                                        // ActSwapCards(custom)：1..8
        public bool RaiseTo = false;                                 // ActBuff：是否「加至 N 层」（而非增减 N 层）
        public int DurationTurns = 0;                                // ActStatAlias / ActCostSub / ActAddTrigger / ActDamageReduce：持续回合数（0=本场持续）
        public int MaxTriggers = 0;                                  // ActAddTrigger：最大触发次数（0=不限，1=一次性触发）
        public string Timing = EffectCatalog.TrigOnDefLoss;          // ActAddTrigger：触发时机
        public ConditionSpec Condition = new ConditionSpec();        // ActIf 条件；或 ActSpend 可选「满足此条件时不消耗资源但仍走成功分支」
        public bool UseWaiveCondition = false;                       // ActSpend：是否启用 Condition 作为免耗条件
        public readonly List<EffectStep> ThenSteps = new List<EffectStep>();
        public readonly List<EffectStep> ElseSteps = new List<EffectStep>();

        public EffectStep Clone()
        {
            return CloneWithDepth(0);
        }

        EffectStep CloneWithDepth(int depth)
        {
            var s = new EffectStep();
            s.Kind = Kind;
            s.Target = Target;
            s.Amount = Amount != null ? Amount.Clone() : ValueExpr.Fixed(0);
            s.Count = Count;
            s.CountExpr = CountExpr != null ? CountExpr.Clone() : null;
            s.RandomMax = RandomMax;
            s.RandomMaxExpr = RandomMaxExpr != null ? RandomMaxExpr.Clone() : null;
            s.IgnoreDef = IgnoreDef;
            s.QiShiMult = QiShiMult;
            s.JianYiMult = JianYiMult;
            s.BuffId = BuffId;
            s.SpendResource = SpendResource;
            s.SpendMode = SpendMode;
            s.FilterName = FilterName ?? "";
            s.PassThroughLianBeng = PassThroughLianBeng;
            s.BeforeCard = BeforeCard;
            s.NoOverflowDef = NoOverflowDef;
            s.SharedKey = SharedKey ?? "";
            s.TransferMode = TransferMode;
            s.PotencyTarget = PotencyTarget;
            s.Scope = Scope;
            s.SwapMode = SwapMode;
            s.JumpMode = JumpMode;
            s.GridA = GridA;
            s.GridB = GridB;
            s.RaiseTo = RaiseTo;
            s.DurationTurns = DurationTurns;
            s.MaxTriggers = MaxTriggers;
            s.Timing = Timing;
            s.Condition = Condition != null ? Condition.Clone() : new ConditionSpec();
            s.UseWaiveCondition = UseWaiveCondition;
            if (depth < MaxNestingDepth)
            {
                for (int i = 0; i < ThenSteps.Count; i++)
                {
                    if (ThenSteps[i] != null) s.ThenSteps.Add(ThenSteps[i].CloneWithDepth(depth + 1));
                }
                for (int i = 0; i < ElseSteps.Count; i++)
                {
                    if (ElseSteps[i] != null) s.ElseSteps.Add(ElseSteps[i].CloneWithDepth(depth + 1));
                }
            }
            return s;
        }

        public void Normalize()
        {
            NormalizeWithDepth(0);
        }

        void NormalizeWithDepth(int depth)
        {
            Kind = EffectCatalog.NormalizeActionKind(Kind);
            string defaultTarget = (Kind == EffectCatalog.ActAttack || Kind == EffectCatalog.ActDirectDamage
                || Kind == EffectCatalog.ActLoseHpMaxHp
                || Kind == EffectCatalog.ActSkipTurn || Kind == EffectCatalog.ActSkipNextCard
                || Kind == EffectCatalog.ActTransferBuff || Kind == EffectCatalog.ActDebuffPotency)
                ? EffectCatalog.TargetEnemy
                : EffectCatalog.TargetSelf;
            Target = EffectCatalog.NormalizeTarget(Target, defaultTarget);

            if (Amount == null) Amount = ValueExpr.Fixed(0);
            Amount.Normalize();

            if (Count < 1) Count = 1;
            if (Count > 20) Count = 20;
            if (CountExpr != null)
            {
                CountExpr.Normalize();
                if (!CountExpr.HasScaling && CountExpr.Base <= 0)
                {
                    CountExpr = null;
                }
            }

            if (RandomMax < 0) RandomMax = 0;
            if (RandomMax > 9999) RandomMax = 9999;
            if (RandomMaxExpr != null)
            {
                RandomMaxExpr.Normalize();
                if (!RandomMaxExpr.HasScaling && RandomMaxExpr.Base <= 0)
                {
                    RandomMaxExpr = null;
                }
            }
            if (QiShiMult < 1) QiShiMult = 1;
            if (QiShiMult > 5) QiShiMult = 5;
            if (JianYiMult < 1) JianYiMult = 1;
            if (JianYiMult > 5) JianYiMult = 5;
            if (BuffId <= 0) BuffId = EffectCatalog.BuffJianYi;

            SpendResource = EffectCatalog.NormalizeSpendResource(SpendResource);
            SpendMode = EffectCatalog.NormalizeSpendMode(SpendMode);
            FilterName = FilterName != null ? FilterName.Trim() : "";
            if (FilterName.Length > 24) FilterName = FilterName.Substring(0, 24);
            SharedKey = SharedKey != null ? SharedKey.Trim() : "";
            if (SharedKey.Length > 32) SharedKey = SharedKey.Substring(0, 32);
            TransferMode = EffectCatalog.NormalizeTransferMode(TransferMode);
            PotencyTarget = EffectCatalog.NormalizePotencyTarget(PotencyTarget);
            if (Kind == EffectCatalog.ActCardAtkMod)
                Scope = string.Equals(Scope, EffectCatalog.AtkModConvertHpMax, System.StringComparison.OrdinalIgnoreCase)
                    ? EffectCatalog.AtkModConvertHpMax : EffectCatalog.AtkModAdd;
            else if (Kind == EffectCatalog.ActDirectDamage)
                Scope = string.Equals(Scope, EffectCatalog.DmgModeHitDef, System.StringComparison.OrdinalIgnoreCase)
                    ? EffectCatalog.DmgModeHitDef : EffectCatalog.DmgModeReduceHp;
            else if (Kind == EffectCatalog.ActAddXingWei)
            {
                string xw = Scope != null ? Scope.Trim().ToLowerInvariant() : "";
                Scope = (xw == "next" || xw == "prev") ? xw : "self";
            }
            else
                Scope = EffectCatalog.NormalizeScope(Scope);
            SwapMode = EffectCatalog.NormalizeSwapMode(SwapMode);
            JumpMode = EffectCatalog.NormalizeJumpMode(JumpMode);
            if (GridA < 1) GridA = 1;
            if (GridA > 8) GridA = 8;
            if (GridB < 1) GridB = 1;
            if (GridB > 8) GridB = 8;
            if (DurationTurns < 0) DurationTurns = 0;
            if (DurationTurns > 99) DurationTurns = 99;
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
            Timing = EffectCatalog.NormalizeTiming(Timing);

            if (Condition == null) Condition = new ConditionSpec();
            Condition.Normalize();

            if (depth >= MaxNestingDepth)
            {
                ThenSteps.Clear();
                ElseSteps.Clear();
                return;
            }

            NormalizeStepList(ThenSteps, depth + 1);
            NormalizeStepList(ElseSteps, depth + 1);
        }

        static void NormalizeStepList(List<EffectStep> list, int nextDepth)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null) list.RemoveAt(i);
                else list[i].NormalizeWithDepth(nextDepth);
            }
            if (list.Count > 24)
            {
                list.RemoveRange(24, list.Count - 24);
            }
        }

        public static EffectStep Attack(int dmg, int count, bool ignoreDef)
        {
            var s = new EffectStep();
            s.Kind = EffectCatalog.ActAttack;
            s.Target = EffectCatalog.TargetEnemy;
            s.Amount = ValueExpr.Fixed(dmg);
            s.Count = count;
            s.IgnoreDef = ignoreDef;
            return s;
        }

        public static EffectStep Def(int amount)
        {
            var s = new EffectStep();
            s.Kind = EffectCatalog.ActDef;
            s.Target = EffectCatalog.TargetSelf;
            s.Amount = ValueExpr.Fixed(amount);
            return s;
        }

        public static EffectStep Anima(int delta)
        {
            var s = new EffectStep();
            s.Kind = EffectCatalog.ActAnima;
            s.Target = EffectCatalog.TargetSelf;
            s.Amount = ValueExpr.Fixed(delta);
            return s;
        }

        public static EffectStep Buff(string target, int buffId, int stacks)
        {
            var s = new EffectStep();
            s.Kind = EffectCatalog.ActBuff;
            s.Target = target;
            s.BuffId = buffId;
            s.Amount = ValueExpr.Fixed(stacks);
            return s;
        }

        public static EffectStep ActionAgain()
        {
            var s = new EffectStep();
            s.Kind = EffectCatalog.ActActionAgain;
            s.Target = EffectCatalog.TargetSelf;
            s.Amount = ValueExpr.Fixed(1);
            return s;
        }
    }

    /// <summary>
    /// 持续/被动触发器（打出该牌后挂起；若勾选 PassiveInDeck，则只需放入卡组即开局自动挂起，无需打出）。
    /// </summary>
    public sealed class TriggerHook
    {
        public string Timing = EffectCatalog.TrigTurnStart;
        public string FilterName = ""; // before_card / after_card / enemy_before_card / enemy_after_card 匹配牌名或类别关键词（空=任意牌）
        public int MaxTriggers = 0; // 0 = 不限次数
        public int DurationTurns = 0; // 0 = 本场持续，>0 = 持续 N 回合
        public int Threshold = 1; // 每累计 N 点触发 1 次（on_def_loss 等）
        public string SharedKey = ""; // 非空时同键共享每回合最多触发 1 次
        public bool PassiveInDeck = false;
        public readonly List<EffectStep> Steps = new List<EffectStep>();

        public TriggerHook Clone()
        {
            var h = new TriggerHook();
            h.Timing = Timing;
            h.FilterName = FilterName ?? "";
            h.MaxTriggers = MaxTriggers;
            h.DurationTurns = DurationTurns;
            h.Threshold = Threshold;
            h.SharedKey = SharedKey ?? "";
            h.PassiveInDeck = PassiveInDeck;
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i] != null) h.Steps.Add(Steps[i].Clone());
            }
            return h;
        }

        public void Normalize()
        {
            Timing = EffectCatalog.NormalizeTiming(Timing);
            FilterName = FilterName != null ? FilterName.Trim() : "";
            if (FilterName.Length > 24) FilterName = FilterName.Substring(0, 24);
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
            if (DurationTurns < 0) DurationTurns = 0;
            if (DurationTurns > 99) DurationTurns = 99;
            if (Threshold < 1) Threshold = 1;
            if (Threshold > 999) Threshold = 999;
            SharedKey = SharedKey != null ? SharedKey.Trim() : "";
            if (SharedKey.Length > 32) SharedKey = SharedKey.Substring(0, 32);
            for (int i = Steps.Count - 1; i >= 0; i--)
            {
                if (Steps[i] == null) Steps.RemoveAt(i);
                else Steps[i].Normalize();
            }
            if (Steps.Count > 16)
            {
                Steps.RemoveRange(16, Steps.Count - 16);
            }
        }
    }

    /// <summary>
    /// 持续属性/Buff 增益修改器（例如锟铻劲环：「每次加体魄或气势时额外多加 1 点」；支持可选牌名过滤与被动在牌组即生效）。
    /// </summary>
    public sealed class StatModifierHook
    {
        public string TargetKind = EffectCatalog.ModTiPo;
        public int BuffId = EffectCatalog.BuffQiShi;
        public string FilterName = ""; // 可选：仅在打出含该关键词的牌期间生效（空=始终生效）
        public int Bonus = 1;
        public int MaxTriggers = 0; // 0 = 本场不限次数
        public bool PassiveInDeck = false;

        public StatModifierHook Clone()
        {
            var m = new StatModifierHook();
            m.TargetKind = TargetKind;
            m.BuffId = BuffId;
            m.FilterName = FilterName ?? "";
            m.Bonus = Bonus;
            m.MaxTriggers = MaxTriggers;
            m.PassiveInDeck = PassiveInDeck;
            return m;
        }

        public void Normalize()
        {
            TargetKind = EffectCatalog.NormalizeModifierTarget(TargetKind);
            if (BuffId <= 0) BuffId = EffectCatalog.BuffQiShi;
            FilterName = FilterName != null ? FilterName.Trim() : "";
            if (FilterName.Length > 24) FilterName = FilterName.Substring(0, 24);
            if (Bonus < -999) Bonus = -999;
            if (Bonus > 999) Bonus = 999;
            if (Bonus == 0) Bonus = 1;
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
        }
    }

    /// <summary>
    /// 条件免耗/减耗规则（满足条件时，此牌免除或按 ReduceAmount 减少灵气 / 生命消耗，或免除耗尽）。
    /// </summary>
    public sealed class CostWaiveRule
    {
        public string WaiveTarget = EffectCatalog.WaiveAnima;
        public ConditionSpec Condition = new ConditionSpec();
        public ValueExpr ReduceAmount; // 可选：非空且 >0 时按量减耗，为空时全免为 0

        public CostWaiveRule Clone()
        {
            var r = new CostWaiveRule();
            r.WaiveTarget = WaiveTarget;
            r.Condition = Condition != null ? Condition.Clone() : new ConditionSpec();
            r.ReduceAmount = ReduceAmount != null ? ReduceAmount.Clone() : null;
            return r;
        }

        public void Normalize()
        {
            WaiveTarget = EffectCatalog.NormalizeWaiveTarget(WaiveTarget);
            if (Condition == null) Condition = new ConditionSpec();
            Condition.Normalize();
            if (ReduceAmount != null)
            {
                ReduceAmount.Normalize();
                if (!ReduceAmount.HasScaling && ReduceAmount.Base <= 0)
                {
                    ReduceAmount = null;
                }
            }
        }
    }

    /// <summary>
    /// 持续效果替换/转化规则（打出持续牌后或被动生效：将某资源/Buff/负面/出牌效果替换为另一组积木，原始变化量自动写入 LastDelta）。
    /// </summary>
    public sealed class EffectReplaceRule
    {
        public string SourceKind = EffectCatalog.RepBuff;
        public int SourceBuffId = EffectCatalog.BuffJiaGong;
        public string FilterName = ""; // SourceKind == "play_card" 时匹配卡名关键词
        public string Mode = EffectCatalog.RepModeReplace; // "replace" | "convert_extra"
        public int MaxTriggers = 0;
        public bool PassiveInDeck = false;
        public readonly List<EffectStep> Steps = new List<EffectStep>();

        public EffectReplaceRule Clone()
        {
            var r = new EffectReplaceRule();
            r.SourceKind = SourceKind;
            r.SourceBuffId = SourceBuffId;
            r.FilterName = FilterName ?? "";
            r.Mode = Mode;
            r.MaxTriggers = MaxTriggers;
            r.PassiveInDeck = PassiveInDeck;
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i] != null) r.Steps.Add(Steps[i].Clone());
            }
            return r;
        }

        public void Normalize()
        {
            SourceKind = EffectCatalog.NormalizeReplaceSource(SourceKind);
            if (SourceBuffId <= 0) SourceBuffId = EffectCatalog.BuffJiaGong;
            FilterName = FilterName != null ? FilterName.Trim() : "";
            if (FilterName.Length > 24) FilterName = FilterName.Substring(0, 24);
            Mode = EffectCatalog.NormalizeReplaceMode(Mode);
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
            for (int i = Steps.Count - 1; i >= 0; i--)
            {
                if (Steps[i] == null) Steps.RemoveAt(i);
                else Steps[i].Normalize();
            }
            if (Steps.Count > 12) Steps.RemoveRange(12, Steps.Count - 12);
        }
    }

    /// <summary>
    /// 虚弱 / 破绽倍率增减规则（正数增强效果、负数削弱效果；如破绽 +20% → 从 +40% 变为 +60%，虚弱 -15% → 从 -40% 变为 -25%）。
    /// </summary>
    public sealed class DebuffPotencyRule
    {
        public string Target = EffectCatalog.TargetEnemy;
        public string DebuffKind = EffectCatalog.PotencyPoZhan;
        public int DeltaPct = 20;
        public bool PassiveInDeck = false;

        public DebuffPotencyRule Clone()
        {
            var r = new DebuffPotencyRule();
            r.Target = Target;
            r.DebuffKind = DebuffKind;
            r.DeltaPct = DeltaPct;
            r.PassiveInDeck = PassiveInDeck;
            return r;
        }

        public void Normalize()
        {
            Target = EffectCatalog.NormalizeTarget(Target, EffectCatalog.TargetEnemy);
            DebuffKind = EffectCatalog.NormalizePotencyTarget(DebuffKind);
            if (DeltaPct < -100) DeltaPct = -100;
            if (DeltaPct > 200) DeltaPct = 200;
        }
    }

    /// <summary>
    /// 单个星级（1 / 2 / 3 级）的完整战斗效果脚本（v3）。
    /// </summary>
    public sealed class StarEffectPlan
    {
        public int ChargeQi = 0;                 // 原生蓄灵值（灵气不足时自动触发蓄灵获得 N 点灵气）
        public int ExhaustUses = 0;              // 耗尽次数（0=不耗尽，1=打出1次后耗尽，N=打出N次后耗尽）
        public bool IsLianBengPassThrough = false; // 是否视作「崩拳·连」（接收下张牌附魔后顺延给再下一张）
        public bool IsPassiveCard = false;       // 是否标记为纯被动牌（全部触发/修改/替换器放入卡组即生效）

        public readonly List<EffectStep> OnPlay = new List<EffectStep>();
        public readonly List<EffectStep> OnOpening = new List<EffectStep>();
        public readonly List<EffectStep> OnRefine = new List<EffectStep>();
        public readonly List<CostWaiveRule> CostWaives = new List<CostWaiveRule>();
        public readonly List<TriggerHook> Triggers = new List<TriggerHook>();
        public readonly List<StatModifierHook> Modifiers = new List<StatModifierHook>();
        public readonly List<EffectReplaceRule> Replaces = new List<EffectReplaceRule>();
        public readonly List<DebuffPotencyRule> Potencies = new List<DebuffPotencyRule>();

        public StarEffectPlan Clone()
        {
            var p = new StarEffectPlan();
            p.ChargeQi = ChargeQi;
            p.ExhaustUses = ExhaustUses;
            p.IsLianBengPassThrough = IsLianBengPassThrough;
            p.IsPassiveCard = IsPassiveCard;
            for (int i = 0; i < OnPlay.Count; i++)
                if (OnPlay[i] != null) p.OnPlay.Add(OnPlay[i].Clone());
            for (int i = 0; i < OnOpening.Count; i++)
                if (OnOpening[i] != null) p.OnOpening.Add(OnOpening[i].Clone());
            for (int i = 0; i < OnRefine.Count; i++)
                if (OnRefine[i] != null) p.OnRefine.Add(OnRefine[i].Clone());
            for (int i = 0; i < CostWaives.Count; i++)
                if (CostWaives[i] != null) p.CostWaives.Add(CostWaives[i].Clone());
            for (int i = 0; i < Triggers.Count; i++)
                if (Triggers[i] != null) p.Triggers.Add(Triggers[i].Clone());
            for (int i = 0; i < Modifiers.Count; i++)
                if (Modifiers[i] != null) p.Modifiers.Add(Modifiers[i].Clone());
            for (int i = 0; i < Replaces.Count; i++)
                if (Replaces[i] != null) p.Replaces.Add(Replaces[i].Clone());
            for (int i = 0; i < Potencies.Count; i++)
                if (Potencies[i] != null) p.Potencies.Add(Potencies[i].Clone());
            return p;
        }

        public void Normalize()
        {
            if (ChargeQi < 0) ChargeQi = 0;
            if (ChargeQi > 99) ChargeQi = 99;
            if (ExhaustUses < 0) ExhaustUses = 0;
            if (ExhaustUses > 99) ExhaustUses = 99;

            NormalizeStepList(OnPlay, 24);
            NormalizeStepList(OnOpening, 16);
            NormalizeStepList(OnRefine, 16);

            for (int i = CostWaives.Count - 1; i >= 0; i--)
            {
                if (CostWaives[i] == null) CostWaives.RemoveAt(i);
                else CostWaives[i].Normalize();
            }
            if (CostWaives.Count > 8) CostWaives.RemoveRange(8, CostWaives.Count - 8);

            for (int i = Triggers.Count - 1; i >= 0; i--)
            {
                if (Triggers[i] == null) Triggers.RemoveAt(i);
                else Triggers[i].Normalize();
            }
            if (Triggers.Count > 8) Triggers.RemoveRange(8, Triggers.Count - 8);

            for (int i = Modifiers.Count - 1; i >= 0; i--)
            {
                if (Modifiers[i] == null) Modifiers.RemoveAt(i);
                else Modifiers[i].Normalize();
            }
            if (Modifiers.Count > 8) Modifiers.RemoveRange(8, Modifiers.Count - 8);

            for (int i = Replaces.Count - 1; i >= 0; i--)
            {
                if (Replaces[i] == null) Replaces.RemoveAt(i);
                else Replaces[i].Normalize();
            }
            if (Replaces.Count > 8) Replaces.RemoveRange(8, Replaces.Count - 8);

            for (int i = Potencies.Count - 1; i >= 0; i--)
            {
                if (Potencies[i] == null) Potencies.RemoveAt(i);
                else Potencies[i].Normalize();
            }
            if (Potencies.Count > 8) Potencies.RemoveRange(8, Potencies.Count - 8);
        }

        static void NormalizeStepList(List<EffectStep> list, int limit)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (list[i] == null) list.RemoveAt(i);
                else list[i].Normalize();
            }
            if (list.Count > limit) list.RemoveRange(limit, list.Count - limit);
        }

        public bool IsEmpty
        {
            get
            {
                return ChargeQi <= 0 && ExhaustUses <= 0 && !IsLianBengPassThrough && !IsPassiveCard
                    && OnPlay.Count == 0 && OnOpening.Count == 0 && OnRefine.Count == 0
                    && CostWaives.Count == 0 && Triggers.Count == 0 && Modifiers.Count == 0
                    && Replaces.Count == 0 && Potencies.Count == 0;
            }
        }
    }

    /// <summary>
    /// 一张自定义牌的 1 / 2 / 3 星战斗效果集合（作为 CardDiy v4 JSON 的外挂 gameplayEffects 块，v3 向下兼容 v1/v2）。
    /// </summary>
    public sealed class CardGameplayEffects
    {
        public const int CurrentEffectVersion = 3;

        public int EffectVersion = CurrentEffectVersion;
        public bool AutoGenerateDesc = false;
        public int NativeSubcategoryOverride = EffectCatalog.SubcatFollowVisual; // 0=跟随外观；8=甜粽；9=咸粽；15=马牌；7=转换；10=融汇
        public StarEffectPlan Lv1 = new StarEffectPlan();
        public StarEffectPlan Lv2 = new StarEffectPlan();
        public StarEffectPlan Lv3 = new StarEffectPlan();

        public StarEffectPlan GetPlanForStar(int star)
        {
            if (star == 3) return Lv3 ?? (Lv3 = new StarEffectPlan());
            if (star == 2) return Lv2 ?? (Lv2 = new StarEffectPlan());
            return Lv1 ?? (Lv1 = new StarEffectPlan());
        }

        public StarEffectPlan ResolvePlanForStar(int star, out int resolvedStar)
        {
            int s = star < 1 ? 1 : (star > 3 ? 3 : star);
            for (int candidate = s; candidate >= 1; candidate--)
            {
                StarEffectPlan p = GetPlanForStar(candidate);
                if (!p.IsEmpty)
                {
                    resolvedStar = candidate;
                    return p;
                }
            }
            resolvedStar = s;
            return GetPlanForStar(s);
        }

        public void SetPlanForStar(int star, StarEffectPlan plan)
        {
            StarEffectPlan safe = plan != null ? plan : new StarEffectPlan();
            if (star == 3) Lv3 = safe;
            else if (star == 2) Lv2 = safe;
            else Lv1 = safe;
        }

        public void CopyFromStarToAll(int sourceStar)
        {
            StarEffectPlan src = GetPlanForStar(sourceStar);
            if (sourceStar != 1) Lv1 = src.Clone();
            if (sourceStar != 2) Lv2 = src.Clone();
            if (sourceStar != 3) Lv3 = src.Clone();
        }

        public CardGameplayEffects Clone()
        {
            var g = new CardGameplayEffects();
            g.EffectVersion = EffectVersion;
            g.AutoGenerateDesc = AutoGenerateDesc;
            g.NativeSubcategoryOverride = NativeSubcategoryOverride;
            g.Lv1 = Lv1 != null ? Lv1.Clone() : new StarEffectPlan();
            g.Lv2 = Lv2 != null ? Lv2.Clone() : new StarEffectPlan();
            g.Lv3 = Lv3 != null ? Lv3.Clone() : new StarEffectPlan();
            return g;
        }

        public void Normalize()
        {
            if (EffectVersion <= 0) EffectVersion = CurrentEffectVersion;
            NativeSubcategoryOverride = EffectCatalog.NormalizeNativeSubcategory(NativeSubcategoryOverride);
            if (Lv1 == null) Lv1 = new StarEffectPlan();
            if (Lv2 == null) Lv2 = new StarEffectPlan();
            if (Lv3 == null) Lv3 = new StarEffectPlan();
            Lv1.Normalize();
            Lv2.Normalize();
            Lv3.Normalize();
        }
    }
}
