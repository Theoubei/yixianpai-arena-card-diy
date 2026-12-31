using System;
using System.Globalization;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 零正则、零反射、100% ILRuntime 安全的递归下降算术公式求值器：
    ///   - 支持 + - * / % 、一元正负、任意层括号 (...)；
    ///   - 支持函数：min(a,b)、max(a,b)、abs(a)、floor(a)、ceil(a)、self_buff(id)、enemy_buff(id)；
    ///   - 支持全部内置变量（单一负面、所有负面总层数、负面种类数、双方负面、生命/上限/防御/灵气/体魄/格号/回合/成长/粽子等）。
    /// </summary>
    public static class FormulaEvaluator
    {
        struct Parser
        {
            public string Text;
            public int Pos;
            public IBattleEffectState State;
            public int Depth;
            public bool Failed;
        }

        const int MaxParseDepth = 24;

        public static bool TryEvaluate(string expr, IBattleEffectState state, out int result)
        {
            result = 0;
            if (string.IsNullOrEmpty(expr)) return false;

            var p = new Parser();
            p.Text = expr;
            p.Pos = 0;
            p.State = state;
            p.Depth = 0;
            p.Failed = false;

            double val = ParseAddSub(ref p);
            SkipSpaces(ref p);
            if (p.Failed || p.Pos < p.Text.Length || double.IsNaN(val) || double.IsInfinity(val))
            {
                return false;
            }

            double floored = Math.Floor(val + 1e-9);
            if (floored > int.MaxValue) result = int.MaxValue;
            else if (floored < int.MinValue) result = int.MinValue;
            else result = (int)floored;
            return true;
        }

        static double ParseAddSub(ref Parser p)
        {
            double lhs = ParseMulDiv(ref p);
            while (!p.Failed)
            {
                SkipSpaces(ref p);
                if (p.Pos >= p.Text.Length) break;
                char c = p.Text[p.Pos];
                if (c == '+')
                {
                    p.Pos++;
                    lhs += ParseMulDiv(ref p);
                }
                else if (c == '-')
                {
                    p.Pos++;
                    lhs -= ParseMulDiv(ref p);
                }
                else
                {
                    break;
                }
            }
            return lhs;
        }

        static double ParseMulDiv(ref Parser p)
        {
            double lhs = ParseUnary(ref p);
            while (!p.Failed)
            {
                SkipSpaces(ref p);
                if (p.Pos >= p.Text.Length) break;
                char c = p.Text[p.Pos];
                if (c == '*')
                {
                    p.Pos++;
                    lhs *= ParseUnary(ref p);
                }
                else if (c == '/')
                {
                    p.Pos++;
                    double rhs = ParseUnary(ref p);
                    if (Math.Abs(rhs) < 1e-9) lhs = 0.0;
                    else lhs /= rhs;
                }
                else if (c == '%')
                {
                    p.Pos++;
                    double rhs = ParseUnary(ref p);
                    if (Math.Abs(rhs) < 1e-9) lhs = 0.0;
                    else lhs %= rhs;
                }
                else
                {
                    break;
                }
            }
            return lhs;
        }

        static double ParseUnary(ref Parser p)
        {
            SkipSpaces(ref p);
            if (p.Failed || p.Pos >= p.Text.Length)
            {
                p.Failed = true;
                return 0.0;
            }
            if (p.Depth >= MaxParseDepth)
            {
                p.Failed = true;
                return 0.0;
            }
            char c = p.Text[p.Pos];
            if (c == '+')
            {
                p.Pos++;
                p.Depth++;
                double v = ParseUnary(ref p);
                p.Depth--;
                return v;
            }
            if (c == '-')
            {
                p.Pos++;
                p.Depth++;
                double v = -ParseUnary(ref p);
                p.Depth--;
                return v;
            }
            return ParsePrimary(ref p);
        }

        static double ParsePrimary(ref Parser p)
        {
            SkipSpaces(ref p);
            if (p.Failed || p.Pos >= p.Text.Length)
            {
                p.Failed = true;
                return 0.0;
            }

            char c = p.Text[p.Pos];
            if (c == '(')
            {
                p.Pos++;
                p.Depth++;
                double inner = ParseAddSub(ref p);
                p.Depth--;
                SkipSpaces(ref p);
                if (p.Pos >= p.Text.Length || p.Text[p.Pos] != ')')
                {
                    p.Failed = true;
                    return 0.0;
                }
                p.Pos++;
                return inner;
            }

            if ((c >= '0' && c <= '9') || c == '.')
            {
                int start = p.Pos;
                bool seenDot = false;
                while (p.Pos < p.Text.Length)
                {
                    char ch = p.Text[p.Pos];
                    if (ch >= '0' && ch <= '9')
                    {
                        p.Pos++;
                    }
                    else if (ch == '.' && !seenDot)
                    {
                        seenDot = true;
                        p.Pos++;
                    }
                    else
                    {
                        break;
                    }
                }
                string numStr = p.Text.Substring(start, p.Pos - start);
                double parsed;
                if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    p.Failed = true;
                    return 0.0;
                }
                return parsed;
            }

            if (IsIdentStart(c))
            {
                int start = p.Pos;
                while (p.Pos < p.Text.Length && IsIdentChar(p.Text[p.Pos])) p.Pos++;
                string ident = p.Text.Substring(start, p.Pos - start).ToLowerInvariant();
                SkipSpaces(ref p);

                if (p.Pos < p.Text.Length && p.Text[p.Pos] == '(')
                {
                    return ParseFunctionCall(ref p, ident);
                }

                return ResolveVariable(ident, p.State);
            }

            p.Failed = true;
            return 0.0;
        }

        static double ParseFunctionCall(ref Parser p, string fn)
        {
            p.Pos++; // '('
            p.Depth++;
            double arg1 = ParseAddSub(ref p);
            SkipSpaces(ref p);
            double arg2 = 0.0;
            bool hasArg2 = false;
            if (!p.Failed && p.Pos < p.Text.Length && p.Text[p.Pos] == ',')
            {
                p.Pos++;
                arg2 = ParseAddSub(ref p);
                hasArg2 = true;
                SkipSpaces(ref p);
            }
            p.Depth--;

            if (p.Failed || p.Pos >= p.Text.Length || p.Text[p.Pos] != ')')
            {
                p.Failed = true;
                return 0.0;
            }
            p.Pos++;

            if (fn == "min" && hasArg2) return arg1 < arg2 ? arg1 : arg2;
            if (fn == "max" && hasArg2) return arg1 > arg2 ? arg1 : arg2;
            if (fn == "abs") return Math.Abs(arg1);
            if (fn == "floor") return Math.Floor(arg1);
            if (fn == "ceil") return Math.Ceiling(arg1);
            if (fn == "self_buff" || fn == "sb")
            {
                return p.State != null ? p.State.GetBuff(false, (int)Math.Round(arg1)) : 0;
            }
            if (fn == "enemy_buff" || fn == "eb")
            {
                return p.State != null ? p.State.GetBuff(true, (int)Math.Round(arg1)) : 0;
            }

            p.Failed = true;
            return 0.0;
        }

        static double ResolveVariable(string name, IBattleEffectState s)
        {
            if (s == null) return 0.0;
            // 单一负面快捷别名
            if (name == "self_neishang") return s.GetBuff(false, EffectCatalog.BuffNeiShang);
            if (name == "enemy_neishang") return s.GetBuff(true, EffectCatalog.BuffNeiShang);
            if (name == "self_xuruo") return s.GetBuff(false, EffectCatalog.BuffXuRuo);
            if (name == "enemy_xuruo") return s.GetBuff(true, EffectCatalog.BuffXuRuo);
            if (name == "self_pozhan") return s.GetBuff(false, EffectCatalog.BuffPoZhan);
            if (name == "enemy_pozhan") return s.GetBuff(true, EffectCatalog.BuffPoZhan);
            if (name == "self_jiangong") return s.GetBuff(false, EffectCatalog.BuffJianGong);
            if (name == "enemy_jiangong") return s.GetBuff(true, EffectCatalog.BuffJianGong);
            if (name == "self_kunfu") return s.GetBuff(false, EffectCatalog.BuffKunFu);
            if (name == "enemy_kunfu") return s.GetBuff(true, EffectCatalog.BuffKunFu);
            if (name == "self_waishang") return s.GetBuff(false, EffectCatalog.BuffWaiShang);
            if (name == "enemy_waishang") return s.GetBuff(true, EffectCatalog.BuffWaiShang);

            // 全部负面计数
            if (name == "self_debuff" || name == "self_debuff_count") return s.GetDebuffCount(false);
            if (name == "enemy_debuff" || name == "enemy_debuff_count") return s.GetDebuffCount(true);
            if (name == "self_debuff_types") return s.GetDebuffTypeCount(false);
            if (name == "enemy_debuff_types") return s.GetDebuffTypeCount(true);
            if (name == "both_debuff" || name == "both_debuff_count") return s.GetDebuffCount(false) + s.GetDebuffCount(true);

            // 常用正面状态快捷变量
            if (name == "self_jianyi" || name == "jianyi") return s.GetBuff(false, EffectCatalog.BuffJianYi);
            if (name == "self_jiagong" || name == "jiagong") return s.GetBuff(false, EffectCatalog.BuffJiaGong);
            if (name == "self_guaxiang" || name == "guaxiang") return s.GetBuff(false, EffectCatalog.BuffGuaXiang);
            if (name == "self_xingli" || name == "xingli") return s.GetBuff(false, EffectCatalog.BuffXingLi);
            if (name == "self_qishi" || name == "qishi") return s.GetBuff(false, EffectCatalog.BuffQiShi);
            if (name == "self_muci" || name == "muci") return s.GetBuff(false, EffectCatalog.BuffMuCi);
            if (name == "self_yunhai" || name == "yunhai") return s.GetBuff(false, EffectCatalog.BuffYunHai);
            if (name == "self_shuishi" || name == "shuishi") return s.GetBuff(false, EffectCatalog.BuffShuiShi);
            if (name == "self_shenfa" || name == "shenfa") return s.GetBuff(false, EffectCatalog.BuffShenFa);
            if (name == "self_lianyun" || name == "lianyun") return s.GetBuff(false, EffectCatalog.BuffLianYun);
            if (name == "self_jiaotu" || name == "jiaotu") return s.GetBuff(false, EffectCatalog.BuffJiaoTu);
            if (name == "add_hp_count") return s.GetBuff(false, EffectCatalog.BuffAddHpCount);
            if (name == "turn_def_lost") return s.GetBuff(false, EffectCatalog.BuffBenHuiHeShiQuFangJiShu);
            if (name == "gained_shenfa") return s.GetBuff(false, EffectCatalog.BuffJiLuJiaGuoDeShenFa);
            if (name == "self_zongzi") return s.GetZongZiCount(false);
            if (name == "enemy_zongzi") return s.GetZongZiCount(true);

            // 属性与战斗上下文变量
            if (name == "self_hp" || name == "hp") return s.GetHp(false);
            if (name == "enemy_hp") return s.GetHp(true);
            if (name == "self_max_hp" || name == "max_hp") return s.GetMaxHp(false);
            if (name == "enemy_max_hp") return s.GetMaxHp(true);
            if (name == "self_lost_hp") return Math.Max(0, s.GetMaxHp(false) - s.GetHp(false));
            if (name == "enemy_lost_hp") return Math.Max(0, s.GetMaxHp(true) - s.GetHp(true));
            if (name == "self_def" || name == "def") return s.GetDef(false);
            if (name == "enemy_def") return s.GetDef(true);
            if (name == "self_anima" || name == "anima" || name == "qi") return s.GetAnima(false);
            if (name == "enemy_anima") return s.GetAnima(true);
            if (name == "self_tipo" || name == "tipo") return s.GetTiPo(false);
            if (name == "self_tipo_max") return s.GetTiPoMax(false);
            if (name == "enemy_tipo") return s.GetTiPo(true);
            if (name == "wuxing") return s.GetWuXingActiveCount();
            if (name == "slot" || name == "slot_index") return s.GetSlotIndex();
            if (name == "turn" || name == "turn_number") return s.GetTurnNumber();
            if (name == "last_delta" || name == "delta") return s.GetLastDelta();
            if (name == "growth") return s.GetGrowthValue();
            if (name == "play_count") return s.GetPlayCount();
            if (name == "played_cards") return s.GetKeywordPlayedCount(false, "");
            if (name == "enemy_played_cards") return s.GetKeywordPlayedCount(true, "");
            if (name == "kuangjian" || name == "played_kuangjian") return s.GetKeywordPlayedCount(false, "狂剑");
            if (name == "played_yunjian") return s.GetKeywordPlayedCount(false, "云剑");
            if (name == "played_bengquan") return s.GetKeywordPlayedCount(false, "崩拳");
            if (name == "played_lingjian") return s.GetKeywordPlayedCount(false, "灵剑");
            if (name == "unique_lingjian") return s.GetUniqueKeywordPlayedCount(false, "灵剑");
            if (name == "last_card_attacked") return s.GetLastPlayedCardAttacked(false);
            if (name == "enemy_last_card_attacked") return s.GetLastPlayedCardAttacked(true);
            if (name == "recent_unattacked_2") return s.GetRecentUnattackedCount(false, 2);
            if (name == "turn_attacks") return s.GetTurnAttackCount(false);
            if (name == "enemy_turn_attacks") return s.GetTurnAttackCount(true);
            if (name == "turn_plays") return s.GetTurnPlayCount(false);
            if (name == "enemy_turn_plays") return s.GetTurnPlayCount(true);
            if (name == "prev_turn_def_gained") return s.GetPrevTurnDefGained(false);
            if (name == "enchant_gap") return s.GetEnchantGap();
            if (name == "deck_cards") return s.GetDeckKeywordCount(false, "");
            return 0.0;
        }

        static void SkipSpaces(ref Parser p)
        {
            while (p.Pos < p.Text.Length)
            {
                char c = p.Text[p.Pos];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') p.Pos++;
                else break;
            }
        }

        static bool IsIdentStart(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
        }

        static bool IsIdentChar(char c)
        {
            return IsIdentStart(c) || (c >= '0' && c <= '9');
        }
    }
}
