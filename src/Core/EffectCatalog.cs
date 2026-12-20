using System;
using System.Globalization;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 单个原版 Buff/Debuff 的元数据（数值 ID 与游戏 Proto.BuffType 严格对齐）。
    /// </summary>
    public sealed class BuffMeta
    {
        public readonly int Id;
        public readonly string Key;
        public readonly string Name;
        public readonly string Category; // "buff" | "debuff" | "wuxing" | "sustain" | "next_card"

        public BuffMeta(int id, string key, string name, string category)
        {
            Id = id;
            Key = key;
            Name = name;
            Category = category;
        }
    }

    /// <summary>
    /// 可视化积木动作、条件、动态来源、触发时机、持续修改器与游戏原版 Buff/Debuff 元数据表。
    /// 全部使用字符串常量键（无自定义 enum.ToString），100% 规避 ILRuntime YX006/YX007/YX014 风险。
    /// </summary>
    public static class EffectCatalog
    {
        // ── 动作类型 ─────────────────────────────────────────────────────
        public const string ActAttack = "attack";
        public const string ActDef = "def";
        public const string ActAnima = "anima";
        public const string ActHeal = "heal";
        public const string ActDirectDamage = "direct_damage";
        public const string ActMaxHp = "max_hp";
        public const string ActTiPo = "tipo";
        public const string ActMaxTiPo = "max_tipo";
        public const string ActBuff = "buff";
        public const string ActRemoveBuff = "remove_buff";
        public const string ActCleanseDebuff = "cleanse_debuff";
        public const string ActHalveDebuffs = "halve_debuffs";
        public const string ActActionAgain = "action_again";
        public const string ActAddXingWei = "add_xingwei";
        public const string ActUpgradeDeckCard = "upgrade_deck_card";
        public const string ActSpend = "spend";
        public const string ActRepeat = "repeat";
        public const string ActGrowth = "growth";
        public const string ActEnchantNext = "enchant_next";
        public const string ActIf = "if";

        // ── 目标类型 ─────────────────────────────────────────────────────
        public const string TargetSelf = "self";
        public const string TargetEnemy = "enemy";

        // ── 消耗资源类型（ActSpend） ─────────────────────────────────────
        public const string ResBuff = "buff";
        public const string ResAnima = "anima";
        public const string ResTiPo = "tipo";
        public const string ResHp = "hp";
        public const string ResDef = "def";

        public const string SpendExact = "exact";
        public const string SpendUpTo = "upto";

        // ── 持续属性/Buff 增益修改器目标（StatModifierHook） ──────────────
        public const string ModTiPo = "tipo";
        public const string ModBuff = "buff";
        public const string ModDef = "def";
        public const string ModAnima = "anima";
        public const string ModMaxHp = "max_hp";

        // ── 动态缩放来源 ─────────────────────────────────────────────────
        public const string ScaleNone = "none";
        public const string ScaleSelfBuff = "self_buff";
        public const string ScaleEnemyBuff = "enemy_buff";
        public const string ScaleSelfAnima = "self_anima";
        public const string ScaleEnemyAnima = "enemy_anima";
        public const string ScaleSelfDef = "self_def";
        public const string ScaleEnemyDef = "enemy_def";
        public const string ScaleSelfHp = "self_hp";
        public const string ScaleEnemyHp = "enemy_hp";
        public const string ScaleSelfMaxHp = "self_max_hp";
        public const string ScaleEnemyMaxHp = "enemy_max_hp";
        public const string ScaleSelfLostHp = "self_lost_hp";
        public const string ScaleSelfTiPo = "self_tipo";
        public const string ScaleSelfTiPoMax = "self_tipo_max";
        public const string ScaleEnemyTiPo = "enemy_tipo";
        public const string ScaleMaxHpDiff = "max_hp_diff";
        public const string ScaleHpDiff = "hp_diff";
        public const string ScaleTiPoDiff = "tipo_diff";
        public const string ScaleSelfDebuffCount = "self_debuff_count";
        public const string ScaleEnemyDebuffCount = "enemy_debuff_count";
        public const string ScaleWuXingActiveCount = "wuxing_active_count";
        public const string ScaleLastDelta = "last_delta";
        public const string ScaleGrowth = "growth";
        public const string ScalePlayCount = "play_count";

        // ── 条件类型 ─────────────────────────────────────────────────────
        public const string CondAlways = "always";
        public const string CondLianYun = "lianyun";
        public const string CondHouZhao = "houzhao";
        public const string CondXingWei = "xingwei";
        public const string CondWuXingActive = "wuxing_active";
        public const string CondWounded = "wounded";
        public const string CondLastDeltaCmp = "last_delta_cmp";
        public const string CondSelfBuffCmp = "self_buff_cmp";
        public const string CondEnemyBuffCmp = "enemy_buff_cmp";
        public const string CondSelfStatCmp = "self_stat_cmp";
        public const string CondEnemyStatCmp = "enemy_stat_cmp";
        public const string CondGuaChance = "gua_chance";

        // ── 比较运算符 ───────────────────────────────────────────────────
        public const string OpGe = ">=";
        public const string OpGt = ">";
        public const string OpEq = "==";
        public const string OpLe = "<=";
        public const string OpLt = "<";

        // ── 条件属性名 ───────────────────────────────────────────────────
        public const string StatHp = "hp";
        public const string StatHpPct = "hp_pct";
        public const string StatMaxHp = "max_hp";
        public const string StatDef = "def";
        public const string StatAnima = "anima";
        public const string StatTiPo = "tipo";
        public const string StatTiPoMax = "tipo_max";
        public const string StatMaxHpDiff = "max_hp_diff";
        public const string StatTiPoDiff = "tipo_diff";
        public const string StatDebuffCount = "debuff_count";
        public const string StatWuXingCount = "wuxing_count";

        // ── 持续/被动触发时机 ────────────────────────────────────────────
        public const string TrigTurnStart = "turn_start";
        public const string TrigTurnEnd = "turn_end";
        public const string TrigOnHit = "on_hit";
        public const string TrigOnWound = "on_wound";
        public const string TrigAfterCard = "after_card";

        // ── 常用 Proto.BuffType 常量（经 DarkSun.HotUpdate.dll 实测对齐） ─
        public const int BuffGuaXiang = 1;
        public const int BuffJiaGong = 2;
        public const int BuffXingLi = 3;
        public const int BuffWuShiFangYu = 4;
        public const int BuffHuTi = 5;
        public const int BuffJianYi = 6;
        public const int BuffXiaHuiHeJiaFang = 7;
        public const int BuffFengRui = 8;
        public const int BuffTieGu = 9;
        public const int BuffShuiShi = 10;
        public const int BuffHeBaHuang = 11;
        public const int BuffQianDun = 12;
        public const int BuffBiXie = 13;
        public const int BuffShenFa = 15;
        public const int BuffQiShi = 16;
        public const int BuffSiZhanBuDao = 18;
        public const int BuffNeiShang = 100;
        public const int BuffXuRuo = 101;
        public const int BuffPoZhan = 102;
        public const int BuffJianGong = 103;
        public const int BuffKunFu = 104;
        public const int BuffWaiShang = 105;
        public const int BuffYunJianRouXin = 200;
        public const int BuffJuLingXinFa = 201;
        public const int BuffShuiYueJianZhen = 202;
        public const int BuffJingQiXinFa = 203;
        public const int BuffMeiKaiErDu = 205;
        public const int BuffJiHuoJinLing = 237;
        public const int BuffJiHuoMuLing = 238;
        public const int BuffJiHuoShuiLing = 239;
        public const int BuffJiHuoHuoLing = 240;
        public const int BuffJiHuoTuLing = 241;
        public const int BuffHuiFu = 248;
        public const int BuffQiShiShangXian = 298;
        public const int BuffBaiDuBuQin = 299;
        public const int BuffLianYun = 304;
        public const int BuffExActionAgain = 315;
        public const int BuffXiaZhangPaiLinShiShengJi = 318;
        public const int BuffXiaZhangPaiLingQiJianHao = 319;
        public const int BuffXiaZhangPaiZaiCiXingDong = 320;
        public const int BuffWuShiXuRuo = 322;
        public const int BuffXiaZhangPaiJiHuoWuXing = 327;
        public const int BuffXiaZhangPaiSuanZuoKuangJian = 331;
        public const int BuffXiaCiHouZhaoZhiJieChuFa = 335;
        public const int BuffXiaZhangPaiSuanZuoYunJian = 338;
        public const int BuffGuaXiangShengXiaoCiShu = 339;
        public const int BuffSuiFang = 340;
        public const int BuffQiShiBeiLv = 349;
        public const int BuffDuanGu = 384;
        public const int BuffWuShiHuTi = 433;
        public const int BuffTiPo = 10023;
        public const int BuffTiPoShangXian = 10024;

        /// <summary>
        /// 游戏原生全部 6 种负面状态 ID（经 DarkSun.HotUpdate.dll Proto.BuffType 100..105 校验）。
        /// </summary>
        public static readonly int[] DebuffIds = new int[]
        {
            BuffNeiShang,
            BuffXuRuo,
            BuffPoZhan,
            BuffJianGong,
            BuffKunFu,
            BuffWaiShang
        };

        public static readonly BuffMeta[] Buffs = new BuffMeta[]
        {
            // 常用增益
            new BuffMeta(BuffJianYi, "JianYi", "剑意", "buff"),
            new BuffMeta(BuffGuaXiang, "GuaXiang", "卦象", "buff"),
            new BuffMeta(BuffXingLi, "XingLi", "星力", "buff"),
            new BuffMeta(BuffJiaGong, "JiaGong", "加攻", "buff"),
            new BuffMeta(BuffHuTi, "HuTi", "护体", "buff"),
            new BuffMeta(BuffFengRui, "FengRui", "锋锐", "buff"),
            new BuffMeta(BuffWuShiFangYu, "WuShiFangYu", "无视防御", "buff"),
            new BuffMeta(BuffWuShiHuTi, "WuShiHuTi", "无视护体", "buff"),
            new BuffMeta(BuffSuiFang, "SuiFang", "碎防", "buff"),
            new BuffMeta(BuffTieGu, "TieGu", "铁骨", "buff"),
            new BuffMeta(BuffShuiShi, "ShuiShi", "水势", "buff"),
            new BuffMeta(BuffQianDun, "QianDun", "潜遁", "buff"),
            new BuffMeta(BuffBiXie, "BiXie", "辟邪", "buff"),
            new BuffMeta(BuffShenFa, "ShenFa", "身法", "buff"),
            new BuffMeta(BuffQiShi, "QiShi", "气势", "buff"),
            new BuffMeta(BuffQiShiShangXian, "QiShiShangXian", "气势上限", "buff"),
            new BuffMeta(BuffDuanGu, "DuanGu", "锻骨", "buff"),
            new BuffMeta(BuffXiaHuiHeJiaFang, "XiaHuiHeJiaFang", "下回合加防", "buff"),
            new BuffMeta(BuffHuiFu, "HuiFu", "回复", "buff"),
            new BuffMeta(BuffBaiDuBuQin, "BaiDuBuQin", "百毒不侵", "buff"),
            new BuffMeta(BuffSiZhanBuDao, "SiZhanBuDao", "死战不倒", "buff"),
            new BuffMeta(BuffWuShiXuRuo, "WuShiXuRuo", "无视虚弱", "buff"),
            // 负面状态
            new BuffMeta(BuffNeiShang, "NeiShang", "内伤", "debuff"),
            new BuffMeta(BuffXuRuo, "XuRuo", "虚弱", "debuff"),
            new BuffMeta(BuffPoZhan, "PoZhan", "破绽", "debuff"),
            new BuffMeta(BuffJianGong, "JianGong", "减攻", "debuff"),
            new BuffMeta(BuffKunFu, "KunFu", "困缚", "debuff"),
            new BuffMeta(BuffWaiShang, "WaiShang", "外伤", "debuff"),
            // 五行激活
            new BuffMeta(BuffJiHuoJinLing, "JiHuoJinLing", "激活金灵", "wuxing"),
            new BuffMeta(BuffJiHuoMuLing, "JiHuoMuLing", "激活木灵", "wuxing"),
            new BuffMeta(BuffJiHuoShuiLing, "JiHuoShuiLing", "激活水灵", "wuxing"),
            new BuffMeta(BuffJiHuoHuoLing, "JiHuoHuoLing", "激活火灵", "wuxing"),
            new BuffMeta(BuffJiHuoTuLing, "JiHuoTuLing", "激活土灵", "wuxing"),
            // 下张牌增益
            new BuffMeta(BuffXiaZhangPaiLinShiShengJi, "XiaZhangPaiLinShiShengJi", "下张牌临时升级", "next_card"),
            new BuffMeta(BuffXiaZhangPaiLingQiJianHao, "XiaZhangPaiLingQiJianHao", "下张牌灵气减耗", "next_card"),
            new BuffMeta(BuffXiaZhangPaiZaiCiXingDong, "XiaZhangPaiZaiCiXingDong", "下张牌再次行动", "next_card"),
            new BuffMeta(BuffXiaZhangPaiJiHuoWuXing, "XiaZhangPaiJiHuoWuXing", "下张牌激活五行", "next_card"),
            new BuffMeta(BuffXiaCiHouZhaoZhiJieChuFa, "XiaCiHouZhaoZhiJieChuFa", "下次后招直接触发", "next_card"),
            new BuffMeta(BuffXiaZhangPaiSuanZuoYunJian, "XiaZhangPaiSuanZuoYunJian", "下张牌算作云剑", "next_card"),
            new BuffMeta(BuffXiaZhangPaiSuanZuoKuangJian, "XiaZhangPaiSuanZuoKuangJian", "下张牌算作狂剑", "next_card"),
            // 原版常用持续心法
            new BuffMeta(BuffYunJianRouXin, "YunJianRouXin", "云剑柔心", "sustain"),
            new BuffMeta(BuffJuLingXinFa, "JuLingXinFa", "聚灵心法", "sustain"),
            new BuffMeta(BuffShuiYueJianZhen, "ShuiYueJianZhen", "水月剑阵", "sustain"),
            new BuffMeta(BuffJingQiXinFa, "JingQiXinFa", "静气心法", "sustain"),
            new BuffMeta(BuffMeiKaiErDu, "MeiKaiErDu", "梅开二度", "sustain")
        };

        public static string GetBuffDisplayName(int buffId)
        {
            for (int i = 0; i < Buffs.Length; i++)
            {
                if (Buffs[i].Id == buffId) return Buffs[i].Name;
            }
            if (buffId == BuffTiPo) return "体魄";
            if (buffId == BuffTiPoShangXian) return "体魄上限";
            return "状态#" + buffId.ToString(CultureInfo.InvariantCulture);
        }

        public static bool IsDebuff(int buffId)
        {
            for (int i = 0; i < DebuffIds.Length; i++)
            {
                if (DebuffIds[i] == buffId) return true;
            }
            return false;
        }

        public static string NormalizeActionKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return ActAttack;
            string k = kind.Trim().ToLowerInvariant();
            if (k == ActAttack || k == ActDef || k == ActAnima || k == ActHeal
                || k == ActDirectDamage || k == ActMaxHp || k == ActTiPo || k == ActMaxTiPo
                || k == ActBuff || k == ActRemoveBuff || k == ActCleanseDebuff || k == ActHalveDebuffs
                || k == ActActionAgain || k == ActAddXingWei
                || k == ActUpgradeDeckCard || k == ActSpend || k == ActRepeat
                || k == ActGrowth || k == ActEnchantNext || k == ActIf)
            {
                return k;
            }
            return ActAttack;
        }

        public static string NormalizeTarget(string target, string defaultTarget)
        {
            if (string.Equals(target, TargetEnemy, StringComparison.OrdinalIgnoreCase)) return TargetEnemy;
            if (string.Equals(target, TargetSelf, StringComparison.OrdinalIgnoreCase)) return TargetSelf;
            return defaultTarget;
        }

        public static string NormalizeSpendResource(string res)
        {
            if (string.IsNullOrEmpty(res)) return ResBuff;
            string s = res.Trim().ToLowerInvariant();
            if (s == ResBuff || s == ResAnima || s == ResTiPo || s == ResHp || s == ResDef)
                return s;
            return ResBuff;
        }

        public static string NormalizeSpendMode(string mode)
        {
            if (string.Equals(mode, SpendUpTo, StringComparison.OrdinalIgnoreCase)) return SpendUpTo;
            return SpendExact;
        }

        public static string NormalizeModifierTarget(string targetKind)
        {
            if (string.IsNullOrEmpty(targetKind)) return ModTiPo;
            string s = targetKind.Trim().ToLowerInvariant();
            if (s == ModTiPo || s == ModBuff || s == ModDef || s == ModAnima || s == ModMaxHp)
                return s;
            return ModTiPo;
        }

        public static string NormalizeScaleSource(string source)
        {
            if (string.IsNullOrEmpty(source)) return ScaleNone;
            string s = source.Trim().ToLowerInvariant();
            if (s == ScaleNone || s == ScaleSelfBuff || s == ScaleEnemyBuff
                || s == ScaleSelfAnima || s == ScaleEnemyAnima
                || s == ScaleSelfDef || s == ScaleEnemyDef
                || s == ScaleSelfHp || s == ScaleEnemyHp
                || s == ScaleSelfMaxHp || s == ScaleEnemyMaxHp || s == ScaleSelfLostHp
                || s == ScaleSelfTiPo || s == ScaleSelfTiPoMax || s == ScaleEnemyTiPo
                || s == ScaleMaxHpDiff || s == ScaleHpDiff || s == ScaleTiPoDiff
                || s == ScaleSelfDebuffCount || s == ScaleEnemyDebuffCount
                || s == ScaleWuXingActiveCount
                || s == ScaleLastDelta || s == ScaleGrowth || s == ScalePlayCount)
            {
                return s;
            }
            return ScaleNone;
        }

        public static string NormalizeConditionKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return CondAlways;
            string k = kind.Trim().ToLowerInvariant();
            if (k == CondAlways || k == CondLianYun || k == CondHouZhao
                || k == CondXingWei || k == CondWuXingActive
                || k == CondWounded || k == CondLastDeltaCmp
                || k == CondSelfBuffCmp || k == CondEnemyBuffCmp
                || k == CondSelfStatCmp || k == CondEnemyStatCmp
                || k == CondGuaChance)
            {
                return k;
            }
            return CondAlways;
        }

        public static string NormalizeOp(string op)
        {
            if (op == OpGe || op == OpGt || op == OpEq || op == OpLe || op == OpLt) return op;
            return OpGe;
        }

        public static string NormalizeStat(string stat)
        {
            if (string.IsNullOrEmpty(stat)) return StatHp;
            string s = stat.Trim().ToLowerInvariant();
            if (s == StatHp || s == StatHpPct || s == StatMaxHp
                || s == StatDef || s == StatAnima || s == StatTiPo || s == StatTiPoMax
                || s == StatMaxHpDiff || s == StatTiPoDiff
                || s == StatDebuffCount || s == StatWuXingCount)
            {
                return s;
            }
            return StatHp;
        }

        public static string NormalizeTiming(string timing)
        {
            if (string.IsNullOrEmpty(timing)) return TrigTurnStart;
            string t = timing.Trim().ToLowerInvariant();
            if (t == TrigTurnStart || t == TrigTurnEnd || t == TrigOnHit
                || t == TrigOnWound || t == TrigAfterCard)
            {
                return t;
            }
            return TrigTurnStart;
        }

        public static string SpendResourceDisplay(string res, int buffId)
        {
            if (res == ResAnima) return "灵气";
            if (res == ResTiPo) return "体魄";
            if (res == ResHp) return "生命";
            if (res == ResDef) return "防御";
            return "[" + GetBuffDisplayName(buffId) + "]";
        }

        public static string ModifierTargetDisplay(string targetKind, int buffId)
        {
            if (targetKind == ModBuff) return "[" + GetBuffDisplayName(buffId) + "]";
            if (targetKind == ModDef) return "防御";
            if (targetKind == ModAnima) return "灵气";
            if (targetKind == ModMaxHp) return "生命上限";
            return "[体魄]";
        }

        public static string ScaleSourceDisplay(string source, int buffId)
        {
            if (source == ScaleSelfBuff) return "自身[" + GetBuffDisplayName(buffId) + "]";
            if (source == ScaleEnemyBuff) return "敌方[" + GetBuffDisplayName(buffId) + "]";
            if (source == ScaleSelfAnima) return "自身灵气";
            if (source == ScaleEnemyAnima) return "敌方灵气";
            if (source == ScaleSelfDef) return "自身防御";
            if (source == ScaleEnemyDef) return "敌方防御";
            if (source == ScaleSelfHp) return "自身生命";
            if (source == ScaleEnemyHp) return "敌方生命";
            if (source == ScaleSelfMaxHp) return "自身生命上限";
            if (source == ScaleEnemyMaxHp) return "敌方生命上限";
            if (source == ScaleSelfLostHp) return "自身已损生命";
            if (source == ScaleSelfTiPo) return "自身体魄";
            if (source == ScaleSelfTiPoMax) return "自身体魄上限";
            if (source == ScaleEnemyTiPo) return "敌方体魄";
            if (source == ScaleMaxHpDiff) return "双方生命上限差";
            if (source == ScaleHpDiff) return "双方生命差";
            if (source == ScaleTiPoDiff) return "双方体魄差";
            if (source == ScaleSelfDebuffCount) return "自身负面层数";
            if (source == ScaleEnemyDebuffCount) return "敌方负面层数";
            if (source == ScaleWuXingActiveCount) return "已激活五行数";
            if (source == ScaleLastDelta) return "上次消耗/减少层数";
            if (source == ScaleGrowth) return "本牌[成长]值";
            if (source == ScalePlayCount) return "本牌已打出次数";
            return "";
        }

        public static string StatDisplay(string stat)
        {
            if (stat == StatHpPct) return "生命百分比";
            if (stat == StatMaxHp) return "生命上限";
            if (stat == StatDef) return "防御";
            if (stat == StatAnima) return "灵气";
            if (stat == StatTiPo) return "体魄";
            if (stat == StatTiPoMax) return "体魄上限";
            if (stat == StatMaxHpDiff) return "双方生命上限差";
            if (stat == StatTiPoDiff) return "双方体魄差";
            if (stat == StatDebuffCount) return "负面层数";
            if (stat == StatWuXingCount) return "激活五行数";
            return "生命";
        }

        public static string TimingDisplay(string timing)
        {
            if (timing == TrigTurnEnd) return "每回合结束时";
            if (timing == TrigOnHit) return "每次受伤时";
            if (timing == TrigOnWound) return "每次[击伤]时";
            if (timing == TrigAfterCard) return "每次出牌后";
            return "每回合开始时";
        }
    }
}
