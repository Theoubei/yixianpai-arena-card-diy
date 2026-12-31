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
        public readonly string Category; // "buff" | "debuff" | "wuxing" | "next_card" | "special" | "sustain"

        public BuffMeta(int id, string key, string name, string category)
        {
            Id = id;
            Key = key;
            Name = name;
            Category = category;
        }
    }

    /// <summary>
    /// 可视化积木动作、条件、动态来源、四则算子、触发时机、持续修改器/替换器与原版 Buff/Debuff 元数据表。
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
        public const string ActLoseHpMaxHp = "lose_hp_max_hp";
        public const string ActCardAtkMod = "card_atk_mod";
        public const string ActStatAlias = "stat_alias";
        public const string ActCostSub = "cost_sub";
        public const string ActAddTrigger = "add_trigger";
        public const string ActDamageReduce = "damage_reduce";
        public const string ActActivateNextWuXing = "activate_next_wuxing";
        public const string ActActivateUnattackedWuXing = "activate_unattacked_wuxing";
        public const string ActMaxHp = "max_hp";
        public const string ActTiPo = "tipo";
        public const string ActMaxTiPo = "max_tipo";
        public const string ActBuff = "buff";
        public const string ActRemoveBuff = "remove_buff";
        public const string ActTransferBuff = "transfer_buff";
        public const string ActCleanseDebuff = "cleanse_debuff";
        public const string ActHalveDebuffs = "halve_debuffs";
        public const string ActActionAgain = "action_again";
        public const string ActActionAgainCap = "action_again_cap";
        public const string ActSkipTurn = "skip_turn";
        public const string ActSkipNextCard = "skip_next_card";
        public const string ActJumpSlot = "jump_slot";
        public const string ActReverseOrder = "reverse_order";
        public const string ActSwapCards = "swap_cards";
        public const string ActDebuffPotency = "debuff_potency";
        public const string ActAddXingWei = "add_xingwei";
        public const string ActUpgradeDeckCard = "upgrade_deck_card";
        public const string ActSpend = "spend";
        public const string ActRepeat = "repeat";
        public const string ActGrowth = "growth";
        public const string ActEnchantNext = "enchant_next";
        public const string ActEnchantNextAttack = "enchant_next_attack";
        public const string ActIf = "if";

        // ── 目标类型 ─────────────────────────────────────────────────────
        public const string TargetSelf = "self";
        public const string TargetEnemy = "enemy";

        // ── 四则运算符（ValueExpr） ──────────────────────────────────────
        public const string ArithAdd = "+";
        public const string ArithSub = "-";
        public const string ArithMul = "*";
        public const string ArithDiv = "/";

        // ── 消耗资源类型（ActSpend） ─────────────────────────────────────
        public const string ResBuff = "buff";
        public const string ResAnima = "anima";
        public const string ResTiPo = "tipo";
        public const string ResHp = "hp";
        public const string ResDef = "def";

        public const string SpendExact = "exact";
        public const string SpendUpTo = "upto";

        // ── Buff 转移模式（ActTransferBuff） ─────────────────────────────
        public const string TransferSpecific = "specific";
        public const string TransferOneDebuff = "one_debuff";
        public const string TransferAllDebuffs = "all_debuffs";

        // ── 虚弱/破绽倍率目标（ActDebuffPotency / DebuffPotencyRule） ───
        public const string PotencyXuRuo = "xuruo";
        public const string PotencyPoZhan = "pozhan";

        // ── 持续范围 / 子模式 ───────────────────────────────────────────
        public const string ScopeBattle = "battle";
        public const string ScopeTurn = "turn";
        public const string AtkModAdd = "add_atk";
        public const string AtkModConvertHpMax = "convert_hp_max";
        public const string DmgModeReduceHp = "reduce_hp";
        public const string DmgModeHitDef = "hit_def";

        // ── 换位模式（ActSwapCards） ─────────────────────────────────────
        public const string SwapNext = "next";
        public const string SwapPrev = "prev";
        public const string SwapFirstLast = "first_last";
        public const string SwapCustom = "custom";

        // ── 跳格模式（ActJumpSlot） ──────────────────────────────────────
        public const string JumpToSlot = "slot";
        public const string JumpPrev = "prev";
        public const string JumpNext = "next";
        public const string JumpKeyword = "keyword";

        // ── 条件免耗目标（CostWaiveRule） ────────────────────────────────
        public const string WaiveAnima = "anima";
        public const string WaiveHp = "hp";
        public const string WaiveCardConsume = "card_consume";
        public const string WaiveAllCosts = "all_costs";

        // ── 持续效果替换源与模式（EffectReplaceRule） ────────────────────
        public const string RepDef = "def";
        public const string RepAnima = "anima";
        public const string RepTiPo = "tipo";
        public const string RepMaxHp = "max_hp";
        public const string RepBuff = "buff";
        public const string RepDebuffAny = "debuff_any";
        public const string RepHeal = "heal";
        public const string RepPlayCard = "play_card";

        public const string RepModeReplace = "replace";
        public const string RepModeConvertExtra = "convert_extra";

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
        public const string ScaleEnemyLostHp = "enemy_lost_hp";
        public const string ScaleSelfTiPo = "self_tipo";
        public const string ScaleSelfTiPoMax = "self_tipo_max";
        public const string ScaleEnemyTiPo = "enemy_tipo";
        public const string ScaleMaxHpDiff = "max_hp_diff";
        public const string ScaleHpDiff = "hp_diff";
        public const string ScaleTiPoDiff = "tipo_diff";
        public const string ScaleSelfDebuffCount = "self_debuff_count";
        public const string ScaleEnemyDebuffCount = "enemy_debuff_count";
        public const string ScaleSelfDebuffTypes = "self_debuff_types";
        public const string ScaleEnemyDebuffTypes = "enemy_debuff_types";
        public const string ScaleBothDebuffCount = "both_debuff_count";
        public const string ScaleWuXingActiveCount = "wuxing_active_count";
        public const string ScaleSelfZongZiCount = "self_zongzi_count";
        public const string ScaleEnemyZongZiCount = "enemy_zongzi_count";
        public const string ScaleSlotIndex = "slot_index";
        public const string ScaleTurnNumber = "turn_number";
        public const string ScaleLastDelta = "last_delta";
        public const string ScaleGrowth = "growth";
        public const string ScalePlayCount = "play_count";
        public const string ScaleKeywordPlayed = "keyword_play_count";
        public const string ScaleUniqueKeywordPlayed = "unique_keyword_play_count";
        public const string ScaleDeckKeyword = "deck_keyword_count";

        // ── 条件类型 ─────────────────────────────────────────────────────
        public const string CondAlways = "always";
        public const string CondLianYun = "lianyun";
        public const string CondXianJi = "xianji";
        public const string CondXianShou = "xianshou";
        public const string CondHouZhao = "houzhao";
        public const string CondXingWei = "xingwei";
        public const string CondSlotOdd = "slot_odd";
        public const string CondSlotEven = "slot_even";
        public const string CondSlotIndexCmp = "slot_index_cmp";
        public const string CondTurnCmp = "turn_cmp";
        public const string CondNeighborName = "neighbor_name";
        public const string CondWuXingActive = "wuxing_active";
        public const string CondWounded = "wounded";
        public const string CondLastDeltaCmp = "last_delta_cmp";
        public const string CondSelfBuffCmp = "self_buff_cmp";
        public const string CondEnemyBuffCmp = "enemy_buff_cmp";
        public const string CondSelfStatCmp = "self_stat_cmp";
        public const string CondEnemyStatCmp = "enemy_stat_cmp";
        public const string CondGuaChance = "gua_chance";
        public const string CondFormulaCmp = "formula_cmp";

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
        public const string StatDebuffTypes = "debuff_types";
        public const string StatWuXingCount = "wuxing_count";
        public const string StatZongZiCount = "zongzi_count";

        // ── 持续/被动触发时机 ────────────────────────────────────────────
        public const string TrigTurnStart = "turn_start";
        public const string TrigTurnStartAfterDef = "turn_start_after_def";
        public const string TrigTurnEnd = "turn_end";
        public const string TrigOnHit = "on_hit";
        public const string TrigOnWound = "on_wound";
        public const string TrigOnDefLoss = "on_def_loss";
        public const string TrigOnGain = "on_gain";
        public const string TrigEnemyOnGain = "enemy_on_gain";
        public const string TrigBeforeAttacked = "before_attacked";
        public const string TrigBeforeCard = "before_card";
        public const string TrigAfterCard = "after_card";
        public const string TrigEnemyBeforeCard = "enemy_before_card";
        public const string TrigEnemyAfterCard = "enemy_after_card";

        // ── 原生子类别覆盖（支持活动牌甜粽/咸粽/马牌等） ──────────────────
        public const int SubcatFollowVisual = 0;
        public const int SubcatZhuanHuan = 7;
        public const int SubcatTianZong = 8;
        public const int SubcatXianZong = 9;
        public const int SubcatRongHui = 10;
        public const int SubcatMaCard = 15;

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
        public const int BuffBingFengXueLian = 14;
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
        public const int BuffYiHuaJieMu = 216;
        public const int BuffFanZhenXinFa = 217;
        public const int BuffJianYiLiuZhuan = 228;
        public const int BuffJiHuoJinLing = 237;
        public const int BuffJiHuoMuLing = 238;
        public const int BuffJiHuoShuiLing = 239;
        public const int BuffJiHuoHuoLing = 240;
        public const int BuffJiHuoTuLing = 241;
        public const int BuffHuiFu = 248;
        public const int BuffLeiTingXinFa = 263;
        public const int BuffDuanYa = 267;
        public const int BuffWuFaJiaShengMing = 268;
        public const int BuffBengQuanChuo = 283;
        public const int BuffBengQuanFeng = 284;
        public const int BuffBengQuanTan = 285;
        public const int BuffBengQuanHan = 286;
        public const int BuffBengQuanChan = 287;
        public const int BuffBengQuanTu = 288;
        public const int BuffBengQuanJieMai = 289;
        public const int BuffBengQuanCunJin = 290;
        public const int BuffBengQuanJiangLong = 291;
        public const int BuffBengQuanLianBeng = 292;
        public const int BuffBengQuanShanJi = 293;
        public const int BuffBengQuanJingChu = 294;
        public const int BuffBengTianBu = 297;
        public const int BuffQiShiShangXian = 298;
        public const int BuffBaiDuBuQin = 299;
        public const int BuffLianYun = 304;
        public const int BuffKuangJian = 305;
        public const int BuffBenLunWuShiFangYu = 310;
        public const int BuffAddHpCount = 313;
        public const int BuffExActionAgain = 315;
        public const int BuffXiaZhangPaiLinShiShengJi = 318;
        public const int BuffXiaZhangPaiLingQiJianHao = 319;
        public const int BuffXiaZhangPaiZaiCiXingDong = 320;
        public const int BuffWuFaXingDong = 321;
        public const int BuffWuShiXuRuo = 322;
        public const int BuffXiaZhangPaiJiHuoWuXing = 327;
        public const int BuffXiaZhangPaiSuanZuoKuangJian = 331;
        public const int BuffXiaCiHouZhaoZhiJieChuFa = 335;
        public const int BuffFanZhuanChuPai = 336;
        public const int BuffXiaZhangPaiSuanZuoYunJian = 338;
        public const int BuffGuaXiangShengXiaoCiShu = 339;
        public const int BuffSuiFang = 340;
        public const int BuffQiShiBeiLv = 349;
        public const int BuffBengQuanShuangYing = 355;
        public const int BuffXiaCiGongJiSuiFang = 383;
        public const int BuffDuanGu = 384;
        public const int BuffLong = 388;
        public const int BuffTiaoZhiShangZhang = 389;
        public const int BuffShiYu = 392;
        public const int BuffShiZhi = 393;
        public const int BuffXiaCiJiaShengMingDuoJia = 394;
        public const int BuffJianShuiZongTian = 396;
        public const int BuffDouShaZong = 397;
        public const int BuffXianGuoBaoZong = 399;
        public const int BuffDanHuangZong = 402;
        public const int BuffXianDanHuangZong = 403;
        public const int BuffWuMiZong = 404;
        public const int BuffMeiHuaZong = 406;
        public const int BuffJianShuiZongXian = 407;
        public const int BuffZongZiShiLian = 408;
        public const int BuffBengQuanFanXuan = 418;
        public const int BuffBengQuanDuoXing = 420;
        public const int BuffWuShiHuTi = 433;
        public const int BuffYinFuYuJian = 440;
        public const int BuffBeiGu = 441;
        public const int BuffJiXu = 442;
        public const int BuffQuanJiaShi = 443;
        public const int BuffGunJiaShi = 444;
        public const int BuffChaiZhao = 459;
        public const int BuffWuShiJianGong = 475;
        public const int BuffGongMingMingXinRuXuan = 477;
        public const int BuffWanNengJian = 492;
        public const int BuffAiCao = 499;
        public const int BuffTianSuiZong = 500;
        public const int BuffJinQiZong = 501;
        public const int BuffXiaCiGongJiDuoGong = 523;
        public const int BuffXiaCiJiaLingQiDuoJia = 543;
        public const int BuffXiaCiGongJiShiJiaNeiShang = 544;
        public const int BuffXiaCiJiaGongDuoJia = 545;
        public const int BuffXiaCiJiaJianYiDuoJia = 547;
        public const int BuffXiaCiJiaLingQiJiaBei = 559;
        public const int BuffXiaCiPaiJiangJi = 560;
        public const int BuffBenHuiHeWuFaZaiCiXingDong = 561;
        public const int BuffXiaCiJiaFangDuoJia = 566;
        public const int BuffSuoYouPaiShiZuoYunJian = 571;
        public const int BuffXiaCiJiaGuaXiangDuoJia = 573;
        public const int BuffNeiShangDuoChuFa = 590;
        public const int BuffJinZhiFuHuo = 612;
        public const int BuffYunHai = 624;
        public const int BuffJianQi = 625;
        public const int BuffXiaZhangKuangJianZaiCiXingDong = 626;
        public const int BuffShengJiXiaZhangYunJian = 627;
        public const int BuffSheYing = 637;
        public const int BuffMuCi = 645;
        public const int BuffJiaGongZhuanMuCi = 646;
        public const int BuffXiaZhangPaiSuanBengQuan = 662;
        public const int BuffShiYongXiaZhangPaiHouXiaoHao = 663;
        public const int BuffGongJiXiQuShengMing = 668;
        public const int BuffXiaCiGongJiShuangBeiJianYiJiaGong = 669;
        public const int BuffBengQuanFuHu = 678;
        public const int BuffXiaZhangBengQuanZhuiJiaGongJi = 687;
        public const int BuffBiDingShiZuoJiShang = 693;
        public const int BuffCeMaYangBian = 697;
        public const int BuffZouMaGuanHuaSelf = 698;
        public const int BuffZouMaGuanHuaEnemy = 699;
        public const int BuffXiaZhangBengQuanJiaTiPo = 707;
        public const int BuffLongMaJingShen = 708;
        public const int BuffYanQi = 744;
        public const int BuffTempHuTi = 745;
        public const int BuffWanXiangJianShuiZong = 748;
        public const int BuffXiaCiQiShiDuoJia = 769;
        public const int BuffJiaoTu = 801;
        public const int BuffBenHuiHeShiQuFangJiShu = 806;
        public const int BuffXiaZhangBengQuanJiaLingQi = 808;
        public const int BuffBengQuanQiJing = 809;
        public const int BuffJiLuJiaGuoDeShenFa = 810;
        public const int BuffXiaoYaoXinFa = 823;
        public const int BuffTiPo = 10023;
        public const int BuffTiPoShangXian = 10024;

        /// <summary>
        /// 游戏原生全部 6 种常规负面状态 ID（经 DarkSun.HotUpdate.dll Proto.BuffType 100..105 校验）。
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

        /// <summary>
        /// 粽子活动相关 Buff ID（含 GetZongZiBuff 248/392/393 与各类端午粽子状态）。
        /// </summary>
        public static readonly int[] ZongZiBuffIds = new int[]
        {
            BuffHuiFu,
            BuffShiYu,
            BuffShiZhi,
            BuffJianShuiZongTian,
            BuffDouShaZong,
            BuffXianGuoBaoZong,
            BuffDanHuangZong,
            BuffXianDanHuangZong,
            BuffWuMiZong,
            BuffMeiHuaZong,
            BuffJianShuiZongXian,
            BuffZongZiShiLian,
            BuffAiCao,
            BuffTianSuiZong,
            BuffJinQiZong,
            BuffWanXiangJianShuiZong
        };

        public static readonly BuffMeta[] Buffs = new BuffMeta[]
        {
            // 常用正面增益
            new BuffMeta(BuffJianYi, "JianYi", "剑意", "buff"),
            new BuffMeta(BuffGuaXiang, "GuaXiang", "卦象", "buff"),
            new BuffMeta(BuffXingLi, "XingLi", "星力", "buff"),
            new BuffMeta(BuffJiaGong, "JiaGong", "加攻", "buff"),
            new BuffMeta(BuffHuTi, "HuTi", "护体", "buff"),
            new BuffMeta(BuffTempHuTi, "TempHuTi", "临时护体", "buff"),
            new BuffMeta(BuffFengRui, "FengRui", "锋锐", "buff"),
            new BuffMeta(BuffMuCi, "MuCi", "木刺", "buff"),
            new BuffMeta(BuffJiaGongZhuanMuCi, "JiaGongZhuanMuCi", "加攻转木刺", "buff"),
            new BuffMeta(BuffWuShiFangYu, "WuShiFangYu", "无视防御", "buff"),
            new BuffMeta(BuffBenLunWuShiFangYu, "BenLunWuShiFangYu", "本轮无视防御", "buff"),
            new BuffMeta(BuffWuShiHuTi, "WuShiHuTi", "无视护体", "buff"),
            new BuffMeta(BuffSuiFang, "SuiFang", "碎防", "buff"),
            new BuffMeta(BuffTieGu, "TieGu", "铁骨", "buff"),
            new BuffMeta(BuffShuiShi, "ShuiShi", "水势", "buff"),
            new BuffMeta(BuffJiaoTu, "JiaoTu", "焦土", "buff"),
            new BuffMeta(BuffQianDun, "QianDun", "潜遁", "buff"),
            new BuffMeta(BuffBiXie, "BiXie", "辟邪", "buff"),
            new BuffMeta(BuffShenFa, "ShenFa", "身法", "buff"),
            new BuffMeta(BuffQiShi, "QiShi", "气势", "buff"),
            new BuffMeta(BuffQiShiShangXian, "QiShiShangXian", "气势上限", "buff"),
            new BuffMeta(BuffDuanGu, "DuanGu", "锻骨", "buff"),
            new BuffMeta(BuffYunHai, "YunHai", "云海", "buff"),
            new BuffMeta(BuffJianQi, "JianQi", "剑气", "buff"),
            new BuffMeta(BuffLianYun, "LianYun", "连云计数（原版）", "buff"),
            new BuffMeta(BuffKuangJian, "KuangJian", "狂剑计数（原版）", "buff"),
            new BuffMeta(BuffAddHpCount, "AddHpCount", "累计加生命（原版）", "buff"),
            new BuffMeta(BuffBenHuiHeShiQuFangJiShu, "BenHuiHeShiQuFangJiShu", "本回合失防计数（原版）", "buff"),
            new BuffMeta(BuffJiLuJiaGuoDeShenFa, "JiLuJiaGuoDeShenFa", "累计加身法（原版）", "buff"),
            new BuffMeta(BuffJianYiLiuZhuan, "JianYiLiuZhuan", "剑意流转", "buff"),
            new BuffMeta(BuffXiaHuiHeJiaFang, "XiaHuiHeJiaFang", "下回合加防", "buff"),
            new BuffMeta(BuffHuiFu, "HuiFu", "回复", "buff"),
            new BuffMeta(BuffBaiDuBuQin, "BaiDuBuQin", "百毒不侵", "buff"),
            new BuffMeta(BuffSiZhanBuDao, "SiZhanBuDao", "死战不倒", "buff"),
            new BuffMeta(BuffWuShiXuRuo, "WuShiXuRuo", "无视虚弱", "buff"),
            new BuffMeta(BuffWuShiJianGong, "WuShiJianGong", "无视减攻", "buff"),
            new BuffMeta(BuffHeBaHuang, "HeBaHuang", "合八荒", "buff"),
            new BuffMeta(BuffBingFengXueLian, "BingFengXueLian", "冰封雪莲", "buff"),
            new BuffMeta(BuffLong, "Long", "龙（免困缚再动）", "buff"),
            new BuffMeta(BuffGongJiXiQuShengMing, "GongJiXiQuShengMing", "攻击吸血", "buff"),
            new BuffMeta(BuffBiDingShiZuoJiShang, "BiDingShiZuoJiShang", "必定视作击伤", "buff"),
            new BuffMeta(BuffYanQi, "YanQi", "延气", "buff"),
            new BuffMeta(BuffBeiGu, "BeiGu", "备固", "buff"),
            new BuffMeta(BuffJiXu, "JiXu", "积蓄", "buff"),
            new BuffMeta(BuffQuanJiaShi, "QuanJiaShi", "拳架势", "buff"),
            new BuffMeta(BuffGunJiaShi, "GunJiaShi", "棍架势", "buff"),
            new BuffMeta(BuffSheYing, "SheYing", "摄影", "buff"),
            new BuffMeta(BuffChaiZhao, "ChaiZhao", "拆招", "buff"),
            // 负面与控制状态
            new BuffMeta(BuffNeiShang, "NeiShang", "内伤", "debuff"),
            new BuffMeta(BuffNeiShangDuoChuFa, "NeiShangDuoChuFa", "内伤多触发（+1层=生效2次）", "debuff"),
            new BuffMeta(BuffGongMingMingXinRuXuan, "GongMingMingXinRuXuan", "内伤伤害翻倍", "debuff"),
            new BuffMeta(BuffXuRuo, "XuRuo", "虚弱", "debuff"),
            new BuffMeta(BuffPoZhan, "PoZhan", "破绽", "debuff"),
            new BuffMeta(BuffJianGong, "JianGong", "减攻", "debuff"),
            new BuffMeta(BuffKunFu, "KunFu", "困缚", "debuff"),
            new BuffMeta(BuffWaiShang, "WaiShang", "外伤", "debuff"),
            new BuffMeta(BuffWuFaXingDong, "WuFaXingDong", "无法行动（定魂停回合）", "debuff"),
            new BuffMeta(BuffBenHuiHeWuFaZaiCiXingDong, "BenHuiHeWuFaZaiCiXingDong", "本回合无法再动", "debuff"),
            new BuffMeta(BuffWuFaJiaShengMing, "WuFaJiaShengMing", "无法恢复生命", "debuff"),
            new BuffMeta(BuffJinZhiFuHuo, "JinZhiFuHuo", "禁止复活", "debuff"),
            new BuffMeta(BuffDuanYa, "DuanYa", "断崖", "debuff"),
            new BuffMeta(BuffFanZhuanChuPai, "FanZhuanChuPai", "反转出牌顺序", "debuff"),
            new BuffMeta(BuffTiaoZhiShangZhang, "TiaoZhiShangZhang", "跳至上一张牌", "next_card"),
            // 五行激活
            new BuffMeta(BuffJiHuoJinLing, "JiHuoJinLing", "激活金灵", "wuxing"),
            new BuffMeta(BuffJiHuoMuLing, "JiHuoMuLing", "激活木灵", "wuxing"),
            new BuffMeta(BuffJiHuoShuiLing, "JiHuoShuiLing", "激活水灵", "wuxing"),
            new BuffMeta(BuffJiHuoHuoLing, "JiHuoHuoLing", "激活火灵", "wuxing"),
            new BuffMeta(BuffJiHuoTuLing, "JiHuoTuLing", "激活土灵", "wuxing"),
            // 下张牌 / 下次攻击原生增益
            new BuffMeta(BuffXiaZhangPaiLinShiShengJi, "XiaZhangPaiLinShiShengJi", "下张牌临时升级", "next_card"),
            new BuffMeta(BuffXiaCiPaiJiangJi, "XiaCiPaiJiangJi", "下张牌临时降级", "next_card"),
            new BuffMeta(BuffXiaZhangPaiLingQiJianHao, "XiaZhangPaiLingQiJianHao", "下张牌灵气减耗", "next_card"),
            new BuffMeta(BuffXiaZhangPaiZaiCiXingDong, "XiaZhangPaiZaiCiXingDong", "下张牌再次行动", "next_card"),
            new BuffMeta(BuffXiaZhangPaiJiHuoWuXing, "XiaZhangPaiJiHuoWuXing", "下张牌激活五行", "next_card"),
            new BuffMeta(BuffXiaCiHouZhaoZhiJieChuFa, "XiaCiHouZhaoZhiJieChuFa", "下次后招直接触发", "next_card"),
            new BuffMeta(BuffXiaZhangPaiSuanZuoYunJian, "XiaZhangPaiSuanZuoYunJian", "下张牌算作云剑", "next_card"),
            new BuffMeta(BuffXiaZhangPaiSuanZuoKuangJian, "XiaZhangPaiSuanZuoKuangJian", "下张牌算作狂剑", "next_card"),
            new BuffMeta(BuffXiaZhangPaiSuanBengQuan, "XiaZhangPaiSuanBengQuan", "下张牌算作崩拳", "next_card"),
            new BuffMeta(BuffShiYongXiaZhangPaiHouXiaoHao, "ShiYongXiaZhangPaiHouXiaoHao", "使用下张牌后消耗", "next_card"),
            new BuffMeta(BuffXiaZhangKuangJianZaiCiXingDong, "XiaZhangKuangJianZaiCiXingDong", "下张狂剑再次行动", "next_card"),
            new BuffMeta(BuffShengJiXiaZhangYunJian, "ShengJiXiaZhangYunJian", "升级下张云剑", "next_card"),
            new BuffMeta(BuffXiaZhangBengQuanZhuiJiaGongJi, "XiaZhangBengQuanZhuiJiaGongJi", "下张崩拳追加攻击", "next_card"),
            new BuffMeta(BuffXiaZhangBengQuanJiaTiPo, "XiaZhangBengQuanJiaTiPo", "下张崩拳加体魄", "next_card"),
            new BuffMeta(BuffXiaZhangBengQuanJiaLingQi, "XiaZhangBengQuanJiaLingQi", "下张崩拳加灵气", "next_card"),
            new BuffMeta(BuffXiaCiGongJiDuoGong, "XiaCiGongJiDuoGong", "下次攻击多攻", "next_card"),
            new BuffMeta(BuffXiaCiGongJiSuiFang, "XiaCiGongJiSuiFang", "下次攻击碎防", "next_card"),
            new BuffMeta(BuffXiaCiGongJiShiJiaNeiShang, "XiaCiGongJiShiJiaNeiShang", "下次攻击施加内伤", "next_card"),
            new BuffMeta(BuffXiaCiGongJiShuangBeiJianYiJiaGong, "XiaCiGongJiShuangBeiJianYiJiaGong", "下次攻击双倍剑意加攻", "next_card"),
            new BuffMeta(BuffXiaCiJiaGongDuoJia, "XiaCiJiaGongDuoJia", "下次加攻多加", "next_card"),
            new BuffMeta(BuffXiaCiJiaFangDuoJia, "XiaCiJiaFangDuoJia", "下次加防多加", "next_card"),
            new BuffMeta(BuffXiaCiJiaLingQiDuoJia, "XiaCiJiaLingQiDuoJia", "下次加灵气多加", "next_card"),
            new BuffMeta(BuffXiaCiJiaLingQiJiaBei, "XiaCiJiaLingQiJiaBei", "下次加灵气加倍", "next_card"),
            new BuffMeta(BuffXiaCiJiaJianYiDuoJia, "XiaCiJiaJianYiDuoJia", "下次加剑意多加", "next_card"),
            new BuffMeta(BuffXiaCiJiaGuaXiangDuoJia, "XiaCiJiaGuaXiangDuoJia", "下次加卦象多加", "next_card"),
            new BuffMeta(BuffXiaCiQiShiDuoJia, "XiaCiQiShiDuoJia", "下次气势多加", "next_card"),
            // 崩拳 / 粽子 / 马牌活动特色状态
            new BuffMeta(BuffBengTianBu, "BengTianBu", "崩天步（全牌算崩拳）", "special"),
            new BuffMeta(BuffBengQuanChuo, "BengQuanChuo", "崩拳·戳", "special"),
            new BuffMeta(BuffBengQuanFeng, "BengQuanFeng", "崩拳·封", "special"),
            new BuffMeta(BuffBengQuanTan, "BengQuanTan", "崩拳·弹", "special"),
            new BuffMeta(BuffBengQuanHan, "BengQuanHan", "崩拳·撼", "special"),
            new BuffMeta(BuffBengQuanChan, "BengQuanChan", "崩拳·缠", "special"),
            new BuffMeta(BuffBengQuanTu, "BengQuanTu", "崩拳·突", "special"),
            new BuffMeta(BuffBengQuanJieMai, "BengQuanJieMai", "崩拳·截脉", "special"),
            new BuffMeta(BuffBengQuanCunJin, "BengQuanCunJin", "崩拳·寸劲", "special"),
            new BuffMeta(BuffBengQuanJiangLong, "BengQuanJiangLong", "崩拳·降龙", "special"),
            new BuffMeta(BuffBengQuanShanJi, "BengQuanShanJi", "崩拳·闪击", "special"),
            new BuffMeta(BuffBengQuanJingChu, "BengQuanJingChu", "崩拳·惊触", "special"),
            new BuffMeta(BuffBengQuanShuangYing, "BengQuanShuangYing", "崩拳·双影", "special"),
            new BuffMeta(BuffBengQuanFanXuan, "BengQuanFanXuan", "崩拳·反旋", "special"),
            new BuffMeta(BuffBengQuanDuoXing, "BengQuanDuoXing", "崩拳·夺星", "special"),
            new BuffMeta(BuffBengQuanFuHu, "BengQuanFuHu", "崩拳·伏虎", "special"),
            new BuffMeta(BuffBengQuanQiJing, "BengQuanQiJing", "崩拳·起劲", "special"),
            new BuffMeta(BuffCeMaYangBian, "CeMaYangBian", "马牌·策马扬鞭", "special"),
            new BuffMeta(BuffZouMaGuanHuaSelf, "ZouMaGuanHuaSelf", "马牌·走马观花(自伤)", "special"),
            new BuffMeta(BuffZouMaGuanHuaEnemy, "ZouMaGuanHuaEnemy", "马牌·走马观花(敌伤)", "special"),
            new BuffMeta(BuffLongMaJingShen, "LongMaJingShen", "马牌·龙马精神", "special"),
            new BuffMeta(BuffShiYu, "ShiYu", "粽子·食欲", "special"),
            new BuffMeta(BuffShiZhi, "ShiZhi", "粽子·食滞", "special"),
            new BuffMeta(BuffXiaCiJiaShengMingDuoJia, "XiaCiJiaShengMingDuoJia", "下次加生命多加", "special"),
            new BuffMeta(BuffJianShuiZongTian, "JianShuiZongTian", "粽子·碱水粽(甜)", "special"),
            new BuffMeta(BuffDouShaZong, "DouShaZong", "粽子·豆沙粽", "special"),
            new BuffMeta(BuffXianGuoBaoZong, "XianGuoBaoZong", "粽子·鲜果宝粽", "special"),
            new BuffMeta(BuffDanHuangZong, "DanHuangZong", "粽子·蛋黄粽", "special"),
            new BuffMeta(BuffXianDanHuangZong, "XianDanHuangZong", "粽子·咸蛋黄粽", "special"),
            new BuffMeta(BuffWuMiZong, "WuMiZong", "粽子·乌米粽", "special"),
            new BuffMeta(BuffMeiHuaZong, "MeiHuaZong", "粽子·梅花粽", "special"),
            new BuffMeta(BuffJianShuiZongXian, "JianShuiZongXian", "粽子·碱水粽(咸)", "special"),
            new BuffMeta(BuffZongZiShiLian, "ZongZiShiLian", "粽子·粽子试炼", "special"),
            new BuffMeta(BuffAiCao, "AiCao", "粽子·艾草", "special"),
            new BuffMeta(BuffTianSuiZong, "TianSuiZong", "粽子·天髓粽", "special"),
            new BuffMeta(BuffJinQiZong, "JinQiZong", "粽子·锦旗粽", "special"),
            new BuffMeta(BuffWanXiangJianShuiZong, "WanXiangJianShuiZong", "粽子·万象碱水粽", "special"),
            // 原版常用持续心法
            new BuffMeta(BuffYunJianRouXin, "YunJianRouXin", "云剑柔心", "sustain"),
            new BuffMeta(BuffJuLingXinFa, "JuLingXinFa", "聚灵心法", "sustain"),
            new BuffMeta(BuffShuiYueJianZhen, "ShuiYueJianZhen", "水月剑阵", "sustain"),
            new BuffMeta(BuffJingQiXinFa, "JingQiXinFa", "静气心法", "sustain"),
            new BuffMeta(BuffMeiKaiErDu, "MeiKaiErDu", "梅开二度", "sustain"),
            new BuffMeta(BuffYiHuaJieMu, "YiHuaJieMu", "移花接木", "sustain"),
            new BuffMeta(BuffFanZhenXinFa, "FanZhenXinFa", "反震心法", "sustain"),
            new BuffMeta(BuffLeiTingXinFa, "LeiTingXinFa", "雷霆心法", "sustain"),
            new BuffMeta(BuffYinFuYuJian, "YinFuYuJian", "音符玉简(虚弱/破绽%)", "sustain"),
            new BuffMeta(BuffWanNengJian, "WanNengJian", "万能剑", "sustain"),
            new BuffMeta(BuffSuoYouPaiShiZuoYunJian, "SuoYouPaiShiZuoYunJian", "所有牌视作云剑", "sustain"),
            new BuffMeta(BuffXiaoYaoXinFa, "XiaoYaoXinFa", "逍遥心法", "sustain")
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
                || k == ActDirectDamage || k == ActLoseHpMaxHp || k == ActCardAtkMod
                || k == ActStatAlias || k == ActCostSub || k == ActAddTrigger
                || k == ActDamageReduce || k == ActActivateNextWuXing || k == ActActivateUnattackedWuXing
                || k == ActMaxHp || k == ActTiPo || k == ActMaxTiPo
                || k == ActBuff || k == ActRemoveBuff || k == ActTransferBuff
                || k == ActCleanseDebuff || k == ActHalveDebuffs
                || k == ActActionAgain || k == ActActionAgainCap
                || k == ActSkipTurn || k == ActSkipNextCard || k == ActJumpSlot
                || k == ActReverseOrder || k == ActSwapCards || k == ActDebuffPotency
                || k == ActAddXingWei || k == ActUpgradeDeckCard
                || k == ActSpend || k == ActRepeat || k == ActGrowth
                || k == ActEnchantNext || k == ActEnchantNextAttack || k == ActIf)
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

        public static string NormalizeArithOp(string op)
        {
            if (op == ArithSub || op == ArithMul || op == ArithDiv) return op;
            return ArithAdd;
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

        public static string NormalizeTransferMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return TransferSpecific;
            string s = mode.Trim().ToLowerInvariant();
            if (s == TransferSpecific || s == TransferOneDebuff || s == TransferAllDebuffs) return s;
            return TransferSpecific;
        }

        public static string NormalizePotencyTarget(string target)
        {
            if (string.Equals(target, PotencyPoZhan, StringComparison.OrdinalIgnoreCase)) return PotencyPoZhan;
            return PotencyXuRuo;
        }

        public static string NormalizeScope(string scope)
        {
            if (string.Equals(scope, ScopeTurn, StringComparison.OrdinalIgnoreCase)) return ScopeTurn;
            return ScopeBattle;
        }

        public static string NormalizeSwapMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return SwapNext;
            string s = mode.Trim().ToLowerInvariant();
            if (s == SwapNext || s == SwapPrev || s == SwapFirstLast || s == SwapCustom) return s;
            return SwapNext;
        }

        public static string NormalizeJumpMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return JumpToSlot;
            string s = mode.Trim().ToLowerInvariant();
            if (s == JumpToSlot || s == JumpPrev || s == JumpNext || s == JumpKeyword) return s;
            return JumpToSlot;
        }

        public static string NormalizeWaiveTarget(string target)
        {
            if (string.IsNullOrEmpty(target)) return WaiveAnima;
            string s = target.Trim().ToLowerInvariant();
            if (s == WaiveAnima || s == WaiveHp || s == WaiveCardConsume || s == WaiveAllCosts) return s;
            return WaiveAnima;
        }

        public static string NormalizeReplaceSource(string src)
        {
            if (string.IsNullOrEmpty(src)) return RepDef;
            string s = src.Trim().ToLowerInvariant();
            if (s == RepDef || s == RepAnima || s == RepTiPo || s == RepMaxHp
                || s == RepBuff || s == RepDebuffAny || s == RepHeal || s == RepPlayCard)
                return s;
            return RepDef;
        }

        public static string NormalizeReplaceMode(string mode)
        {
            if (string.Equals(mode, RepModeConvertExtra, StringComparison.OrdinalIgnoreCase)) return RepModeConvertExtra;
            return RepModeReplace;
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
                || s == ScaleSelfMaxHp || s == ScaleEnemyMaxHp
                || s == ScaleSelfLostHp || s == ScaleEnemyLostHp
                || s == ScaleSelfTiPo || s == ScaleSelfTiPoMax || s == ScaleEnemyTiPo
                || s == ScaleMaxHpDiff || s == ScaleHpDiff || s == ScaleTiPoDiff
                || s == ScaleSelfDebuffCount || s == ScaleEnemyDebuffCount
                || s == ScaleSelfDebuffTypes || s == ScaleEnemyDebuffTypes || s == ScaleBothDebuffCount
                || s == ScaleWuXingActiveCount
                || s == ScaleSelfZongZiCount || s == ScaleEnemyZongZiCount
                || s == ScaleSlotIndex || s == ScaleTurnNumber
                || s == ScaleLastDelta || s == ScaleGrowth || s == ScalePlayCount
                || s == ScaleKeywordPlayed || s == ScaleUniqueKeywordPlayed || s == ScaleDeckKeyword)
            {
                return s;
            }
            return ScaleNone;
        }

        public static string NormalizeConditionKind(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return CondAlways;
            string k = kind.Trim().ToLowerInvariant();
            if (k == CondAlways || k == CondLianYun || k == CondXianJi || k == CondXianShou
                || k == CondHouZhao || k == CondXingWei
                || k == CondSlotOdd || k == CondSlotEven || k == CondSlotIndexCmp
                || k == CondTurnCmp || k == CondNeighborName
                || k == CondWuXingActive || k == CondWounded || k == CondLastDeltaCmp
                || k == CondSelfBuffCmp || k == CondEnemyBuffCmp
                || k == CondSelfStatCmp || k == CondEnemyStatCmp
                || k == CondGuaChance || k == CondFormulaCmp)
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
                || s == StatDebuffCount || s == StatDebuffTypes
                || s == StatWuXingCount || s == StatZongZiCount)
            {
                return s;
            }
            return StatHp;
        }

        public static string NormalizeTiming(string timing)
        {
            if (string.IsNullOrEmpty(timing)) return TrigTurnStart;
            string t = timing.Trim().ToLowerInvariant();
            if (t == TrigTurnStart || t == TrigTurnStartAfterDef || t == TrigTurnEnd || t == TrigOnHit
                || t == TrigOnWound || t == TrigOnDefLoss || t == TrigOnGain || t == TrigEnemyOnGain
                || t == TrigBeforeAttacked || t == TrigBeforeCard || t == TrigAfterCard
                || t == TrigEnemyBeforeCard || t == TrigEnemyAfterCard)
            {
                return t;
            }
            return TrigTurnStart;
        }

        public static int NormalizeNativeSubcategory(int subcat)
        {
            if (subcat == SubcatZhuanHuan || subcat == SubcatTianZong || subcat == SubcatXianZong
                || subcat == SubcatRongHui || subcat == SubcatMaCard)
            {
                return subcat;
            }
            return SubcatFollowVisual;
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

        public static string ReplaceSourceDisplay(string src, int buffId, string filterName)
        {
            if (src == RepAnima) return "获得灵气";
            if (src == RepTiPo) return "增加体魄";
            if (src == RepMaxHp) return "增加生命上限";
            if (src == RepBuff) return "获得[" + GetBuffDisplayName(buffId) + "]";
            if (src == RepDebuffAny) return "受到任意负面状态";
            if (src == RepHeal) return "恢复生命";
            if (src == RepPlayCard)
            {
                return string.IsNullOrEmpty(filterName) ? "打出任意牌" : ("打出「" + filterName + "」");
            }
            return "获得防御";
        }

        public static string WaiveTargetDisplay(string target)
        {
            if (target == WaiveHp) return "生命";
            if (target == WaiveCardConsume) return "此牌（不消耗/不耗尽）";
            if (target == WaiveAllCosts) return "灵气与生命";
            return "灵气";
        }

        public static string PotencyDisplay(string kind)
        {
            return kind == PotencyPoZhan ? "[破绽]" : "[虚弱]";
        }

        public static string ScaleSourceDisplay(string source, int buffId)
        {
            return ScaleSourceDisplay(source, buffId, "");
        }

        public static string ScaleSourceDisplay(string source, int buffId, string filter)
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
            if (source == ScaleEnemyLostHp) return "敌方已损生命";
            if (source == ScaleSelfTiPo) return "自身体魄";
            if (source == ScaleSelfTiPoMax) return "自身体魄上限";
            if (source == ScaleEnemyTiPo) return "敌方体魄";
            if (source == ScaleMaxHpDiff) return "双方生命上限差";
            if (source == ScaleHpDiff) return "双方生命差";
            if (source == ScaleTiPoDiff) return "双方体魄差";
            if (source == ScaleSelfDebuffCount) return "自身负面总层数";
            if (source == ScaleEnemyDebuffCount) return "敌方负面总层数";
            if (source == ScaleSelfDebuffTypes) return "自身负面种类数";
            if (source == ScaleEnemyDebuffTypes) return "敌方负面种类数";
            if (source == ScaleBothDebuffCount) return "双方负面总层数";
            if (source == ScaleWuXingActiveCount) return "已激活五行数";
            if (source == ScaleSelfZongZiCount) return "自身粽子状态数";
            if (source == ScaleEnemyZongZiCount) return "敌方粽子状态数";
            if (source == ScaleSlotIndex) return "当前格号";
            if (source == ScaleTurnNumber) return "当前回合数";
            if (source == ScaleLastDelta) return "上次消耗/变动值";
            if (source == ScaleGrowth) return "本牌[成长]值";
            if (source == ScalePlayCount) return "本牌已打出次数";
            if (source == ScaleKeywordPlayed)
                return string.IsNullOrEmpty(filter) ? "本场已用牌数" : ("用过「" + filter + "」次数");
            if (source == ScaleUniqueKeywordPlayed)
                return string.IsNullOrEmpty(filter) ? "本场用过不同牌种数" : ("用过不同「" + filter + "」种数");
            if (source == ScaleDeckKeyword)
                return string.IsNullOrEmpty(filter) ? "卡组牌数" : ("卡组「" + filter + "」牌数");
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
            if (stat == StatDebuffCount) return "负面总层数";
            if (stat == StatDebuffTypes) return "负面种类数";
            if (stat == StatWuXingCount) return "激活五行数";
            if (stat == StatZongZiCount) return "粽子状态数";
            return "生命";
        }

        public static string TimingDisplay(string timing)
        {
            return TimingDisplay(timing, "");
        }

        public static string TimingDisplay(string timing, string filterName)
        {
            string cardTag = string.IsNullOrEmpty(filterName) ? "任意牌" : ("「" + filterName + "」牌");
            if (timing == TrigTurnStartAfterDef) return "回合开始防减半后";
            if (timing == TrigTurnEnd) return "每回合结束时";
            if (timing == TrigOnHit) return "每次受伤时";
            if (timing == TrigOnWound) return "每次[击伤]时";
            if (timing == TrigOnDefLoss) return "失去防御时";
            if (timing == TrigOnGain) return string.IsNullOrEmpty(filterName) ? "获得增益时" : ("获得「" + filterName + "」时");
            if (timing == TrigEnemyOnGain) return string.IsNullOrEmpty(filterName) ? "对方获得增益时" : ("对方获得「" + filterName + "」时");
            if (timing == TrigBeforeAttacked) return "被攻击前";
            if (timing == TrigBeforeCard) return "使用" + cardTag + "时";
            if (timing == TrigAfterCard) return string.IsNullOrEmpty(filterName) ? "每次出牌后" : ("使用" + cardTag + "后");
            if (timing == TrigEnemyBeforeCard) return "敌方使用" + cardTag + "时";
            if (timing == TrigEnemyAfterCard) return string.IsNullOrEmpty(filterName) ? "敌方每次出牌后" : ("敌方使用" + cardTag + "后");
            return "每回合开始时";
        }
    }
}
