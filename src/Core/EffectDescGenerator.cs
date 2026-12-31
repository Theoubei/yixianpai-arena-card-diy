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
            if (plan.ExhaustUses == 1) lines.Add("[耗尽]");
            else if (plan.ExhaustUses > 1) lines.Add("[耗尽]（可用" + N(plan.ExhaustUses) + "次）");
            if (plan.ChargeQi > 0) lines.Add("[蓄灵]+" + N(plan.ChargeQi));
            if (plan.IsPassiveCard) lines.Add("[被动]");

            if (plan.OnOpening.Count > 0)
            {
                string openText = JoinStepsInline(plan.OnOpening);
                if (!string.IsNullOrEmpty(openText)) lines.Add("[开局]：" + openText);
            }
            if (plan.OnRefine.Count > 0)
            {
                string refText = JoinStepsInline(plan.OnRefine);
                if (!string.IsNullOrEmpty(refText)) lines.Add("[炼化]本场对局开始时：" + refText);
            }

            for (int i = 0; i < plan.CostWaives.Count; i++)
            {
                string cw = FormatCostWaive(plan.CostWaives[i]);
                if (!string.IsNullOrEmpty(cw)) lines.Add(cw);
            }

            for (int i = 0; i < plan.OnPlay.Count; i++)
            {
                string line = FormatStep(plan.OnPlay[i]);
                if (!string.IsNullOrEmpty(line)) lines.Add(line);
            }

            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                string trig = FormatTrigger(plan.Triggers[i], plan.IsPassiveCard);
                if (!string.IsNullOrEmpty(trig)) lines.Add(trig);
            }

            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                string mod = FormatModifier(plan.Modifiers[i], plan.IsPassiveCard);
                if (!string.IsNullOrEmpty(mod)) lines.Add(mod);
            }

            for (int i = 0; i < plan.Replaces.Count; i++)
            {
                string rep = FormatReplace(plan.Replaces[i], plan.IsPassiveCard);
                if (!string.IsNullOrEmpty(rep)) lines.Add(rep);
            }

            for (int i = 0; i < plan.Potencies.Count; i++)
            {
                string pot = FormatPotency(plan.Potencies[i], plan.IsPassiveCard);
                if (!string.IsNullOrEmpty(pot)) lines.Add(pot);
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

        static string FormatCostWaive(CostWaiveRule rule)
        {
            if (rule == null) return "";
            string cond = FormatCondition(rule.Condition);
            string target = EffectCatalog.WaiveTargetDisplay(rule.WaiveTarget);
            if (rule.ReduceAmount != null && (rule.ReduceAmount.HasScaling || rule.ReduceAmount.Base > 0))
            {
                return cond + "时此牌少耗" + FormatValue(rule.ReduceAmount, 0) + target;
            }
            return cond + "时此牌不消耗" + target;
        }

        static string FormatTrigger(TriggerHook hook, bool cardPassive)
        {
            if (hook == null || hook.Steps.Count == 0) return "";
            string body = JoinStepsInline(hook.Steps);
            if (string.IsNullOrEmpty(body)) return "";
            string prefix = (hook.PassiveInDeck && !cardPassive ? "[被动]" : "") + EffectCatalog.TimingDisplay(hook.Timing, hook.FilterName);
            if (hook.Timing == EffectCatalog.TrigOnDefLoss && hook.Threshold > 1)
                prefix = (hook.PassiveInDeck && !cardPassive ? "[被动]" : "") + "每失去" + N(hook.Threshold) + "防时";
            if (hook.MaxTriggers > 0)
            {
                prefix = prefix + "（最多" + N(hook.MaxTriggers) + "次）";
            }
            string dur = hook.DurationTurns > 0 ? ("，持续" + N(hook.DurationTurns) + "回合") : "";
            return prefix + "：" + body + dur;
        }

        static string FormatModifier(StatModifierHook mod, bool cardPassive)
        {
            if (mod == null) return "";
            string target = EffectCatalog.ModifierTargetDisplay(mod.TargetKind, mod.BuffId);
            string cap = mod.MaxTriggers > 0 ? ("（最多" + N(mod.MaxTriggers) + "次）") : "";
            string pre = (mod.PassiveInDeck && !cardPassive) ? "[被动]" : "";
            string filterTag = string.IsNullOrEmpty(mod.FilterName) ? "" : ("使用「" + mod.FilterName + "」牌时");
            string sign = mod.Bonus >= 0 ? ("多加" + N(mod.Bonus)) : ("少加" + N(-mod.Bonus));
            return pre + filterTag + "每次增加" + target + "时" + sign + "点" + cap;
        }

        static string FormatReplace(EffectReplaceRule rep, bool cardPassive)
        {
            if (rep == null || rep.Steps.Count == 0) return "";
            string body = JoinStepsInline(rep.Steps);
            if (string.IsNullOrEmpty(body)) return "";
            string pre = (rep.PassiveInDeck && !cardPassive) ? "[被动]" : "";
            string src = EffectCatalog.ReplaceSourceDisplay(rep.SourceKind, rep.SourceBuffId, rep.FilterName);
            string verb = rep.Mode == EffectCatalog.RepModeConvertExtra ? "时额外触发：" : "替换为：";
            string cap = rep.MaxTriggers > 0 ? ("（最多" + N(rep.MaxTriggers) + "次）") : "";
            return pre + "每次" + src + verb + body + cap;
        }

        static string FormatPotency(DebuffPotencyRule pot, bool cardPassive)
        {
            if (pot == null || pot.DeltaPct == 0) return "";
            string pre = (pot.PassiveInDeck && !cardPassive) ? "[被动]" : "";
            string who = pot.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
            string kind = EffectCatalog.PotencyDisplay(pot.DebuffKind);
            string dir = pot.DeltaPct > 0 ? ("提升" + N(pot.DeltaPct) + "%") : ("降低" + N(-pot.DeltaPct) + "%");
            return pre + who + kind + "效果" + dir;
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
                if (step.UseWaiveCondition && step.Condition != null)
                {
                    costText = costText + "（" + FormatCondition(step.Condition) + "时不消耗）";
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
            if (k == EffectCatalog.ActEnchantNextAttack)
            {
                var parts = new List<string>();
                if (step.Amount != null && (step.Amount.Base != 0 || step.Amount.HasScaling))
                {
                    parts.Add("伤害+" + FormatValue(step.Amount, 0));
                }
                if (step.IgnoreDef) parts.Add("[无视防御]");
                if (step.QiShiMult > 1) parts.Add(N(step.QiShiMult) + "倍[气势]");
                if (step.JianYiMult > 1) parts.Add(N(step.JianYiMult) + "倍[剑意]");
                string body = JoinStepsInline(step.ThenSteps);
                if (!string.IsNullOrEmpty(body)) parts.Add(body);
                if (parts.Count == 0) return "";
                string prefix = step.Count > 1 ? ("下" + N(step.Count) + "次攻击附带：") : "下一次攻击附带：";
                return prefix + string.Join("，", parts.ToArray());
            }

            if (k == EffectCatalog.ActCardAtkMod)
            {
                string vMod = FormatValue(step.Amount, 0);
                if (step.Scope == EffectCatalog.AtkModConvertHpMax)
                    return "每" + N(step.Count) + "攻改为减对方" + vMod + "生命及上限";
                return "本牌多" + vMod + "攻";
            }
            if (k == EffectCatalog.ActStatAlias)
            {
                string src = EffectCatalog.SpendResourceDisplay(step.SpendResource, 0);
                string dst = EffectCatalog.GetBuffDisplayName(step.BuffId);
                string dur = step.DurationTurns > 0 ? ("，持续" + N(step.DurationTurns) + "回合") : "";
                return src + "视为[" + dst + "]" + dur;
            }
            if (k == EffectCatalog.ActCostSub)
            {
                string cardTag = string.IsNullOrEmpty(step.FilterName) ? "牌" : ("「" + step.FilterName + "」牌");
                string res = EffectCatalog.SpendResourceDisplay(step.SpendResource, step.BuffId);
                string dur = step.DurationTurns > 0 ? ("，持续" + N(step.DurationTurns) + "回合") : "";
                return cardTag + "耗灵气时改为消耗" + FormatValue(step.Amount, 0) + "层" + res + dur;
            }
            if (k == EffectCatalog.ActAddTrigger)
            {
                string body = JoinStepsInline(step.ThenSteps);
                if (string.IsNullOrEmpty(body)) return "";
                string head = step.Timing == EffectCatalog.TrigOnDefLoss
                    ? ("每失去" + FormatValue(step.Amount, 0) + "防就")
                    : (EffectCatalog.TimingDisplay(step.Timing, step.FilterName) + "：");
                string cap = step.MaxTriggers > 0 ? ("（最多" + N(step.MaxTriggers) + "次）") : "";
                string dur = step.DurationTurns > 0 ? ("，持续" + N(step.DurationTurns) + "回合") : "";
                return head + body + cap + dur;
            }
            if (k == EffectCatalog.ActDamageReduce)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "";
                return who + "下" + N(step.Count) + "次受到的攻击或伤害减" + FormatValue(step.Amount, 0) + "（最低为1）";
            }
            if (k == EffectCatalog.ActActivateNextWuXing)
            {
                return "激活后1格牌的五行";
            }
            if (k == EffectCatalog.ActActivateUnattackedWuXing)
            {
                return "激活本场未攻击牌所属五行（每种限1次）";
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
                    return val + "×" + N(step.Count) + "攻" + tags.ToString();
                }

                string countStr = "";
                if (hasDynamicCount) countStr = "×" + FormatValue(step.CountExpr, 0);
                else if (step.Count > 1) countStr = "×" + N(step.Count);
                return val + "攻" + countStr + tags.ToString();
            }
            if (k == EffectCatalog.ActDef) return targetPrefix + "防+" + val;
            if (k == EffectCatalog.ActAnima)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return targetPrefix + "消耗" + N(-step.Amount.Base) + "点[灵气]";
                return targetPrefix + "灵气+" + val;
            }
            if (k == EffectCatalog.ActHeal) return targetPrefix + "恢复" + val + "点生命";
            if (k == EffectCatalog.ActDirectDamage)
            {
                if (step.Scope == EffectCatalog.DmgModeHitDef)
                    return (step.Target == EffectCatalog.TargetSelf ? "对自身" : "") + "造成" + val + "伤害";
                string who = step.Target == EffectCatalog.TargetSelf ? "自身" : "敌方";
                return who + "失去" + val + "点生命";
            }
            if (k == EffectCatalog.ActLoseHpMaxHp)
            {
                string who = step.Target == EffectCatalog.TargetSelf ? "自身" : "对方";
                return "减" + who + val + "生命及上限";
            }
            if (k == EffectCatalog.ActMaxHp)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return targetPrefix + "生命上限-" + N(-step.Amount.Base);
                return targetPrefix + "生命上限+" + val;
            }
            if (k == EffectCatalog.ActTiPo)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return targetPrefix + "体魄-" + N(-step.Amount.Base);
                return targetPrefix + "体魄+" + val;
            }
            if (k == EffectCatalog.ActMaxTiPo)
            {
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return targetPrefix + "体魄上限-" + N(-step.Amount.Base);
                return targetPrefix + "体魄上限+" + val;
            }
            if (k == EffectCatalog.ActBuff)
            {
                string buffName = "[" + EffectCatalog.GetBuffDisplayName(step.BuffId) + "]";
                if (step.RaiseTo) return targetPrefix + "加至" + val + "层" + buffName;
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return targetPrefix + "减少" + N(-step.Amount.Base) + "层" + buffName;
                if (step.Target == EffectCatalog.TargetEnemy)
                    return "施加" + val + "层" + buffName;
                return "获得" + val + "层" + buffName;
            }
            if (k == EffectCatalog.ActRemoveBuff)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                return "移除" + who + "[" + EffectCatalog.GetBuffDisplayName(step.BuffId) + "]";
            }
            if (k == EffectCatalog.ActTransferBuff)
            {
                string dir = step.Target == EffectCatalog.TargetEnemy ? "转移给敌方" : "夺取敌方给自身";
                if (step.TransferMode == EffectCatalog.TransferAllDebuffs)
                    return "将全部[负面状态]" + dir;
                if (step.TransferMode == EffectCatalog.TransferOneDebuff)
                    return "将" + val + "层[负面状态]" + dir;
                string bName = "[" + EffectCatalog.GetBuffDisplayName(step.BuffId) + "]";
                int amt = step.Amount != null ? step.Amount.Base : 0;
                if (amt <= 0 && (step.Amount == null || !step.Amount.HasScaling))
                    return "将全部" + bName + dir;
                return "将" + val + "层" + bName + dir;
            }
            if (k == EffectCatalog.ActCleanseDebuff)
            {
                int amt = step.Amount != null ? step.Amount.Base : 0;
                if (amt <= 0 && (step.Amount == null || !step.Amount.HasScaling))
                    return targetPrefix + "清除所有负面状态";
                return targetPrefix + "清除" + val + "层负面状态";
            }
            if (k == EffectCatalog.ActHalveDebuffs)
            {
                string baseLine = targetPrefix + "所有[负面状态]减半";
                string follow = JoinStepsInline(step.ThenSteps);
                return string.IsNullOrEmpty(follow) ? baseLine : (baseLine + "，" + follow);
            }
            if (k == EffectCatalog.ActGrowth) return "[成长]+" + val;
            if (k == EffectCatalog.ActActionAgain) return "[再次行动]";
            if (k == EffectCatalog.ActActionAgainCap)
            {
                string scope = step.Scope == EffectCatalog.ScopeTurn ? "本回合" : "本场每回合";
                return targetPrefix + scope + "[再次行动]次数上限+" + val;
            }
            if (k == EffectCatalog.ActSkipTurn)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                return "令" + who + "[无法行动]" + val + "回合";
            }
            if (k == EffectCatalog.ActSkipNextCard)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                return "跳过" + who + "下" + val + "张牌";
            }
            if (k == EffectCatalog.ActJumpSlot)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "令敌方" : "";
                if (step.JumpMode == EffectCatalog.JumpPrev) return who + "跳回上" + val + "张牌";
                if (step.JumpMode == EffectCatalog.JumpNext) return who + "跳过下" + val + "张牌";
                if (step.JumpMode == EffectCatalog.JumpKeyword)
                    return who + "跳至下张" + (string.IsNullOrEmpty(step.FilterName) ? "牌" : ("「" + step.FilterName + "」牌"));
                return who + "跳至第" + val + "张牌";
            }
            if (k == EffectCatalog.ActReverseOrder)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                return "反转" + who + "出牌顺序";
            }
            if (k == EffectCatalog.ActSwapCards)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                if (step.SwapMode == EffectCatalog.SwapPrev) return "交换" + who + "当前格与上一格牌位";
                if (step.SwapMode == EffectCatalog.SwapFirstLast) return "交换" + who + "首尾两格牌位";
                if (step.SwapMode == EffectCatalog.SwapCustom) return "交换" + who + "第" + N(step.GridA) + "与第" + N(step.GridB) + "格牌位";
                return "交换" + who + "当前格与下一格牌位";
            }
            if (k == EffectCatalog.ActDebuffPotency)
            {
                string who = step.Target == EffectCatalog.TargetEnemy ? "敌方" : "自身";
                string pName = EffectCatalog.PotencyDisplay(step.PotencyTarget);
                if (step.Amount != null && !step.Amount.HasScaling && step.Amount.Base < 0)
                    return who + pName + "效果降低" + N(-step.Amount.Base) + "%";
                return who + pName + "效果提升" + val + "%";
            }
            if (k == EffectCatalog.ActAddXingWei)
            {
                if (step.Scope == "next") return "后1格变为[星位]";
                if (step.Scope == "prev") return "前1格变为[星位]";
                return "当前格变为[星位]";
            }
            if (k == EffectCatalog.ActUpgradeDeckCard) return "本场临时升级" + val + "张牌";
            return "";
        }

        static string FormatValue(ValueExpr expr, int randomMax)
        {
            if (expr == null) return "0";
            if (expr.HasFormula)
            {
                return "(" + expr.Formula + ")";
            }
            string baseText = N(expr.Base);
            if (randomMax > expr.Base && !expr.HasScaling)
            {
                return baseText + "~" + N(randomMax);
            }
            if (!expr.HasScaling) return baseText;

            var sb = new StringBuilder();
            if (expr.Base != 0 || expr.ScaleOp == EffectCatalog.ArithMul || expr.ScaleOp == EffectCatalog.ArithDiv)
            {
                sb.Append(baseText);
            }
            if (expr.HasTerm1)
            {
                string src = EffectCatalog.ScaleSourceDisplay(expr.ScaleSource, expr.ScaleBuffId, expr.ScaleFilter);
                string consume = expr.ConsumeSource ? "消耗全部" + src + "，" : "";
                string opText = expr.ScaleOp == EffectCatalog.ArithAdd ? "+" : expr.ScaleOp;
                string term = expr.ScaleDenominator > 1
                    ? (src + "×" + N(expr.ScaleNumerator) + "÷" + N(expr.ScaleDenominator))
                    : (expr.ScaleNumerator == 1 ? src : (src + "×" + N(expr.ScaleNumerator)));
                string cap = expr.ScaleCap > 0 ? ("，上限" + N(expr.ScaleCap)) : "";
                sb.Append("(").Append(consume).Append(opText).Append(term).Append(cap).Append(")");
            }
            if (expr.HasTerm2)
            {
                string src2 = EffectCatalog.ScaleSourceDisplay(expr.ScaleSource2, expr.ScaleBuffId2, expr.ScaleFilter2);
                string opText2 = expr.ScaleOp2 == EffectCatalog.ArithAdd ? "+" : expr.ScaleOp2;
                string term2 = expr.ScaleDenominator2 > 1
                    ? (src2 + "×" + N(expr.ScaleNumerator2) + "÷" + N(expr.ScaleDenominator2))
                    : (expr.ScaleNumerator2 == 1 ? src2 : (src2 + "×" + N(expr.ScaleNumerator2)));
                sb.Append("(").Append(opText2).Append(term2).Append(")");
            }
            return sb.ToString();
        }

        static string FormatCondition(ConditionSpec cond)
        {
            if (cond == null) return "总是";
            string notPrefix = cond.Negate ? "未满足" : "";
            string k = cond.Kind;
            if (k == EffectCatalog.CondLianYun) return cond.Negate ? "未[连云]" : "[连云]";
            if (k == EffectCatalog.CondXianJi) return cond.Negate ? "非[先机]" : "[先机]";
            if (k == EffectCatalog.CondXianShou) return cond.Negate ? "[后手]" : "[先手]";
            if (k == EffectCatalog.CondHouZhao) return cond.Negate ? "非[后招]" : "[后招]";
            if (k == EffectCatalog.CondXingWei) return cond.Negate ? "非[星位]" : "[星位]";
            if (k == EffectCatalog.CondSlotOdd) return cond.Negate ? "偶数格" : "奇数格";
            if (k == EffectCatalog.CondSlotEven) return cond.Negate ? "奇数格" : "偶数格";
            if (k == EffectCatalog.CondSlotIndexCmp) return notPrefix + "若格号" + cond.Op + N(cond.Threshold);
            if (k == EffectCatalog.CondTurnCmp) return notPrefix + "若回合数" + cond.Op + N(cond.Threshold);
            if (k == EffectCatalog.CondNeighborName)
            {
                string dir = cond.Stat == "next" ? "下一格" : (cond.Stat == "either" ? "相邻格" : (cond.Stat == "skipped" ? "跳过的牌" : "上一格"));
                return (cond.Negate ? "若" + dir + "不含" : "若" + dir + "含") + "「" + (cond.TextArg ?? "") + "」";
            }
            if (k == EffectCatalog.CondWounded) return cond.Negate ? "未[击伤]" : "[击伤]";
            if (k == EffectCatalog.CondLastDeltaCmp)
                return notPrefix + "若消耗/变动值" + cond.Op + N(cond.Threshold);
            if (k == EffectCatalog.CondWuXingActive)
            {
                string elem = !string.IsNullOrEmpty(cond.TextArg)
                    ? cond.TextArg
                    : (cond.BuffId > 0 ? EffectCatalog.GetBuffDisplayName(cond.BuffId) : "任意五行");
                return (cond.Negate ? "未" : "若已") + "[" + elem + "]";
            }
            if (k == EffectCatalog.CondFormulaCmp)
            {
                return notPrefix + "若(" + (cond.TextArg ?? "") + ")" + cond.Op + N(cond.Threshold);
            }
            if (k == EffectCatalog.CondSelfBuffCmp)
                return notPrefix + "若自身[" + EffectCatalog.GetBuffDisplayName(cond.BuffId) + "]" + cond.Op + N(cond.Threshold);
            if (k == EffectCatalog.CondEnemyBuffCmp)
                return notPrefix + "若敌方[" + EffectCatalog.GetBuffDisplayName(cond.BuffId) + "]" + cond.Op + N(cond.Threshold);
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
                return (cond.Negate ? "若未触发" : "若") + N(cond.Threshold) + "%概率";
            return "总是";
        }

        static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }
    }
}
