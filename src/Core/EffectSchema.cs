using System.Collections.Generic;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 动态数值表达式：Base + clamp(floor(SourceValue * Numerator / Denominator), Cap)。
    /// 支持可选消耗来源（如「消耗全部灵气，每点+4攻」「消耗全部卦象」）。
    /// </summary>
    public sealed class ValueExpr
    {
        public int Base = 0;
        public string ScaleSource = EffectCatalog.ScaleNone;
        public int ScaleBuffId = EffectCatalog.BuffJianYi;
        public int ScaleNumerator = 1;
        public int ScaleDenominator = 1;
        public int ScaleCap = 0; // <= 0 表示无上限
        public bool ConsumeSource = false;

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
            copy.ScaleSource = ScaleSource;
            copy.ScaleBuffId = ScaleBuffId;
            copy.ScaleNumerator = ScaleNumerator;
            copy.ScaleDenominator = ScaleDenominator;
            copy.ScaleCap = ScaleCap;
            copy.ConsumeSource = ConsumeSource;
            return copy;
        }

        public void Normalize()
        {
            if (Base < -9999) Base = -9999;
            if (Base > 9999) Base = 9999;
            ScaleSource = EffectCatalog.NormalizeScaleSource(ScaleSource);
            if (ScaleBuffId <= 0) ScaleBuffId = EffectCatalog.BuffJianYi;
            if (ScaleNumerator < -999) ScaleNumerator = -999;
            if (ScaleNumerator > 999) ScaleNumerator = 999;
            if (ScaleDenominator < 1) ScaleDenominator = 1;
            if (ScaleDenominator > 999) ScaleDenominator = 999;
            if (ScaleCap < 0) ScaleCap = 0;
            if (ScaleCap > 99999) ScaleCap = 99999;
        }

        public bool HasScaling
        {
            get { return ScaleSource != EffectCatalog.ScaleNone && ScaleNumerator != 0; }
        }
    }

    /// <summary>
    /// 条件分支判定规则（支持连云、后招、星位、五行激活、击伤、上次消耗层数、属性/Buff 阈值、卦象随机检定与取反）。
    /// </summary>
    public sealed class ConditionSpec
    {
        public string Kind = EffectCatalog.CondAlways;
        public string Op = EffectCatalog.OpGe;
        public string Stat = EffectCatalog.StatHp;
        public int BuffId = EffectCatalog.BuffJianYi;
        public int Threshold = 1;
        public bool Negate = false;

        public ConditionSpec Clone()
        {
            var c = new ConditionSpec();
            c.Kind = Kind;
            c.Op = Op;
            c.Stat = Stat;
            c.BuffId = BuffId;
            c.Threshold = Threshold;
            c.Negate = Negate;
            return c;
        }

        public void Normalize()
        {
            Kind = EffectCatalog.NormalizeConditionKind(Kind);
            Op = EffectCatalog.NormalizeOp(Op);
            Stat = EffectCatalog.NormalizeStat(Stat);
            if (BuffId < 0) BuffId = 0;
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
    /// 单条可视化效果积木（基础动作、条件分支、消耗分支、重复块、负面减半、成长、下张牌附魔）。
    /// </summary>
    public sealed class EffectStep
    {
        public const int MaxNestingDepth = 4;

        public string Kind = EffectCatalog.ActAttack;
        public string Target = EffectCatalog.TargetEnemy;
        public ValueExpr Amount = ValueExpr.Fixed(6);
        public int Count = 1;           // 攻击段数 / 附魔生效张数（1..20）
        public ValueExpr CountExpr;     // 可选：动态攻击段数（如每 X 体魄多 1 段）
        public int RandomMax = 0;       // 随机额外上限（> 0 时表示「基础~随机上限」）
        public bool IgnoreDef = false;  // 攻击是否无视防御
        public int QiShiMult = 1;       // 攻击气势倍率（1=原版，2=双倍气势）
        public int JianYiMult = 1;      // 攻击剑意倍率（1=原版，2=双倍剑意）
        public int BuffId = EffectCatalog.BuffJianYi;
        public string SpendResource = EffectCatalog.ResBuff;
        public string SpendMode = EffectCatalog.SpendExact;
        public string FilterName = "";  // ActEnchantNext：目标牌名关键词（空=任意下一张牌）
        public ConditionSpec Condition = new ConditionSpec();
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
            s.IgnoreDef = IgnoreDef;
            s.QiShiMult = QiShiMult;
            s.JianYiMult = JianYiMult;
            s.BuffId = BuffId;
            s.SpendResource = SpendResource;
            s.SpendMode = SpendMode;
            s.FilterName = FilterName ?? "";
            s.Condition = Condition != null ? Condition.Clone() : new ConditionSpec();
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
            string defaultTarget = (Kind == EffectCatalog.ActAttack || Kind == EffectCatalog.ActDirectDamage)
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
            if (QiShiMult < 1) QiShiMult = 1;
            if (QiShiMult > 5) QiShiMult = 5;
            if (JianYiMult < 1) JianYiMult = 1;
            if (JianYiMult > 5) JianYiMult = 5;
            if (BuffId <= 0) BuffId = EffectCatalog.BuffJianYi;

            SpendResource = EffectCatalog.NormalizeSpendResource(SpendResource);
            SpendMode = EffectCatalog.NormalizeSpendMode(SpendMode);
            FilterName = FilterName != null ? FilterName.Trim() : "";
            if (FilterName.Length > 24) FilterName = FilterName.Substring(0, 24);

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
    /// 持续/被动触发器（打出该牌后在本场战斗中挂起，满足对应时机自动触发积木步骤）。
    /// </summary>
    public sealed class TriggerHook
    {
        public string Timing = EffectCatalog.TrigTurnStart;
        public int MaxTriggers = 0; // 0 = 不限次数
        public readonly List<EffectStep> Steps = new List<EffectStep>();

        public TriggerHook Clone()
        {
            var h = new TriggerHook();
            h.Timing = Timing;
            h.MaxTriggers = MaxTriggers;
            for (int i = 0; i < Steps.Count; i++)
            {
                if (Steps[i] != null) h.Steps.Add(Steps[i].Clone());
            }
            return h;
        }

        public void Normalize()
        {
            Timing = EffectCatalog.NormalizeTiming(Timing);
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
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
    /// 持续属性/Buff 增益修改器（例如锟铻劲环：「每次加体魄或气势时额外多加 1 点」）。
    /// 通过零冲突前置钩子在正向增加对应属性/Buff 时直接叠加 Bonus，自动触发原版飘字与 UI 刷新。
    /// </summary>
    public sealed class StatModifierHook
    {
        public string TargetKind = EffectCatalog.ModTiPo;
        public int BuffId = EffectCatalog.BuffQiShi;
        public int Bonus = 1;
        public int MaxTriggers = 0; // 0 = 本场不限次数

        public StatModifierHook Clone()
        {
            var m = new StatModifierHook();
            m.TargetKind = TargetKind;
            m.BuffId = BuffId;
            m.Bonus = Bonus;
            m.MaxTriggers = MaxTriggers;
            return m;
        }

        public void Normalize()
        {
            TargetKind = EffectCatalog.NormalizeModifierTarget(TargetKind);
            if (BuffId <= 0) BuffId = EffectCatalog.BuffQiShi;
            if (Bonus < 1) Bonus = 1;
            if (Bonus > 999) Bonus = 999;
            if (MaxTriggers < 0) MaxTriggers = 0;
            if (MaxTriggers > 99) MaxTriggers = 99;
        }
    }

    /// <summary>
    /// 单个星级（1 / 2 / 3 级）的完整战斗效果脚本。
    /// </summary>
    public sealed class StarEffectPlan
    {
        public readonly List<EffectStep> OnPlay = new List<EffectStep>();
        public readonly List<TriggerHook> Triggers = new List<TriggerHook>();
        public readonly List<StatModifierHook> Modifiers = new List<StatModifierHook>();

        public StarEffectPlan Clone()
        {
            var p = new StarEffectPlan();
            for (int i = 0; i < OnPlay.Count; i++)
            {
                if (OnPlay[i] != null) p.OnPlay.Add(OnPlay[i].Clone());
            }
            for (int i = 0; i < Triggers.Count; i++)
            {
                if (Triggers[i] != null) p.Triggers.Add(Triggers[i].Clone());
            }
            for (int i = 0; i < Modifiers.Count; i++)
            {
                if (Modifiers[i] != null) p.Modifiers.Add(Modifiers[i].Clone());
            }
            return p;
        }

        public void Normalize()
        {
            for (int i = OnPlay.Count - 1; i >= 0; i--)
            {
                if (OnPlay[i] == null) OnPlay.RemoveAt(i);
                else OnPlay[i].Normalize();
            }
            if (OnPlay.Count > 24)
            {
                OnPlay.RemoveRange(24, OnPlay.Count - 24);
            }

            for (int i = Triggers.Count - 1; i >= 0; i--)
            {
                if (Triggers[i] == null) Triggers.RemoveAt(i);
                else Triggers[i].Normalize();
            }
            if (Triggers.Count > 8)
            {
                Triggers.RemoveRange(8, Triggers.Count - 8);
            }

            for (int i = Modifiers.Count - 1; i >= 0; i--)
            {
                if (Modifiers[i] == null) Modifiers.RemoveAt(i);
                else Modifiers[i].Normalize();
            }
            if (Modifiers.Count > 8)
            {
                Modifiers.RemoveRange(8, Modifiers.Count - 8);
            }
        }

        public bool IsEmpty
        {
            get { return OnPlay.Count == 0 && Triggers.Count == 0 && Modifiers.Count == 0; }
        }
    }

    /// <summary>
    /// 一张自定义牌的 1 / 2 / 3 星战斗效果集合（作为 CardDiy v4 JSON 的外挂 gameplayEffects 块）。
    /// </summary>
    public sealed class CardGameplayEffects
    {
        public const int CurrentEffectVersion = 2;

        public int EffectVersion = CurrentEffectVersion;
        public bool AutoGenerateDesc = false;
        public StarEffectPlan Lv1 = new StarEffectPlan();
        public StarEffectPlan Lv2 = new StarEffectPlan();
        public StarEffectPlan Lv3 = new StarEffectPlan();

        /// <summary>
        /// 获取指定星级本身的效果脚本（用于编辑器精确查看与编辑）。
        /// </summary>
        public StarEffectPlan GetPlanForStar(int star)
        {
            if (star == 3) return Lv3 ?? (Lv3 = new StarEffectPlan());
            if (star == 2) return Lv2 ?? (Lv2 = new StarEffectPlan());
            return Lv1 ?? (Lv1 = new StarEffectPlan());
        }

        /// <summary>
        /// 实战解析指定星级的效果脚本：若高星级暂未配置（为空），自动回退到相邻低星级已配效果（3→2→1），
        /// 避免玩家只配了 1 级就升星开打时出现白板。
        /// </summary>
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
            g.Lv1 = Lv1 != null ? Lv1.Clone() : new StarEffectPlan();
            g.Lv2 = Lv2 != null ? Lv2.Clone() : new StarEffectPlan();
            g.Lv3 = Lv3 != null ? Lv3.Clone() : new StarEffectPlan();
            return g;
        }

        public void Normalize()
        {
            if (EffectVersion <= 0) EffectVersion = CurrentEffectVersion;
            if (Lv1 == null) Lv1 = new StarEffectPlan();
            if (Lv2 == null) Lv2 = new StarEffectPlan();
            if (Lv3 == null) Lv3 = new StarEffectPlan();
            Lv1.Normalize();
            Lv2.Normalize();
            Lv3.Normalize();
        }
    }
}
