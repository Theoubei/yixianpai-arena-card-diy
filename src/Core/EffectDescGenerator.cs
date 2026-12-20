using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CardDiy.Core;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 将 1/2/3 星可视化积木效果自动翻译为弈仙牌风格的中文描述（对齐 CardDiy v0.4.3 DiyRichText：
    /// 自动着色攻/灵气/剑意数值与官方 6 词条，防御数值默认保持黑字，多段固定攻击采用「5×2攻」官方写法）。
    /// </summary>
    public static class EffectDescGenerator
    {
        public static string GenerateForStar(DiyCard visual, CardGameplayEffects effects, int star)
        {
            if (effects == null) return "";
            int resolvedStar;
            StarEffectPlan plan = effects.ResolvePlanForStar(star, out resolvedStar);
            var lines = new List<string>();

            if (visual != null)
            {
                if (visual.CardType == DiyCardType.Consume) lines.Add("[消耗]");
                else if (visual.CardType == DiyCardType.Sustain) lines.Add("[持续]");
            }

            for (int i = 0; i < plan.OnPlay.Count; i++)
            {
                string line = FormatStep(plan.OnPlay[i]);
                if (!string.IsNullOrEmpty(line)) lines.Add(line);
            }

            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                string trig = FormatTrigger(plan.Triggers[i]);
                if (!string.IsNullOrEmpty(trig)) lines.Add(trig);
            }

            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                string mod = FormatModifier(plan.Modifiers[i]);
                if (!string.IsNullOrEmpty(mod)) lines.Add(mod);
            }

            if (visual != null && visual.ActionAgain)
            {
                lines.Add("[再次行动]");
            }

            if (lines.Count == 0) return "无效果";

            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(lines[i]);
            }
            return sb.ToString();
        }

        static string FormatTrigger(TriggerHook hook)
        {
            if (hook == null || hook.Steps.Count == 0) return "";
            string body = JoinStepsInline(hook.Steps);
            if (string.IsNullOrEmpty(body)) return "";
            string prefix = EffectCatalog.TimingDisplay(hook.Timing);
            if (hook.MaxTriggers > 0)
            {
                prefix = prefix + "（最多" + N(hook.MaxTriggers) + "次）";
            }
            return prefix + "：" + body;
        }

        static string FormatModifier(StatModifierHook mod)
        {
            if (mod == null) return "";
            string target = EffectCatalog.ModifierTargetDisplay(mod.TargetKind, mod.BuffId);
            string cap = mod.MaxTriggers > 0 ? ("（最多" + N(mod.MaxTriggers) + "次）") : "";
            return "每次增加" + target + "时多加" + N(mod.Bonus) + "点" + cap;
        }

        static string JoinStepsInline(List<EffectStep> steps)
        {
            var sb = new StringBuilder();
            int count = 0;
            for (int i = 0; i < steps.Count; i++)
            {
                string s = FormatStep(steps[i]);
                if (string.IsNullOrEmpty(s)) continue;
                if (count > 0) sb.Append("，");
                sb.Append(s);
                count++;
            }
            return sb.ToString();
        }

        static string FormatStep(EffectStep step)
        {
            if (step == null) return "";
            string k = step.Kind;
            if (k == EffectCatalog.ActIf)
            {
                string condText = FormatCondition(step.Condition);
                string thenText = JoinStepsInline(step.ThenSteps);
                string elseText = JoinStepsInline(step.ElseSteps);
                if (string.IsNullOrEmpty(thenText) && string.IsNullOrEmpty(elseText)) return "";
                string result = condText + "：" + (string.IsNullOrEmpty(thenText) ? "无" : thenText);
                if (!string.IsNullOrEmpty(elseText))
                {
                    result = result + "；否则" + elseText;
                }
                return result;
            }
            if (k == EffectCatalog.ActRepeat)
            {
                string times = FormatValue(step.Amount, 0);
                string body = JoinStepsInline(step.ThenSteps);
                if (string.IsNullOrEmpty(body)) return "";
                return "重复" + times + "次：" + body;
            }
            if (k == EffectCatalog.ActSpend)
            {
                string resName = EffectCatalog.SpendResourceDisplay(step.SpendResource, step.BuffId);
                string costText;
                if (step.SpendMode == EffectCatalog.SpendUpTo)
                {
                    int want = step.Amount != null ? step.Amount.Base : 0;
                    costText = (want <= 0 && (step.Amount == null || !step.Amount.HasScaling))
                        ? ("消耗全部" + resName)
                        : ("最多消耗" + FormatValue(step.Amount, 0) + "点" + resName);
                }
                else
                {
                    costText = "消耗" + FormatValue(step.Amount, 0) + "点" + resName;
                }
                string thenText = JoinStepsInline(step.ThenSteps);
                string elseText = JoinStepsInline(step.ElseSteps);
                string res = costText;
                if (!string.IsNullOrEmpty(thenText)) res = res + "：" + thenText;
                if (!string.IsNullOrEmpty(elseText)) res = res + "；否则" + elseText;
                return res;
            }
            if (k == EffectCatalog.ActEnchantNext)
            {
                string body = JoinStepsInline(step.ThenSteps);
                if (string.IsNullOrEmpty(body)) return "";
                string countPrefix = step.Count > 1 ? ("下" + N(step.Count) + "张") : "下一张";
                string targetCard = string.IsNullOrEmpty(step.FilterName) ? "牌" : ("「" + step.FilterName + "」");
                return countPrefix + targetCard + "附加：" + body;
            }

            string val = FormatValue(step.Amount, step.RandomMax);
            string targetPrefix = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "";

            if (k == EffectCatalog.ActAttack)
            {
                var tags = new StringBuilder();
                if (step.IgnoreDef) tags.Append("（[无视防御]）");
                if (step.QiShiMult > 1) tags.Append("（" + N(step.QiShiMult) + "倍[气势]）");
                if (step.JianYiMult > 1) tags.Append("（" + N(step.JianYiMult) + "倍[剑意]）");

                bool hasDynamicCount = step.CountExpr != null && step.CountExpr.HasScaling;
                int baseAmt = step.Amount != null ? step.Amount.Base : 0;
                bool isSimpleFixedVal = (step.Amount == null || !step.Amount.HasScaling) && !(step.RandomMax > baseAmt);

                if (!hasDynamicCount && step.Count > 1 && isSimpleFixedVal)
                {
                    // 对齐官方「5×2攻」格式：DiyRichText v0.4.3 仅染攻击力、段数保持黑字
                    return val + "×" + N(step.Count) + "攻" + tags.ToString();
                }

                string countStr = "";
                if (hasDynamicCount)
                {
                    countStr = "×" + FormatValue(step.CountExpr, 0);
                }
                else if (step.Count > 1)
                {
                    countStr = "×" + N(step.Count);
                }
                return val + "攻" + countStr + tags.ToString();
            }
            if (k == EffectCatalog.ActDef)
            {
                return targetPrefix + "防+" + val;
            }
            if (k == EffectCatalog.ActAnima)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                {
                    return targetPrefix + "消耗" + N(-step.Amount.Base) + "点[灵气]";
                }
                return targetPrefix + "灵气+" + val;
            }
            if (k == EffectCatalog.ActHeal)
            {
                return targetPrefix + "恢复" + val + "点生命";
            }
            if (k == EffectCatalog.ActDirectDamage)
            {
                string who = step.Target == EffectCatalog.TargetSelf ? "自身" : "敌方";
                return who + "失去" + val + "点生命";
            }
            if (k == EffectCatalog.ActMaxHp)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                {
                    return targetPrefix + "生命上限-" + N(-step.Amount.Base);
                }
                return targetPrefix + "生命上限+" + val;
            }
            if (k == EffectCatalog.ActTiPo)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                {
                    return targetPrefix + "体魄-" + N(-step.Amount.Base);
                }
                return targetPrefix + "体魄+" + val;
            }
            if (k == EffectCatalog.ActMaxTiPo)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                {
                    return targetPrefix + "体魄上限-" + N(-step.Amount.Base);
                }
                return targetPrefix + "体魄上限+" + val;
            }
            if (k == EffectCatalog.ActBuff)
            {
                string buffName = "[" + EffectCatalog.GetBuffDisplayName(step.BuffId) + "]";
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                {
                    return targetPrefix + "减少" + N(-step.Amount.Base) + "层" + buffName;
                }
                if (step.Target == EffectCatalog.TargetEnemy)
                {
                    return "施加" + val + "层" + buffName;
                }
                return "获得" + val + "层" + buffName;
            }
            if (k == EffectCatalog.ActRemoveBuff)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                return "移除" + who + "[" + EffectCatalog.GetBuffDisplayName(step.BuffId) + "]";
            }
            if (k == EffectCatalog.ActCleanseDebuff)
            {
                int amt = step.Amount != null ? step.Amount.Base : 0;
                if (amt <= 0) return targetPrefix + "清除所有负面状态";
                return targetPrefix + "清除" + val + "层负面状态";
            }
            if (k == EffectCatalog.ActHalveDebuffs)
            {
                string baseLine = targetPrefix + "所有[负面状态]减半";
                string follow = JoinStepsInline(step.ThenSteps);
                return string.IsNullOrEmpty(follow) ? baseLine : (baseLine + "，" + follow);
            }
            if (k == EffectCatalog.ActGrowth)
            {
                return "[成长]+" + val;
            }
            if (k == EffectCatalog.ActActionAgain)
            {
                return "[再次行动]";
            }
            if (k == EffectCatalog.ActAddXingWei)
            {
                return "当前格变为[星位]";
            }
            if (k == EffectCatalog.ActUpgradeDeckCard)
            {
                return "本场临时升级" + val + "张牌";
            }
            return "";
        }

        static string FormatValue(ValueExpr expr, int randomMax)
        {
            if (expr == null) return "0";
            string baseText = N(expr.Base);
            if (randomMax > expr.Base && !expr.HasScaling)
            {
                return baseText + "~" + N(randomMax);
            }
            if (!expr.HasScaling) return baseText;

            string src = EffectCatalog.ScaleSourceDisplay(expr.ScaleSource, expr.ScaleBuffId);
            string consume = expr.ConsumeSource ? "消耗全部" + src + "，" : "";
            string unit = expr.ScaleDenominator > 1
                ? ("每" + N(expr.ScaleDenominator) + "点" + src)
                : ("每点" + src);
            string coef = expr.ScaleNumerator >= 0 ? ("+" + N(expr.ScaleNumerator)) : N(expr.ScaleNumerator);
            string cap = expr.ScaleCap > 0 ? ("（上限" + N(expr.ScaleCap) + "）") : "";
            if (expr.Base == 0)
            {
                return "(" + consume + unit + coef + cap + ")";
            }
            return baseText + "(" + consume + unit + coef + cap + ")";
        }

        static string FormatCondition(ConditionSpec cond)
        {
            if (cond == null) return "总是";
            string notPrefix = cond.Negate ? "未满足" : "";
            string k = cond.Kind;
            if (k == EffectCatalog.CondLianYun) return cond.Negate ? "未[连云]" : "[连云]";
            if (k == EffectCatalog.CondHouZhao) return cond.Negate ? "非[后招]" : "[后招]";
            if (k == EffectCatalog.CondXingWei) return cond.Negate ? "非[星位]" : "[星位]";
            if (k == EffectCatalog.CondWounded) return cond.Negate ? "未[击伤]" : "[击伤]";
            if (k == EffectCatalog.CondLastDeltaCmp)
            {
                return notPrefix + "若消耗/减少层数" + cond.Op + N(cond.Threshold);
            }
            if (k == EffectCatalog.CondWuXingActive)
            {
                string elem = cond.BuffId > 0 ? EffectCatalog.GetBuffDisplayName(cond.BuffId) : "任意五行";
                return (cond.Negate ? "未" : "若已") + "[" + elem + "]";
            }
            if (k == EffectCatalog.CondSelfBuffCmp)
            {
                return notPrefix + "若自身[" + EffectCatalog.GetBuffDisplayName(cond.BuffId) + "]" + cond.Op + N(cond.Threshold);
            }
            if (k == EffectCatalog.CondEnemyBuffCmp)
            {
                return notPrefix + "若敌方[" + EffectCatalog.GetBuffDisplayName(cond.BuffId) + "]" + cond.Op + N(cond.Threshold);
            }
            if (k == EffectCatalog.CondSelfStatCmp)
            {
                string unit = cond.Stat == EffectCatalog.StatHpPct ? "%" : "";
                return notPrefix + "若自身" + EffectCatalog.StatDisplay(cond.Stat) + cond.Op + N(cond.Threshold) + unit;
            }
            if (k == EffectCatalog.CondEnemyStatCmp)
            {
                string unit = cond.Stat == EffectCatalog.StatHpPct ? "%" : "";
                return notPrefix + "若敌方" + EffectCatalog.StatDisplay(cond.Stat) + cond.Op + N(cond.Threshold) + unit;
            }
            if (k == EffectCatalog.CondGuaChance)
            {
                return (cond.Negate ? "若未触发" : "若") + N(cond.Threshold) + "%概率";
            }
            return "总是";
        }

        static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }
    }
}
