using System.Collections.Generic;
using ArenaCardDiy.Core;
using CardDiy.Core;
using Xunit;
using Yx.ModSdk.Testing;

namespace ArenaCardDiy.Tests
{
    sealed class FakeBattleState : IBattleEffectState, IBattleEffectSink
    {
        public int SelfHp = 40;
        public int SelfMaxHp = 50;
        public int SelfDef = 0;
        public int SelfAnima = 2;
        public int SelfTiPo = 0;
        public int SelfTiPoMax = 100;
        public int EnemyHp = 30;
        public int EnemyMaxHp = 40;
        public int EnemyDef = 4;
        public int EnemyAnima = 1;
        public int EnemyTiPo = 0;
        public int EnemyTiPoMax = 100;

        public bool LianYun;
        public bool XianJi = true;
        public bool XianShou = true;
        public bool HouZhao;
        public bool XingWei;
        public int SlotIndex = 1;
        public int TurnNumber = 1;
        public string PrevCardName = "";
        public string NextCardName = "";
        public string NextSkippedCardName = "";
        public int NextSkippedCardStar = 0;
        public string LastSkippedCardName = "";
        public bool WoundedThisCard;
        public int LastDelta;
        public int GrowthValue;
        public int PlayCount = 1;
        public int NextPercentRoll = 10;
        public int NextRangeRoll = -1;
        public readonly Queue<int> RangeRollQueue = new Queue<int>();
        public int LastRollMin;
        public int LastRollMax;

        public readonly Dictionary<int, int> SelfBuffs = new Dictionary<int, int>();
        public readonly Dictionary<int, int> EnemyBuffs = new Dictionary<int, int>();
        public readonly Dictionary<string, int> KeywordPlays = new Dictionary<string, int>();
        public readonly Dictionary<string, int> UniqueKeywordPlays = new Dictionary<string, int>();
        public readonly Dictionary<string, int> DeckKeywords = new Dictionary<string, int>();
        public int LastCardAttackedSelf = -1;
        public int LastCardAttackedEnemy = -1;
        public int RecentUnattackedSelf = 0;
        public int RecentUnattackedEnemy = 0;
        public int TurnAttackCountSelf = 0;
        public int TurnAttackCountEnemy = 0;
        public int TurnPlayCountSelf = 1;
        public int TurnPlayCountEnemy = 0;
        public int PrevTurnDefGainedSelf = 0;
        public int PrevTurnDefGainedEnemy = 0;
        public int EnchantGap;
        public int SimulatedExtraQiShiBonus;
        public int SimulatedUnattackedWuXingCount;
        public int ActivatedUnattackedWuXingCalls;
        public string LastAddXingWeiMode = "";
        public readonly List<string> NoOverflowDefLogs = new List<string>();
        public readonly List<List<EffectStep>> RegisteredEnchantSteps = new List<List<EffectStep>>();
        public readonly List<List<EffectStep>> RegisteredTimedTriggerSteps = new List<List<EffectStep>>();
        public readonly List<List<EffectStep>> RegisteredAttackEnchantOnHitSteps = new List<List<EffectStep>>();
        public readonly List<string> RegisteredAliases = new List<string>();
        public readonly List<string> RegisteredCostSubs = new List<string>();
        public readonly List<string> RegisteredTimedTriggers = new List<string>();
        public readonly List<string> RegisteredDamageReduces = new List<string>();
        public int ActivatedNextWuXingCount;
        public int DealtDamageEnemy;
        public int DealtDamageSelf;
        public bool GrantedActionAgain;
        public int SelfActionAgainCapDelta;
        public int EnemyActionAgainCapDelta;
        public bool LastActionAgainCapTurnOnly;
        public int SkippedTurnsSelf;
        public int SkippedTurnsEnemy;
        public int SkippedCardsSelf;
        public int SkippedCardsEnemy;
        public string LastJumpLog = "";
        public bool ReversedSelf;
        public bool ReversedEnemy;
        public string LastSwapLog = "";
        public readonly List<string> PotencyLogs = new List<string>();
        public bool AddedXingWei;
        public int UpgradedDeckCards;
        public int CleansedSelf;
        public int CleansedEnemy;
        public readonly List<string> RegisteredEnchants = new List<string>();
        public readonly List<string> RegisteredAttackEnchants = new List<string>();

        public int GetHp(bool enemy) { return enemy ? EnemyHp : SelfHp; }
        public int GetMaxHp(bool enemy) { return enemy ? EnemyMaxHp : SelfMaxHp; }
        public int GetDef(bool enemy) { return enemy ? EnemyDef : SelfDef; }
        public int GetAnima(bool enemy) { return enemy ? EnemyAnima : SelfAnima; }
        public int GetTiPo(bool enemy) { return enemy ? EnemyTiPo : SelfTiPo; }
        public int GetTiPoMax(bool enemy) { return enemy ? EnemyTiPoMax : SelfTiPoMax; }

        public int GetBuff(bool enemy, int buffId)
        {
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            int v;
            return dict.TryGetValue(buffId, out v) ? v : 0;
        }

        public int GetDebuffCount(bool enemy)
        {
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            int total = 0;
            foreach (KeyValuePair<int, int> kv in dict)
            {
                if (EffectCatalog.IsDebuff(kv.Key) && kv.Value > 0) total += kv.Value;
            }
            return total;
        }

        public int GetDebuffTypeCount(bool enemy)
        {
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            int types = 0;
            foreach (KeyValuePair<int, int> kv in dict)
            {
                if (EffectCatalog.IsDebuff(kv.Key) && kv.Value > 0) types++;
            }
            return types;
        }

        public int GetWuXingActiveCount()
        {
            int count = 0;
            int[] ids = new int[] { 237, 238, 239, 240, 241 };
            for (int i = 0; i < ids.Length; i++)
            {
                if (GetBuff(false, ids[i]) > 0) count++;
            }
            return count;
        }

        public int GetZongZiCount(bool enemy)
        {
            int count = 0;
            for (int i = 0; i < EffectCatalog.ZongZiBuffIds.Length; i++)
            {
                if (GetBuff(enemy, EffectCatalog.ZongZiBuffIds[i]) > 0) count++;
            }
            return count;
        }

        public bool IsLianYun() { return LianYun; }
        public bool IsXianJi() { return XianJi; }
        public bool IsXianShou() { return XianShou; }
        public bool IsHouZhao() { return HouZhao; }
        public bool IsXingWei() { return XingWei; }
        public int GetSlotIndex() { return SlotIndex; }
        public int GetTurnNumber() { return TurnNumber; }
        public string GetNeighborCardName(bool next) { return next ? NextCardName : PrevCardName; }
        public bool MatchesNeighbor(bool next, string keyword)
        {
            string n = GetNeighborCardName(next) ?? "";
            return !string.IsNullOrEmpty(keyword) && n.IndexOf(keyword, System.StringComparison.Ordinal) >= 0;
        }
        public string GetLastSkippedCardName() { return LastSkippedCardName ?? ""; }
        public bool IsWuXingActive(int buffId) { return GetBuff(false, buffId) > 0; }
        public bool HasWoundedThisCard() { return WoundedThisCard; }
        public int GetLastDelta() { return LastDelta; }
        public int GetGrowthValue() { return GrowthValue; }
        public int GetPlayCount() { return PlayCount; }
        public int GetKeywordPlayedCount(bool enemy, string filterName)
        {
            string key = (enemy ? "enemy:" : "self:") + (filterName ?? "");
            int v;
            return KeywordPlays.TryGetValue(key, out v) ? v : 0;
        }
        public int GetUniqueKeywordPlayedCount(bool enemy, string filterName)
        {
            string key = (enemy ? "enemy:" : "self:") + (filterName ?? "");
            int v;
            return UniqueKeywordPlays.TryGetValue(key, out v) ? v : 0;
        }
        public int GetDeckKeywordCount(bool enemy, string filterName)
        {
            string key = (enemy ? "enemy:" : "self:") + (filterName ?? "");
            int v;
            return DeckKeywords.TryGetValue(key, out v) ? v : 0;
        }
        public int GetLastPlayedCardAttacked(bool enemy) { return enemy ? LastCardAttackedEnemy : LastCardAttackedSelf; }
        public int GetRecentUnattackedCount(bool enemy, int lookback) { return enemy ? RecentUnattackedEnemy : RecentUnattackedSelf; }
        public int GetTurnAttackCount(bool enemy) { return enemy ? TurnAttackCountEnemy : TurnAttackCountSelf; }
        public int GetTurnPlayCount(bool enemy) { return enemy ? TurnPlayCountEnemy : TurnPlayCountSelf; }
        public int GetPrevTurnDefGained(bool enemy) { return enemy ? PrevTurnDefGainedEnemy : PrevTurnDefGainedSelf; }
        public int GetEnchantGap() { return EnchantGap; }

        public int RollRandomPercent(bool useGuaXiang)
        {
            if (useGuaXiang && GetBuff(false, EffectCatalog.BuffGuaXiang) > 0)
            {
                ModifyBuff(false, EffectCatalog.BuffGuaXiang, -1);
                ModifyBuff(false, EffectCatalog.BuffGuaXiangShengXiaoCiShu, 1);
                return 0;
            }
            return NextPercentRoll;
        }

        public int RollRandomRange(int minInclusive, int maxInclusive)
        {
            LastRollMin = minInclusive;
            LastRollMax = maxInclusive;
            if (RangeRollQueue.Count > 0)
            {
                int q = RangeRollQueue.Dequeue();
                if (q < minInclusive) q = minInclusive;
                if (q > maxInclusive) q = maxInclusive;
                return q;
            }
            if (NextRangeRoll >= 0) return NextRangeRoll;
            return maxInclusive;
        }

        public int ApplyDef(bool enemy, int delta)
        {
            if (enemy) EnemyDef += delta; else SelfDef += delta;
            return delta > 0 ? delta : 0;
        }

        public void ApplyAnima(bool enemy, int delta)
        {
            if (enemy) EnemyAnima += delta; else SelfAnima += delta;
        }

        public void ApplyHeal(bool enemy, int amount)
        {
            if (enemy) EnemyHp = EnemyHp + amount > EnemyMaxHp ? EnemyMaxHp : EnemyHp + amount;
            else SelfHp = SelfHp + amount > SelfMaxHp ? SelfMaxHp : SelfHp + amount;
        }

        public void ApplyDirectDamage(bool enemy, int amount)
        {
            if (enemy) EnemyHp -= amount; else SelfHp -= amount;
        }

        public void ApplyDealDamage(bool enemy, int amount)
        {
            if (enemy) { DealtDamageEnemy += amount; EnemyHp -= amount; }
            else { DealtDamageSelf += amount; SelfHp -= amount; }
        }

        public int ApplyLoseHpAndMaxHp(bool enemy, int amount)
        {
            if (amount <= 0) return 0;
            if (enemy) { EnemyHp -= amount; EnemyMaxHp -= amount; }
            else { SelfHp -= amount; SelfMaxHp -= amount; }
            return amount;
        }

        public void ApplyMaxHp(bool enemy, int delta)
        {
            if (enemy) EnemyMaxHp += delta; else SelfMaxHp += delta;
        }

        public void ApplyTiPo(bool enemy, int delta)
        {
            if (enemy) EnemyTiPo += delta; else SelfTiPo += delta;
        }

        public void ApplyMaxTiPo(bool enemy, int delta)
        {
            if (enemy) EnemyTiPoMax += delta; else SelfTiPoMax += delta;
        }

        public void ModifyBuff(bool enemy, int buffId, int delta)
        {
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            int cur = GetBuff(enemy, buffId) + delta;
            if (cur <= 0) dict.Remove(buffId);
            else dict[buffId] = cur;
        }

        public int ModifyBuffNoOverflowDef(bool enemy, int buffId, int delta)
        {
            NoOverflowDefLogs.Add((enemy ? "enemy:" : "self:") + buffId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":+" + delta.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (buffId <= 0 || delta <= 0) return 0;
            int totalDelta = delta;
            if (!enemy && buffId == EffectCatalog.BuffQiShi && SimulatedExtraQiShiBonus > 0)
            {
                totalDelta += SimulatedExtraQiShiBonus;
            }
            if (buffId == EffectCatalog.BuffQiShi)
            {
                int cap = GetBuff(enemy, 298);
                if (cap <= 0) cap = 6;
                int cur = GetBuff(enemy, buffId);
                int next = cur + totalDelta;
                if (next > cap)
                {
                    int overflow = next - cap;
                    Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
                    dict[buffId] = cap;
                    return overflow;
                }
                ModifyBuff(enemy, buffId, totalDelta);
                return 0;
            }
            ModifyBuff(enemy, buffId, totalDelta);
            return 0;
        }

        public void RemoveBuff(bool enemy, int buffId)
        {
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            dict.Remove(buffId);
        }

        public int TransferBuff(bool toEnemy, string mode, int buffId, int amount)
        {
            bool fromEnemy = !toEnemy;
            int moved = 0;
            if (mode == EffectCatalog.TransferAllDebuffs)
            {
                for (int i = 0; i < EffectCatalog.DebuffIds.Length; i++)
                {
                    int id = EffectCatalog.DebuffIds[i];
                    int cur = GetBuff(fromEnemy, id);
                    if (cur <= 0) continue;
                    RemoveBuff(fromEnemy, id);
                    ModifyBuff(toEnemy, id, cur);
                    moved += cur;
                }
                return moved;
            }
            if (mode == EffectCatalog.TransferOneDebuff)
            {
                int rem = amount <= 0 ? 1 : amount;
                for (int i = 0; i < EffectCatalog.DebuffIds.Length && rem > 0; i++)
                {
                    int id = EffectCatalog.DebuffIds[i];
                    int cur = GetBuff(fromEnemy, id);
                    if (cur <= 0) continue;
                    int take = cur < rem ? cur : rem;
                    ModifyBuff(fromEnemy, id, -take);
                    ModifyBuff(toEnemy, id, take);
                    moved += take;
                    rem -= take;
                }
                return moved;
            }
            int have = GetBuff(fromEnemy, buffId);
            if (have <= 0) return 0;
            int mv = (amount <= 0 || amount >= have) ? have : amount;
            ModifyBuff(fromEnemy, buffId, -mv);
            ModifyBuff(toEnemy, buffId, mv);
            return mv;
        }

        public int CleanseDebuff(bool enemy, int count)
        {
            int before = GetDebuffCount(enemy);
            if (enemy) CleansedEnemy += count; else CleansedSelf += count;
            Dictionary<int, int> dict = enemy ? EnemyBuffs : SelfBuffs;
            var toRemove = new List<int>();
            foreach (KeyValuePair<int, int> kv in dict)
            {
                if (EffectCatalog.IsDebuff(kv.Key)) toRemove.Add(kv.Key);
            }
            for (int i = 0; i < toRemove.Count; i++) dict.Remove(toRemove[i]);
            return before - GetDebuffCount(enemy);
        }

        public int HalveDebuffs(bool enemy)
        {
            int total = 0;
            for (int i = 0; i < EffectCatalog.DebuffIds.Length; i++)
            {
                int id = EffectCatalog.DebuffIds[i];
                int cur = GetBuff(enemy, id);
                if (cur <= 0) continue;
                int rm = (cur + 1) / 2;
                ModifyBuff(enemy, id, -rm);
                total += rm;
            }
            return total;
        }

        public int SpendResource(string resource, int buffId, int amount, bool exact)
        {
            int have = 0;
            if (resource == EffectCatalog.ResAnima) have = SelfAnima;
            else if (resource == EffectCatalog.ResTiPo) have = SelfTiPo;
            else if (resource == EffectCatalog.ResHp) have = SelfHp;
            else if (resource == EffectCatalog.ResDef) have = SelfDef;
            else have = GetBuff(false, buffId);

            int toSpend;
            if (exact)
            {
                if (have < amount) return -1;
                toSpend = amount;
            }
            else
            {
                if (have <= 0) return 0;
                toSpend = (amount <= 0 || amount >= have) ? have : amount;
            }

            if (resource == EffectCatalog.ResAnima) SelfAnima -= toSpend;
            else if (resource == EffectCatalog.ResTiPo) SelfTiPo -= toSpend;
            else if (resource == EffectCatalog.ResHp) SelfHp -= toSpend;
            else if (resource == EffectCatalog.ResDef) SelfDef -= toSpend;
            else
            {
                ModifyBuff(false, buffId, -toSpend);
                if (buffId == EffectCatalog.BuffGuaXiang)
                    ModifyBuff(false, EffectCatalog.BuffGuaXiangShengXiaoCiShu, toSpend);
            }
            return toSpend;
        }

        public void SetLastDelta(int delta) { LastDelta = delta; }
        public void AddGrowth(int delta) { GrowthValue += delta; }
        public void RegisterEnchantNext(string filterName, int count, bool passThroughLianBeng, bool beforeCard, List<EffectStep> steps)
        {
            string tag = (filterName ?? "") + ":" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (passThroughLianBeng ? "pt" : "no") + (beforeCard ? ":pre" : "");
            RegisteredEnchants.Add(tag);
            RegisteredEnchantSteps.Add(steps ?? new List<EffectStep>());
        }

        public void RegisterEnchantNextAttack(int count, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, string filterName, bool passThroughLianBeng, ValueExpr bonusExpr, List<EffectStep> onHitSteps)
        {
            string fTag = string.IsNullOrEmpty(filterName) ? "" : (":" + filterName + (bonusExpr != null ? ":dyn" : ""));
            RegisteredAttackEnchants.Add(
                count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + bonusDamage.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + (ignoreDef ? "ign" : "def") + ":"
                + (onHitSteps != null ? onHitSteps.Count : 0).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + fTag);
            RegisteredAttackEnchantOnHitSteps.Add(onHitSteps ?? new List<EffectStep>());
        }

        public void RegisterStatAlias(bool enemy, string sourceStat, int targetBuffId, int durationTurns)
        {
            RegisteredAliases.Add((enemy ? "enemy:" : "self:") + sourceStat + "->" + targetBuffId + ":" + durationTurns);
        }

        public void RegisterCostSub(string filterName, string resource, int buffId, int costAmount, int durationTurns)
        {
            RegisteredCostSubs.Add((filterName ?? "") + ":" + resource + ":" + buffId + ":" + costAmount + ":" + durationTurns);
        }

        public void RegisterTimedTrigger(string timing, string filterName, int threshold, int durationTurns, int maxTriggers, int seedDelta, string sharedKey, List<EffectStep> steps)
        {
            string extra = (maxTriggers > 0 || seedDelta > 0 || !string.IsNullOrEmpty(filterName))
                ? (":" + (filterName ?? "") + ":m" + maxTriggers + ":s" + seedDelta)
                : "";
            if (!string.IsNullOrEmpty(sharedKey))
            {
                extra += ":k=" + sharedKey;
            }
            RegisteredTimedTriggers.Add(timing + ":" + threshold + ":" + durationTurns + ":" + (steps != null ? steps.Count : 0) + extra);
            RegisteredTimedTriggerSteps.Add(steps ?? new List<EffectStep>());
        }

        public void RegisterDamageReduce(bool enemy, int charges, int reduceAmount, int durationTurns)
        {
            RegisteredDamageReduces.Add((enemy ? "enemy:" : "self:") + charges + "x-" + reduceAmount + ":" + durationTurns);
        }

        public void ActivateNextWuXing() { ActivatedNextWuXingCount++; }
        public int ActivateUnattackedWuXing()
        {
            ActivatedUnattackedWuXingCalls++;
            return SimulatedUnattackedWuXingCount;
        }

        public void GrantActionAgain() { GrantedActionAgain = true; }
        public void ModifyActionAgainCap(bool enemy, int delta, bool turnOnly)
        {
            if (enemy) EnemyActionAgainCapDelta += delta; else SelfActionAgainCapDelta += delta;
            LastActionAgainCapTurnOnly = turnOnly;
        }
        public void SkipTurn(bool enemy, int turns) { if (enemy) SkippedTurnsEnemy += turns; else SkippedTurnsSelf += turns; }
        public int SkipNextCard(bool enemy, int count)
        {
            if (enemy) SkippedCardsEnemy += count; else SkippedCardsSelf += count;
            LastSkippedCardName = NextSkippedCardName ?? "";
            return NextSkippedCardStar;
        }
        public void JumpToSlot(bool enemy, string mode, int slotOrCount, string filterName)
        {
            LastJumpLog = (enemy ? "enemy" : "self") + ":" + mode + ":" + slotOrCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (filterName ?? "");
        }
        public void ReversePlayOrder(bool enemy) { if (enemy) ReversedEnemy = true; else ReversedSelf = true; }
        public void SwapCards(bool enemy, string mode, int gridA, int gridB)
        {
            LastSwapLog = (enemy ? "enemy" : "self") + ":" + mode + ":" + gridA + ":" + gridB;
        }
        public void AddDebuffPotency(bool enemy, string debuffKind, int deltaPct)
        {
            PotencyLogs.Add((enemy ? "enemy" : "self") + ":" + debuffKind + ":" + deltaPct.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        public void AddXingWei(string mode)
        {
            AddedXingWei = true;
            LastAddXingWeiMode = string.IsNullOrEmpty(mode) ? "self" : mode;
        }
        public void UpgradeDeckCard(int count) { UpgradedDeckCards += count; }
    }

    public class ArenaCardDiyTests
    {
        [Fact]
        public void RuntimeId_RoundTrips_AllThreeStars()
        {
            var card = new PlayableCard();
            card.RuntimeBaseId = PlayableCard.BaseIdStart + 7;

            int lv1 = card.GetRuntimeCardId(1);
            int lv2 = card.GetRuntimeCardId(2);
            int lv3 = card.GetRuntimeCardId(3);

            Assert.Equal(77000008, lv1);
            Assert.Equal(77010008, lv2);
            Assert.Equal(77020008, lv3);

            Assert.True(PlayableCard.IsCustomCardId(lv1));
            Assert.True(PlayableCard.IsCustomCardId(lv2));
            Assert.True(PlayableCard.IsCustomCardId(lv3));
            Assert.False(PlayableCard.IsCustomCardId(1000001));
            Assert.False(PlayableCard.IsCustomCardId(99000216));

            Assert.Equal(card.RuntimeBaseId, PlayableCard.ExtractBaseId(lv3));
            Assert.Equal(1, PlayableCard.ExtractStar(lv1));
            Assert.Equal(2, PlayableCard.ExtractStar(lv2));
            Assert.Equal(3, PlayableCard.ExtractStar(lv3));
        }

        [Fact]
        public void BidirectionalJson_CompatibleWith_CardDiyV4_And_V2AdvancedBlocks()
        {
            var lib = new PlayableCardLibrary();
            lib.EnsureDefaultCards();
            PlayableCard orig = lib.GetAt(0);
            orig.Visual.SkinQuality = DiySkinQuality.XianPin;
            orig.Visual.ArtImagePath = "hero_sword.png";
            orig.Visual.AnimaCost = 1;
            orig.Visual.AnimaCostLv2 = 2;
            orig.Visual.AnimaCostLv3 = 0;

            // 加入 v2 进阶积木：动态段数 + 双倍气势 + 消耗卦象 + 下张牌附魔 + 持续修改器
            orig.Effects.Lv2.OnPlay.Clear();
            var advAtk = EffectStep.Attack(8, 1, true);
            advAtk.QiShiMult = 2;
            advAtk.JianYiMult = 2;
            advAtk.CountExpr = new ValueExpr { Base = 1, ScaleSource = EffectCatalog.ScaleSelfTiPo, ScaleNumerator = 1, ScaleDenominator = 20 };
            orig.Effects.Lv2.OnPlay.Add(advAtk);

            var enc = new EffectStep { Kind = EffectCatalog.ActEnchantNext, FilterName = "崩拳", Count = 2 };
            enc.ThenSteps.Add(EffectStep.Def(5));
            orig.Effects.Lv2.OnPlay.Add(enc);

            orig.Effects.Lv2.Modifiers.Add(new StatModifierHook { TargetKind = EffectCatalog.ModTiPo, Bonus = 1 });
            orig.Effects.Lv2.Modifiers.Add(new StatModifierHook { TargetKind = EffectCatalog.ModBuff, BuffId = EffectCatalog.BuffQiShi, Bonus = 2 });

            string exported = PlayableCardJson.SerializeCard(orig, true);

            // 1. CardDiy 必须无损读回全部卡面外观字段
            DiyJsonImportResult cardDiyParsed = DiyCardJson.Deserialize(exported);
            Assert.True(cardDiyParsed.Ok, cardDiyParsed.Error);
            Assert.Single(cardDiyParsed.Cards);
            Assert.Equal(orig.Visual.Name, cardDiyParsed.Cards[0].Name);
            Assert.Equal(DiySkinQuality.XianPin, cardDiyParsed.Cards[0].SkinQuality);
            Assert.Equal("hero_sword.png", cardDiyParsed.Cards[0].ArtImagePath);
            Assert.Equal(2, cardDiyParsed.Cards[0].AnimaCostLv2);

            // 2. PlayableCardJson 完整还原全部 v2 字段
            PlayableJsonImportResult fullParsed = PlayableCardJson.Deserialize(exported);
            Assert.True(fullParsed.Ok, fullParsed.Error);
            PlayableCard restored = fullParsed.Cards[0];
            Assert.Equal(orig.RuntimeBaseId, restored.RuntimeBaseId);
            Assert.Equal(2, restored.Effects.Lv2.OnPlay[0].QiShiMult);
            Assert.Equal(2, restored.Effects.Lv2.OnPlay[0].JianYiMult);
            Assert.NotNull(restored.Effects.Lv2.OnPlay[0].CountExpr);
            Assert.Equal(EffectCatalog.ScaleSelfTiPo, restored.Effects.Lv2.OnPlay[0].CountExpr.ScaleSource);
            Assert.Equal("崩拳", restored.Effects.Lv2.OnPlay[1].FilterName);
            Assert.Equal(2, restored.Effects.Lv2.Modifiers.Count);
            Assert.Equal(EffectCatalog.BuffQiShi, restored.Effects.Lv2.Modifiers[1].BuffId);
        }

        [Fact]
        public void SyncFromCardDiyJson_PreservesEffectsAndStableRuntimeId()
        {
            var card1 = new DiyCard();
            card1.Id = "diy_a";
            card1.Name = "初始剑";
            card1.AnimaCost = 1;
            card1.DescLv1 = "旧描述";
            string pack1 = DiyCardJson.SerializePack(new List<DiyCard> { card1 }, false);

            var lib = new PlayableCardLibrary();
            CardDiySyncReport r1 = lib.SyncFromCardDiyJson(pack1);
            Assert.True(r1.Ok);
            Assert.Equal(1, r1.Added);
            Assert.Equal(0, r1.Updated);

            PlayableCard synced = lib.GetAt(0);
            int assignedBaseId = synced.RuntimeBaseId;
            Assert.True(assignedBaseId >= PlayableCard.BaseIdStart);

            synced.Effects.Lv1.OnPlay.Add(EffectStep.Attack(15, 2, true));

            card1.Name = "进阶剑";
            card1.SkinQuality = DiySkinQuality.YiHua;
            var card2 = new DiyCard();
            card2.Id = "diy_b";
            card2.Name = "新灵丹";
            string pack2 = DiyCardJson.SerializePack(new List<DiyCard> { card1, card2 }, false);

            CardDiySyncReport r2 = lib.SyncFromCardDiyJson(pack2);
            Assert.True(r2.Ok);
            Assert.Equal(1, r2.Updated);
            Assert.Equal(1, r2.Added);
            Assert.Equal(2, lib.Count);

            PlayableCard after = lib.GetAt(0);
            Assert.Equal("进阶剑", after.Visual.Name);
            Assert.Equal(DiySkinQuality.YiHua, after.Visual.SkinQuality);
            Assert.Equal(assignedBaseId, after.RuntimeBaseId);
            Assert.Single(after.Effects.Lv1.OnPlay);
            Assert.Equal(15, after.Effects.Lv1.OnPlay[0].Amount.Base);
            Assert.True(after.Effects.Lv1.OnPlay[0].IgnoreDef);
        }

        [Fact]
        public void StarFallback_AutomaticallyFallsBackToLowerConfiguredStar()
        {
            var eff = new CardGameplayEffects();
            eff.Lv1.OnPlay.Add(EffectStep.Attack(10, 1, false));
            // Lv2 与 Lv3 均为空

            int resolved;
            StarEffectPlan p3 = eff.ResolvePlanForStar(3, out resolved);
            Assert.Equal(1, resolved);
            Assert.Single(p3.OnPlay);
            Assert.Equal(10, p3.OnPlay[0].Amount.Base);

            // 若给 Lv2 单独配了效果，3 级应优先回退到 Lv2
            eff.Lv2.OnPlay.Add(EffectStep.Attack(15, 1, false));
            StarEffectPlan p3b = eff.ResolvePlanForStar(3, out resolved);
            Assert.Equal(2, resolved);
            Assert.Equal(15, p3b.OnPlay[0].Amount.Base);
        }

        [Fact]
        public void EffectEvaluator_SpendGuaXiang_ExactAndUpTo_WithLastDelta()
        {
            var state = new FakeBattleState();
            state.SelfBuffs[EffectCatalog.BuffGuaXiang] = 3;

            // 1. 精确消耗 1 层卦象：成功触发 8 攻
            var spendOne = new EffectStep
            {
                Kind = EffectCatalog.ActSpend,
                SpendResource = EffectCatalog.ResBuff,
                BuffId = EffectCatalog.BuffGuaXiang,
                SpendMode = EffectCatalog.SpendExact,
                Amount = ValueExpr.Fixed(1)
            };
            spendOne.ThenSteps.Add(EffectStep.Attack(8, 1, false));

            // 2. 消耗全部剩余卦象（2层），按上次消耗层数每层 +5 攻 = 10 攻
            var spendAll = new EffectStep
            {
                Kind = EffectCatalog.ActSpend,
                SpendResource = EffectCatalog.ResBuff,
                BuffId = EffectCatalog.BuffGuaXiang,
                SpendMode = EffectCatalog.SpendUpTo,
                Amount = ValueExpr.Fixed(0)
            };
            var scaledAtk = EffectStep.Attack(0, 1, false);
            scaledAtk.Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleLastDelta, ScaleNumerator = 5, ScaleDenominator = 1 };
            spendAll.ThenSteps.Add(scaledAtk);

            var attacks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(new List<EffectStep> { spendOne, spendAll }, state, state, op => attacks.Add(op));

            Assert.Equal(2, attacks.Count);
            Assert.Equal(8, attacks[0].Value);
            Assert.Equal(10, attacks[1].Value);
            Assert.Equal(0, state.GetBuff(false, EffectCatalog.BuffGuaXiang));
            Assert.Equal(3, state.GetBuff(false, EffectCatalog.BuffGuaXiangShengXiaoCiShu));
        }

        [Fact]
        public void EffectEvaluator_TiPoScaling_DynamicCount_HalveDebuffs_Repeat_And_Enchant()
        {
            var state = new FakeBattleState();
            state.SelfTiPo = 45;
            state.SelfMaxHp = 120;
            state.EnemyMaxHp = 100; // 生命上限差 = 20
            state.SelfBuffs[EffectCatalog.BuffNeiShang] = 3; // 减半去 2
            state.SelfBuffs[EffectCatalog.BuffPoZhan] = 2;   // 减半去 1 -> 共减少 3 层
            state.NextPercentRoll = 20; // < 30%

            // 猛虎下山模式：负面减半 -> 8攻 + 每减少1层+2攻 (=14攻)，且动态段数 = 1 + floor(体魄/20) = 3段，2倍气势
            var halve = new EffectStep { Kind = EffectCatalog.ActHalveDebuffs, Target = EffectCatalog.TargetSelf };
            var tigerAtk = EffectStep.Attack(8, 1, false);
            tigerAtk.Amount = new ValueExpr { Base = 8, ScaleSource = EffectCatalog.ScaleLastDelta, ScaleNumerator = 2, ScaleDenominator = 1 };
            tigerAtk.CountExpr = new ValueExpr { Base = 1, ScaleSource = EffectCatalog.ScaleSelfTiPo, ScaleNumerator = 1, ScaleDenominator = 20 };
            tigerAtk.QiShiMult = 2;

            // 崩拳·刚劲模式：生命上限差每 4 点加 1 防 (=5防) + 下一张「崩拳」附魔
            var diffDef = EffectStep.Def(0);
            diffDef.Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleMaxHpDiff, ScaleNumerator = 1, ScaleDenominator = 4 };
            var enc = new EffectStep { Kind = EffectCatalog.ActEnchantNext, FilterName = "崩拳", Count = 1 };
            enc.ThenSteps.Add(diffDef.Clone());

            // 五马轰顶模式：重复 3 次，30% 概率 10 攻
            var rep = new EffectStep { Kind = EffectCatalog.ActRepeat, Amount = ValueExpr.Fixed(3) };
            var chance = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondGuaChance, Threshold = 30 } };
            chance.ThenSteps.Add(EffectStep.Attack(10, 1, false));
            rep.ThenSteps.Add(chance);

            // 击伤条件 + 成长
            state.WoundedThisCard = true;
            var woundIf = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWounded } };
            woundIf.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActGrowth, Amount = ValueExpr.Fixed(3) });

            var attacks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(
                new List<EffectStep> { halve, tigerAtk, diffDef, enc, rep, woundIf },
                state,
                state,
                op => attacks.Add(op));

            Assert.Equal(4, attacks.Count); // 1 次猛虎攻(3段) + 3 次重复攻
            Assert.Equal(14, attacks[0].Value);
            Assert.Equal(3, attacks[0].Count);
            Assert.Equal(2, attacks[0].QiShiMult);
            Assert.Equal(10, attacks[1].Value);
            Assert.Equal(5, state.SelfDef);
            Assert.Equal(3, state.GrowthValue);
            Assert.Single(state.RegisteredEnchants);
            Assert.Equal("崩拳:1:pt", state.RegisteredEnchants[0]);
        }

        [Fact]
        public void EffectEvaluator_DynamicScaling_ConsumeSource_And_PostAttackBranch()
        {
            var state = new FakeBattleState();
            state.SelfBuffs[EffectCatalog.BuffJianYi] = 5;
            state.EnemyHp = 22;

            var atk = EffectStep.Attack(6, 1, false);
            atk.Amount.ScaleSource = EffectCatalog.ScaleSelfBuff;
            atk.Amount.ScaleBuffId = EffectCatalog.BuffJianYi;
            atk.Amount.ScaleNumerator = 2;
            atk.Amount.ScaleDenominator = 1;
            atk.Amount.ConsumeSource = true;

            var branch = new EffectStep();
            branch.Kind = EffectCatalog.ActIf;
            branch.Condition.Kind = EffectCatalog.CondEnemyStatCmp;
            branch.Condition.Stat = EffectCatalog.StatHp;
            branch.Condition.Op = EffectCatalog.OpLe;
            branch.Condition.Threshold = 10;
            branch.ThenSteps.Add(EffectStep.ActionAgain());
            branch.ThenSteps.Add(EffectStep.Def(4));
            branch.ElseSteps.Add(EffectStep.Buff(EffectCatalog.TargetEnemy, EffectCatalog.BuffNeiShang, 2));

            var steps = new List<EffectStep> { atk, branch };
            var cursor = new EffectStepCursor(steps);

            ResolvedBattleOp op1 = cursor.NextOp(state, state);
            Assert.NotNull(op1);
            Assert.Equal(EffectCatalog.ActAttack, op1.Kind);
            Assert.Equal(16, op1.Value);
            Assert.Equal(0, state.GetBuff(false, EffectCatalog.BuffJianYi));

            state.EnemyHp -= op1.Value;
            Assert.Equal(6, state.EnemyHp);

            ResolvedBattleOp op2 = cursor.NextOp(state, state);
            Assert.NotNull(op2);
            Assert.Equal(EffectCatalog.ActActionAgain, op2.Kind);
            EffectEvaluator.ApplyNonAttackOp(op2, state);

            ResolvedBattleOp op3 = cursor.NextOp(state, state);
            Assert.NotNull(op3);
            Assert.Equal(EffectCatalog.ActDef, op3.Kind);
            EffectEvaluator.ApplyNonAttackOp(op3, state);

            Assert.Null(cursor.NextOp(state, state));
            Assert.True(state.GrantedActionAgain);
            Assert.Equal(4, state.SelfDef);
            Assert.Equal(0, state.GetBuff(true, EffectCatalog.BuffNeiShang));
        }

        [Fact]
        public void EffectEvaluator_Conditions_And_DescGenerator()
        {
            var state = new FakeBattleState();
            state.LianYun = true;
            state.HouZhao = true;
            state.XingWei = false;
            state.SelfBuffs[EffectCatalog.BuffJiHuoHuoLing] = 1;
            state.NextPercentRoll = 40;

            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondLianYun }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondHouZhao }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondXingWei, Negate = true }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoHuoLing }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondGuaChance, Threshold = 50 }, state));
            Assert.False(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondGuaChance, Threshold = 30 }, state));

            var lib = new PlayableCardLibrary();
            lib.EnsureDefaultCards();
            string desc = EffectDescGenerator.GenerateForStar(lib.GetAt(2).Visual, lib.GetAt(2).Effects, 1);
            Assert.Contains("[持续]", desc);
            Assert.Contains("每回合开始时", desc);
            Assert.Contains("每次受伤时", desc);

            // 同步校验 CardDiy v0.4.3 新规则：
            // 1. 多段固定攻击输出「5×2攻」，仅染攻击数值、段数保持黑字；
            // 2. 防御数值（防+8）不再自动显色；
            // 3. 支持 [耗尽]、自定义加粗彩词条 [#HEX:词条] 与自定义彩字 {#HEX:内容}。
            var card = new PlayableCard();
            card.Visual.AutoColorNumbers = true;
            card.Effects.Lv1.OnPlay.Add(EffectStep.Attack(5, 2, false));
            card.Effects.Lv1.OnPlay.Add(EffectStep.Def(8));
            card.Effects.Lv1.OnPlay.Add(EffectStep.Anima(2));
            string genDesc = EffectDescGenerator.GenerateForStar(card.Visual, card.Effects, 1);
            Assert.Contains("5×2攻", genDesc);
            Assert.Contains("防+8", genDesc);

            card.Visual.DescLv1 = genDesc + "\n[耗尽] [#CF3521:自定义机制] {#6A3AB2:星陨}";
            string rich = DiyRichText.FormatPreviewForStar(card.Visual, 1);
            Assert.Contains("<color=#9D1022>5</color>×2攻", rich);
            Assert.Contains("防+8", rich);
            Assert.DoesNotContain("#9A6212", rich);
            Assert.Contains("灵气+<color=#2C81BF>2</color>", rich);
            Assert.Contains("<b><color=#B21D81>耗尽</color></b>", rich);
            Assert.Contains("<b><color=#CF3521>自定义机制</color></b>", rich);
            Assert.Contains("<color=#6A3AB2>星陨</color>", rich);
        }

        [Fact]
        public void EffectEvaluator_PlanContainsEnemyAttack_DistinguishesCastAndAttackPlans()
        {
            // 1. 纯空 / 纯 Buff / 防御 / 持续 / 修改器 -> 走施法动画
            var emptyPlan = new StarEffectPlan();
            Assert.False(EffectEvaluator.PlanContainsEnemyAttack(emptyPlan));

            var buffPlan = new StarEffectPlan();
            buffPlan.OnPlay.Add(EffectStep.Def(8));
            buffPlan.OnPlay.Add(EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffJianYi, 3));
            buffPlan.Modifiers.Add(new StatModifierHook { TargetKind = EffectCatalog.ModBuff, BuffId = EffectCatalog.BuffQiShi, Bonus = 1 });
            Assert.False(EffectEvaluator.PlanContainsEnemyAttack(buffPlan));

            // 2. 下张牌附魔里含攻击，当前牌本身仍属于非攻击牌 -> 走施法动画
            var enchantPlan = new StarEffectPlan();
            var enchantStep = new EffectStep { Kind = EffectCatalog.ActEnchantNext, Count = 1 };
            enchantStep.ThenSteps.Add(EffectStep.Attack(10, 1, false));
            enchantPlan.OnPlay.Add(enchantStep);
            Assert.False(EffectEvaluator.PlanContainsEnemyAttack(enchantPlan));

            // 3. 仅攻击自身 -> 走施法动画
            var selfAtkPlan = new StarEffectPlan();
            var selfAtk = EffectStep.Attack(4, 1, false);
            selfAtk.Target = EffectCatalog.TargetSelf;
            selfAtkPlan.OnPlay.Add(selfAtk);
            Assert.False(EffectEvaluator.PlanContainsEnemyAttack(selfAtkPlan));

            // 4. 直接对敌攻击 / 条件分支内对敌攻击 -> 走攻击路径
            var directAtkPlan = new StarEffectPlan();
            directAtkPlan.OnPlay.Add(EffectStep.Attack(6, 1, false));
            Assert.True(EffectEvaluator.PlanContainsEnemyAttack(directAtkPlan));

            var condAtkPlan = new StarEffectPlan();
            var ifStep = new EffectStep
            {
                Kind = EffectCatalog.ActIf,
                Condition = new ConditionSpec { Kind = EffectCatalog.CondLianYun }
            };
            ifStep.ElseSteps.Add(EffectStep.Attack(9, 1, false));
            condAtkPlan.OnPlay.Add(ifStep);
            Assert.True(EffectEvaluator.PlanContainsEnemyAttack(condAtkPlan));
        }

        [Fact]
        public void ModLifecycle_TestHost_Hotkeys_And_Persistence()
        {
            using (TestHost host = TestHost.Start(gameVersion: "1.8.0"))
            {
                ArenaCardDiyMod mod = host.Load<ArenaCardDiyMod>("com.cuanbei.arenacarddiy", "0.2.0");
                Assert.NotNull(mod);
                Assert.True(mod.Library.Count >= 3);
                Assert.Equal("F10", mod.Context.Input.GetBinding("openWorkbench"));
                Assert.Equal("CTRL+ALT+5", mod.Context.Input.GetBinding("openCustomGallery"));

                Assert.Equal(1, host.PressHotkey("F10"));
                Assert.Equal(1, host.PressHotkey("CTRL+ALT+5"));
                Assert.Equal(1, mod.ToggleCount);
                Assert.Equal(1, mod.GalleryOpenCount);

                PlayableCard created = mod.Library.CreateNew("测试道友");
                created.Visual.Name = "太虚剑意";
                int savedBaseId = created.RuntimeBaseId;
                mod.SaveLibraryNow();

                string persisted = mod.Context.Data.Get<string>(ArenaCardDiyMod.LibraryDataKey, "");
                Assert.False(string.IsNullOrEmpty(persisted));

                var reloaded = new PlayableCardLibrary();
                Assert.True(reloaded.LoadFromStorageJson(persisted));
                PlayableCard found = reloaded.FindByRuntimeCardId(savedBaseId);
                Assert.NotNull(found);
                Assert.Equal("太虚剑意", found.Visual.Name);
            }
        }

        [Fact]
        public void FormulaEvaluator_And_DualTermArithmetic_SupportsDebuffCountingAndFourOps()
        {
            var state = new FakeBattleState();
            state.EnemyBuffs[EffectCatalog.BuffNeiShang] = 4;
            state.EnemyBuffs[EffectCatalog.BuffXuRuo] = 2;
            state.EnemyBuffs[EffectCatalog.BuffPoZhan] = 3; // 敌负面总层数 = 9，种类数 = 3
            state.SelfBuffs[EffectCatalog.BuffMuCi] = 5;
            state.SelfBuffs[EffectCatalog.BuffWaiShang] = 2; // 己负面总层数 = 2 -> 双方总计 = 11
            state.SlotIndex = 3;
            state.TurnNumber = 4;

            // 1. 高级四则公式：支持 + - * / % () min/max 与单一/全部负面计数及自定义 Buff ID
            int r1;
            Assert.True(FormulaEvaluator.TryEvaluate("(enemy_debuff * 2 + enemy_neishang) / 2 - enemy_debuff_types + self_buff(645)", state, out r1));
            // (9*2 + 4)/2 - 3 + 5 = 11 - 3 + 5 = 13
            Assert.Equal(13, r1);

            int r2;
            Assert.True(FormulaEvaluator.TryEvaluate("min(both_debuff * 3, 25) + max(slot, turn)", state, out r2));
            // min(33, 25) + max(3, 4) = 25 + 4 = 29
            Assert.Equal(29, r2);

            // 除 0 安全不崩
            int r3;
            Assert.True(FormulaEvaluator.TryEvaluate("10 / (enemy_xuruo - 2) + 7", state, out r3));
            Assert.Equal(7, r3);

            // 2. 可视化 ValueExpr 双源四则运算（* 与 - 与 /）
            var mulExpr = new ValueExpr
            {
                Base = 3,
                ScaleOp = EffectCatalog.ArithMul,
                ScaleSource = EffectCatalog.ScaleEnemyDebuffTypes, // 3 * 3 = 9
                ScaleOp2 = EffectCatalog.ArithSub,
                ScaleSource2 = EffectCatalog.ScaleSelfDebuffCount  // 9 - 2 = 7
            };
            Assert.Equal(7, EffectEvaluator.EvaluateValue(mulExpr, state, state));

            var divExpr = new ValueExpr
            {
                Base = 18,
                ScaleOp = EffectCatalog.ArithDiv,
                ScaleSource = EffectCatalog.ScaleEnemyDebuffTypes // 18 / 3 = 6
            };
            Assert.Equal(6, EffectEvaluator.EvaluateValue(divExpr, state, state));
        }

        [Fact]
        public void V3Mechanics_Transfer_Skip_DragonCap_Potency_NextAttack_SpendWaive_And_Swap()
        {
            var state = new FakeBattleState();
            state.SelfBuffs[EffectCatalog.BuffNeiShang] = 3;
            state.SelfBuffs[EffectCatalog.BuffXuRuo] = 2;
            state.SelfBuffs[EffectCatalog.BuffGuaXiang] = 2;
            state.XingWei = true;

            // 1. 转移自身全部负面给敌方，每转移 1 层获得 2 防（共转移 5 层 -> +10 防）
            var transfer = new EffectStep
            {
                Kind = EffectCatalog.ActTransferBuff,
                Target = EffectCatalog.TargetEnemy,
                TransferMode = EffectCatalog.TransferAllDebuffs
            };
            var defScaled = EffectStep.Def(0);
            defScaled.Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleLastDelta, ScaleNumerator = 2 };

            // 2. 七星定魂停止回合 + 跳过敌方下 2 张牌 + 返虚龙再动上限 +1 + 虚弱增强 20% + 反转出牌 + 换位
            var skipTurn = new EffectStep { Kind = EffectCatalog.ActSkipTurn, Target = EffectCatalog.TargetEnemy, Amount = ValueExpr.Fixed(1) };
            var skipCard = new EffectStep { Kind = EffectCatalog.ActSkipNextCard, Target = EffectCatalog.TargetEnemy, Amount = ValueExpr.Fixed(2) };
            var dragonCap = new EffectStep { Kind = EffectCatalog.ActActionAgainCap, Target = EffectCatalog.TargetSelf, Scope = EffectCatalog.ScopeBattle, Amount = ValueExpr.Fixed(1) };
            var potency = new EffectStep { Kind = EffectCatalog.ActDebuffPotency, Target = EffectCatalog.TargetEnemy, PotencyTarget = EffectCatalog.PotencyXuRuo, Amount = ValueExpr.Fixed(20) };
            var reverse = new EffectStep { Kind = EffectCatalog.ActReverseOrder, Target = EffectCatalog.TargetEnemy };
            var swap = new EffectStep { Kind = EffectCatalog.ActSwapCards, Target = EffectCatalog.TargetEnemy, SwapMode = EffectCatalog.SwapCustom, GridA = 1, GridB = 8 };

            // 3. 消耗 2 层卦象但满足「星位」条件免耗 → 卦象仍为 2，且成功分支执行
            var waiveSpend = new EffectStep
            {
                Kind = EffectCatalog.ActSpend,
                SpendResource = EffectCatalog.ResBuff,
                BuffId = EffectCatalog.BuffGuaXiang,
                SpendMode = EffectCatalog.SpendExact,
                Amount = ValueExpr.Fixed(2),
                UseWaiveCondition = true,
                Condition = new ConditionSpec { Kind = EffectCatalog.CondXingWei }
            };
            waiveSpend.ThenSteps.Add(EffectStep.Anima(3));

            // 4. 下一次攻击附带：+6 攻、无视防御、附带内伤
            var nextAtk = new EffectStep
            {
                Kind = EffectCatalog.ActEnchantNextAttack,
                Count = 1,
                Amount = ValueExpr.Fixed(6),
                IgnoreDef = true
            };
            nextAtk.ThenSteps.Add(EffectStep.Buff(EffectCatalog.TargetEnemy, EffectCatalog.BuffNeiShang, 2));

            EffectEvaluator.ExecuteAllSync(
                new List<EffectStep> { transfer, defScaled, skipTurn, skipCard, dragonCap, potency, reverse, swap, waiveSpend, nextAtk },
                state,
                state,
                null);

            Assert.Equal(0, state.GetDebuffCount(false));
            Assert.Equal(5, state.GetDebuffCount(true));
            Assert.Equal(10, state.SelfDef);
            Assert.Equal(1, state.SkippedTurnsEnemy);
            Assert.Equal(2, state.SkippedCardsEnemy);
            Assert.Equal(1, state.SelfActionAgainCapDelta);
            Assert.False(state.LastActionAgainCapTurnOnly);
            Assert.Single(state.PotencyLogs);
            Assert.Equal("enemy:xuruo:20", state.PotencyLogs[0]);
            Assert.True(state.ReversedEnemy);
            Assert.Equal("enemy:custom:1:8", state.LastSwapLog);
            Assert.Equal(2, state.GetBuff(false, EffectCatalog.BuffGuaXiang)); // 免耗保留
            Assert.Equal(5, state.SelfAnima); // 2 + 3
            Assert.Single(state.RegisteredAttackEnchants);
            Assert.Equal("1:6:ign:1", state.RegisteredAttackEnchants[0]);
        }

        [Fact]
        public void V3Conditions_XianJi_XianShou_OddEvenSlot_Turn_And_NeighborName()
        {
            var state = new FakeBattleState();
            state.XianJi = true;
            state.XianShou = false;
            state.SlotIndex = 3; // 奇数格
            state.TurnNumber = 2;
            state.PrevCardName = "崩拳·连";
            state.NextCardName = "云剑·凌波";
            state.SelfBuffs[EffectCatalog.BuffDouShaZong] = 1;
            state.SelfBuffs[EffectCatalog.BuffShiYu] = 2;

            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondXianJi }, state));
            Assert.False(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondXianShou }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondSlotOdd }, state));
            Assert.False(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondSlotEven }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondSlotIndexCmp, Op = EffectCatalog.OpEq, Threshold = 3 }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondTurnCmp, Op = EffectCatalog.OpGe, Threshold = 2 }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondNeighborName, Stat = "prev", TextArg = "崩拳" }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondNeighborName, Stat = "next", TextArg = "云剑" }, state));
            Assert.True(EffectEvaluator.EvaluateCondition(new ConditionSpec { Kind = EffectCatalog.CondSelfStatCmp, Stat = EffectCatalog.StatZongZiCount, Op = EffectCatalog.OpGe, Threshold = 2 }, state));
        }

        [Fact]
        public void V3JsonRoundTrip_And_DescGenerator_CoversOpeningRefineWaiveReplacePotencyExhaustChargeQi()
        {
            var card = new PlayableCard();
            card.RuntimeBaseId = PlayableCard.BaseIdStart + 99;
            card.Visual.Name = "灵植·七星粽马";
            card.Visual.CardType = DiyCardType.Refine;
            card.Effects.AutoGenerateDesc = true;
            card.Effects.NativeSubcategoryOverride = EffectCatalog.SubcatTianZong;

            StarEffectPlan p = card.Effects.Lv1;
            p.ChargeQi = 2;
            p.ExhaustUses = 1;
            p.IsLianBengPassThrough = true;
            p.IsPassiveCard = true;
            p.OnOpening.Add(EffectStep.Anima(2));
            p.OnRefine.Add(EffectStep.Buff(EffectCatalog.TargetEnemy, EffectCatalog.BuffXuRuo, 1));
            p.CostWaives.Add(new CostWaiveRule
            {
                WaiveTarget = EffectCatalog.WaiveAnima,
                Condition = new ConditionSpec { Kind = EffectCatalog.CondXianJi }
            });
            var rep = new EffectReplaceRule
            {
                SourceKind = EffectCatalog.RepBuff,
                SourceBuffId = EffectCatalog.BuffJiaGong,
                Mode = EffectCatalog.RepModeReplace,
                PassiveInDeck = true
            };
            var muciStep = EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffMuCi, 0);
            muciStep.Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleLastDelta };
            rep.Steps.Add(muciStep);
            p.Replaces.Add(rep);
            p.Potencies.Add(new DebuffPotencyRule
            {
                Target = EffectCatalog.TargetEnemy,
                DebuffKind = EffectCatalog.PotencyPoZhan,
                DeltaPct = 25,
                PassiveInDeck = true
            });

            string json = PlayableCardJson.SerializeCard(card, true);

            // 1. CardDiy 依然完全兼容解析
            DiyJsonImportResult diyRes = DiyCardJson.Deserialize(json);
            Assert.True(diyRes.Ok, diyRes.Error);
            Assert.Equal("灵植·七星粽马", diyRes.Cards[0].Name);

            // 2. PlayableCardJson 完整无损还原全部 v3 字段
            PlayableJsonImportResult parsed = PlayableCardJson.Deserialize(json);
            Assert.True(parsed.Ok, parsed.Error);
            PlayableCard restored = parsed.Cards[0];
            Assert.Equal(EffectCatalog.SubcatTianZong, restored.Effects.NativeSubcategoryOverride);
            Assert.Equal(2, restored.Effects.Lv1.ChargeQi);
            Assert.Equal(1, restored.Effects.Lv1.ExhaustUses);
            Assert.True(restored.Effects.Lv1.IsLianBengPassThrough);
            Assert.True(restored.Effects.Lv1.IsPassiveCard);
            Assert.Single(restored.Effects.Lv1.OnOpening);
            Assert.Single(restored.Effects.Lv1.OnRefine);
            Assert.Single(restored.Effects.Lv1.CostWaives);
            Assert.Single(restored.Effects.Lv1.Replaces);
            Assert.Equal(EffectCatalog.BuffMuCi, restored.Effects.Lv1.Replaces[0].Steps[0].BuffId);
            Assert.Single(restored.Effects.Lv1.Potencies);
            Assert.Equal(25, restored.Effects.Lv1.Potencies[0].DeltaPct);

            // 3. 自动描述包含所有新关键字
            string desc = restored.Visual.DescLv1;
            Assert.Contains("[耗尽]", desc);
            Assert.Contains("[蓄灵]+2", desc);
            Assert.Contains("[被动]", desc);
            Assert.Contains("[开局]", desc);
            Assert.Contains("[炼化]", desc);
            Assert.Contains("不消耗灵气", desc);
            Assert.Contains("替换为", desc);
            Assert.Contains("[破绽]效果提升25%", desc);
        }

        [Fact]
        public void V4Features_FusionJsonRoundTrip_KeywordPlayCount_JumpSlot_TriggerFilter_And_BatchDelete()
        {
            // 1. CardDiy v5 两卡融合 + 梦境 + 镜像旋转双向无损互通
            var card = new PlayableCard();
            card.RuntimeBaseId = PlayableCard.BaseIdStart + 120;
            card.Visual.Name = "狂剑·终式";
            card.Visual.CardKind = DiyCardKind.Dream;
            card.Visual.FusionEnabled = true;
            card.Visual.FusionSplitAngle = -15f;
            card.Visual.FusionSplitOffset = 12f;
            card.Visual.ArtCardId = 1000022;
            card.Visual.ArtFlipX = true;
            card.Visual.ArtRotation = 10f;
            card.Visual.ArtBCardId = 1000035;
            card.Visual.ArtBImagePath = "cat_b.png";
            card.Visual.ArtBScale = 1.25f;
            card.Visual.ArtBFlipY = true;
            card.Visual.ArtBRotation = -20f;
            card.Effects.AutoGenerateDesc = true;

            // 狂剑·终式：3攻 + 每用过1次「狂剑」多1攻，段数 = 1 + 用过「狂剑」次数 + 跳至第1张牌 + 原生内伤多触发(590)
            var kjAtk = EffectStep.Attack(3, 1, false);
            kjAtk.Amount = new ValueExpr { Base = 3, ScaleSource = EffectCatalog.ScaleKeywordPlayed, ScaleFilter = "狂剑", ScaleNumerator = 1, ScaleDenominator = 1 };
            kjAtk.CountExpr = new ValueExpr { Base = 1, ScaleSource = EffectCatalog.ScaleKeywordPlayed, ScaleFilter = "狂剑", ScaleNumerator = 1, ScaleDenominator = 1 };
            var jump = new EffectStep { Kind = EffectCatalog.ActJumpSlot, Target = EffectCatalog.TargetSelf, JumpMode = EffectCatalog.JumpToSlot, Amount = ValueExpr.Fixed(1) };
            var ns2 = EffectStep.Buff(EffectCatalog.TargetEnemy, EffectCatalog.BuffNeiShangDuoChuFa, 1);
            card.Effects.Lv1.OnPlay.Add(kjAtk);
            card.Effects.Lv1.OnPlay.Add(jump);
            card.Effects.Lv1.OnPlay.Add(ns2);

            // 持续：使用「猫」牌时加 10 身法
            var catTrig = new TriggerHook { Timing = EffectCatalog.TrigBeforeCard, FilterName = "猫" };
            catTrig.Steps.Add(EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffShenFa, 10));
            card.Effects.Lv1.Triggers.Add(catTrig);

            string json = PlayableCardJson.SerializeCard(card, true);
            DiyJsonImportResult diyParsed = DiyCardJson.Deserialize(json);
            Assert.True(diyParsed.Ok, diyParsed.Error);
            Assert.True(diyParsed.Cards[0].FusionEnabled);
            Assert.True(diyParsed.Cards[0].IsDream);
            Assert.Equal(-15f, diyParsed.Cards[0].FusionSplitAngle);
            Assert.Equal(12f, diyParsed.Cards[0].FusionSplitOffset);
            Assert.Equal(1000035, diyParsed.Cards[0].ArtBCardId);
            Assert.Equal("cat_b.png", diyParsed.Cards[0].ArtBImagePath);
            Assert.True(diyParsed.Cards[0].ArtBFlipY);

            PlayableJsonImportResult parsed = PlayableCardJson.Deserialize(json);
            Assert.True(parsed.Ok, parsed.Error);
            PlayableCard restored = parsed.Cards[0];
            Assert.Equal("狂剑", restored.Effects.Lv1.OnPlay[0].Amount.ScaleFilter);
            Assert.Equal("狂剑", restored.Effects.Lv1.OnPlay[0].CountExpr.ScaleFilter);
            Assert.Equal(EffectCatalog.JumpToSlot, restored.Effects.Lv1.OnPlay[1].JumpMode);
            Assert.Equal("猫", restored.Effects.Lv1.Triggers[0].FilterName);
            Assert.Contains("使用「猫」牌时", restored.Visual.DescLv1);
            Assert.Contains("跳至第1张牌", restored.Visual.DescLv1);
            Assert.Contains("内伤多触发", restored.Visual.DescLv1);

            // 2. 战斗求值：用过 3 次「狂剑」-> 6攻 × 4段 + 跳至第1张 + 敌方内伤多触发+1
            var state = new FakeBattleState();
            state.KeywordPlays["self:狂剑"] = 3;
            var attacks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(restored.Effects.Lv1.OnPlay, state, state, op => attacks.Add(op));
            Assert.Single(attacks);
            Assert.Equal(6, attacks[0].Value);
            Assert.Equal(4, attacks[0].Count);
            Assert.Equal("self:slot:1:", state.LastJumpLog);
            Assert.Equal(1, state.GetBuff(true, EffectCatalog.BuffNeiShangDuoChuFa));

            int fVal;
            Assert.True(FormulaEvaluator.TryEvaluate("3 + kuangjian * 2", state, out fVal));
            Assert.Equal(9, fVal);

            // 3. 批量删除（部分/全选/反选）
            var lib = new PlayableCardLibrary();
            lib.EnsureDefaultCards(); // 3 cards
            string id0 = lib.GetAt(0).Visual.Id;
            string id2 = lib.GetAt(2).Visual.Id;
            int removed = lib.DeleteByVisualIds(new List<string> { id0, id2 });
            Assert.Equal(2, removed);
            Assert.Equal(1, lib.Count);
            Assert.Equal(0, lib.SelectedIndex);
        }

        [Fact]
        public void V050_FiveElementCards_AllFiveEffects_And_JsonRoundTrip()
        {
            // 1. 水灵·天瀑落：灵气+6，水灵：灵气视为水势，持续3回合
            var c1 = new PlayableCard();
            c1.Visual.Name = "水灵·天瀑落";
            c1.Effects.Lv1.OnPlay.Add(EffectStep.Anima(6));
            var c1If = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoShuiLing } };
            c1If.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActStatAlias, Target = EffectCatalog.TargetSelf, SpendResource = EffectCatalog.ResAnima, BuffId = EffectCatalog.BuffShuiShi, DurationTurns = 3 });
            c1.Effects.Lv1.OnPlay.Add(c1If);
            PlayableCard c1Restored = PlayableCardJson.Deserialize(PlayableCardJson.SerializeCard(c1, false)).Cards[0];
            var s1 = new FakeBattleState { SelfAnima = 0 };
            s1.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            EffectEvaluator.ExecuteAllSync(c1Restored.Effects.Lv1.OnPlay, s1, s1, null);
            Assert.Equal(6, s1.SelfAnima);
            Assert.Single(s1.RegisteredAliases);
            Assert.Equal("self:anima->10:3", s1.RegisteredAliases[0]);

            // 2. 木灵·叶绽花：“木灵”牌耗灵气时改为消耗1层加攻，持续3回合；木灵：加至6层加攻
            var c2 = new PlayableCard();
            c2.Visual.Name = "木灵·叶绽花";
            c2.Effects.Lv1.OnPlay.Add(new EffectStep { Kind = EffectCatalog.ActCostSub, FilterName = "木灵", SpendResource = EffectCatalog.ResBuff, BuffId = EffectCatalog.BuffJiaGong, Amount = ValueExpr.Fixed(1), DurationTurns = 3 });
            var c2If = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoMuLing } };
            var raiseJg = EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffJiaGong, 6);
            raiseJg.RaiseTo = true;
            c2If.ThenSteps.Add(raiseJg);
            c2.Effects.Lv1.OnPlay.Add(c2If);
            PlayableCard c2Restored = PlayableCardJson.Deserialize(PlayableCardJson.SerializeCard(c2, false)).Cards[0];
            var s2 = new FakeBattleState();
            s2.SelfBuffs[EffectCatalog.BuffJiHuoMuLing] = 1;
            s2.SelfBuffs[EffectCatalog.BuffJiaGong] = 2;
            EffectEvaluator.ExecuteAllSync(c2Restored.Effects.Lv1.OnPlay, s2, s2, null);
            Assert.Equal(6, s2.GetBuff(false, EffectCatalog.BuffJiaGong));
            Assert.Equal("木灵:buff:2:1:3", s2.RegisteredCostSubs[0]);
            // 已有 8 层加攻时「加至 6 层」不应减少
            s2.SelfBuffs[EffectCatalog.BuffJiaGong] = 8;
            EffectEvaluator.ExecuteAllSync(c2Restored.Effects.Lv1.OnPlay, s2, s2, null);
            Assert.Equal(8, s2.GetBuff(false, EffectCatalog.BuffJiaGong));

            // 3. 火灵·烧云霞：2攻×6 + 木灵(每2张木灵牌多1攻) + 火灵(每2攻改为减对方3生命及上限) + 土灵(每减2生命及上限加1防)
            var c3 = new PlayableCard();
            c3.Visual.Name = "火灵·烧云霞";
            var c3Wood = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoMuLing } };
            c3Wood.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActCardAtkMod, Scope = EffectCatalog.AtkModAdd, Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleDeckKeyword, ScaleFilter = "木灵", ScaleNumerator = 1, ScaleDenominator = 2 } });
            var c3Fire = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoHuoLing } };
            c3Fire.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActCardAtkMod, Scope = EffectCatalog.AtkModConvertHpMax, Count = 2, Amount = ValueExpr.Fixed(3) });
            var c3Earth = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoTuLing } };
            c3Earth.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActDef, Target = EffectCatalog.TargetSelf, Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleLastDelta, ScaleNumerator = 1, ScaleDenominator = 2 } });
            c3.Effects.Lv1.OnPlay.Add(c3Wood);
            c3.Effects.Lv1.OnPlay.Add(c3Fire);
            c3.Effects.Lv1.OnPlay.Add(EffectStep.Attack(2, 6, false));
            c3.Effects.Lv1.OnPlay.Add(c3Earth);
            PlayableCard c3Restored = PlayableCardJson.Deserialize(PlayableCardJson.SerializeCard(c3, false)).Cards[0];

            // 3a. 仅木灵激活（卡组 3 张木灵 -> +1 攻 -> 3攻×6）
            var s3a = new FakeBattleState { EnemyHp = 60, EnemyMaxHp = 60 };
            s3a.SelfBuffs[EffectCatalog.BuffJiHuoMuLing] = 1;
            s3a.DeckKeywords["self:木灵"] = 3;
            var atks3a = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(c3Restored.Effects.Lv1.OnPlay, s3a, s3a, op => atks3a.Add(op));
            Assert.Single(atks3a);
            Assert.Equal(3, atks3a[0].Value);
            Assert.Equal(6, atks3a[0].Count);

            // 3b. 木+火+土三灵全激活（卡组 3 张木灵 -> 3×6=18攻 -> 减27生命及上限 -> 加13防）
            var s3b = new FakeBattleState { EnemyHp = 60, EnemyMaxHp = 60, SelfDef = 0 };
            s3b.SelfBuffs[EffectCatalog.BuffJiHuoMuLing] = 1;
            s3b.SelfBuffs[EffectCatalog.BuffJiHuoHuoLing] = 1;
            s3b.SelfBuffs[EffectCatalog.BuffJiHuoTuLing] = 1;
            s3b.DeckKeywords["self:木灵"] = 3;
            var atks3b = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(c3Restored.Effects.Lv1.OnPlay, s3b, s3b, op => atks3b.Add(op));
            Assert.Empty(atks3b);
            Assert.Equal(33, s3b.EnemyHp);
            Assert.Equal(33, s3b.EnemyMaxHp);
            Assert.Equal(13, s3b.SelfDef);

            // 4. 土灵·聚沙塔：防+12，土灵：每失去3防就造成1伤害，持续4回合
            var c4 = new PlayableCard();
            c4.Visual.Name = "土灵·聚沙塔";
            c4.Effects.Lv1.OnPlay.Add(EffectStep.Def(12));
            var c4If = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoTuLing } };
            var c4Trig = new EffectStep { Kind = EffectCatalog.ActAddTrigger, Timing = EffectCatalog.TrigOnDefLoss, Amount = ValueExpr.Fixed(3), DurationTurns = 4 };
            c4Trig.ThenSteps.Add(new EffectStep { Kind = EffectCatalog.ActDirectDamage, Target = EffectCatalog.TargetEnemy, Scope = EffectCatalog.DmgModeHitDef, Amount = ValueExpr.Fixed(1) });
            c4If.ThenSteps.Add(c4Trig);
            c4.Effects.Lv1.OnPlay.Add(c4If);
            PlayableCard c4Restored = PlayableCardJson.Deserialize(PlayableCardJson.SerializeCard(c4, false)).Cards[0];
            var s4 = new FakeBattleState();
            s4.SelfBuffs[EffectCatalog.BuffJiHuoTuLing] = 1;
            EffectEvaluator.ExecuteAllSync(c4Restored.Effects.Lv1.OnPlay, s4, s4, null);
            Assert.Equal(12, s4.SelfDef);
            Assert.Single(s4.RegisteredTimedTriggers);
            Assert.Equal("on_def_loss:3:4:1", s4.RegisteredTimedTriggers[0]);

            // 5. 金灵·悬铃响：锋锐+7，金灵：自身现有锋锐增加70%
            var c5 = new PlayableCard();
            c5.Visual.Name = "金灵·悬铃响";
            c5.Effects.Lv1.OnPlay.Add(EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffFengRui, 7));
            var c5If = new EffectStep { Kind = EffectCatalog.ActIf, Condition = new ConditionSpec { Kind = EffectCatalog.CondWuXingActive, BuffId = EffectCatalog.BuffJiHuoJinLing } };
            var c5Add = EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffFengRui, 0);
            c5Add.Amount = new ValueExpr { Base = 0, ScaleSource = EffectCatalog.ScaleSelfBuff, ScaleBuffId = EffectCatalog.BuffFengRui, ScaleNumerator = 7, ScaleDenominator = 10 };
            c5If.ThenSteps.Add(c5Add);
            c5.Effects.Lv1.OnPlay.Add(c5If);
            var s5 = new FakeBattleState();
            s5.SelfBuffs[EffectCatalog.BuffJiHuoJinLing] = 1;
            s5.SelfBuffs[EffectCatalog.BuffFengRui] = 3; // 3 + 7 = 10 -> +70% (+7) = 17
            EffectEvaluator.ExecuteAllSync(c5.Effects.Lv1.OnPlay, s5, s5, null);
            Assert.Equal(17, s5.GetBuff(false, EffectCatalog.BuffFengRui));
        }

        [Fact]
        public void V060_NewBlocks_SmartMerge_And_BatchEnable()
        {
            // 1. 智能合并去重 + 保留稳定 RuntimeBaseId + 批量启停
            var lib = new PlayableCardLibrary();
            var seedCard = new PlayableCard();
            seedCard.Visual.Id = "pack_c1";
            seedCard.Visual.Name = "初始测试牌";
            seedCard.Effects.Lv1.OnPlay.Add(EffectStep.Attack(9, 1, false));
            lib.AddCard(seedCard);
            int origBaseId = seedCard.RuntimeBaseId;

            // 导入仅有外观的 CardDiy JSON（同 ID）应更新外观、保留原效果与 RuntimeBaseId
            var diyOnly = new DiyCard { Id = "pack_c1", Name = "更新外观牌", Realm = DiyRealm.HuaShen };
            string diyJson = DiyCardJson.SerializePack(new List<DiyCard> { diyOnly }, false);
            int added, updated;
            PlayableJsonImportResult r1 = lib.ImportJsonWithMode(diyJson, "merge", out added, out updated);
            Assert.True(r1.Ok, r1.Error);
            Assert.Equal(0, added);
            Assert.Equal(1, updated);
            Assert.Equal(1, lib.Count);
            Assert.Equal("更新外观牌", lib.GetAt(0).Visual.Name);
            Assert.Equal(origBaseId, lib.GetAt(0).RuntimeBaseId);
            Assert.Single(lib.GetAt(0).Effects.Lv1.OnPlay);
            Assert.Equal(9, lib.GetAt(0).Effects.Lv1.OnPlay[0].Amount.Base);

            // 批量停用与重新启用
            Assert.Equal(1, lib.SetEnabledByVisualIds(new List<string> { "pack_c1" }, false));
            Assert.False(lib.GetAt(0).EnabledInArena);
            Assert.Equal(1, lib.SetEnabledByVisualIds(new List<string> { "pack_c1" }, true));
            Assert.True(lib.GetAt(0).EnabledInArena);
        }

        [Fact]
        public void V060_Season32Pack_DualCompatible_AllPngsDecodable_And_MechanicsVerified()
        {
            string packDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", "packs", "season_32_cards"));
            string jsonPath = System.IO.Path.Combine(packDir, "season_32_cards.json");
            Assert.True(System.IO.File.Exists(jsonPath), "Missing pack file: " + jsonPath);
            string json = System.IO.File.ReadAllText(jsonPath, System.Text.Encoding.UTF8);

            // 1. CardDiy v4 必须 100% 兼容解析全部 32 张卡面，且全部 32 张 PNG 可被纯托管 PngDecoder 无损解码
            DiyJsonImportResult diyRes = DiyCardJson.Deserialize(json);
            Assert.True(diyRes.Ok, diyRes.Error);
            Assert.Equal(32, diyRes.Cards.Count);
            string imgDir = System.IO.Path.Combine(packDir, "Images");
            for (int i = 0; i < diyRes.Cards.Count; i++)
            {
                string imgName = diyRes.Cards[i].ArtImagePath;
                Assert.False(string.IsNullOrEmpty(imgName));
                string fullImg = System.IO.Path.Combine(imgDir, imgName);
                Assert.True(System.IO.File.Exists(fullImg), "Missing PNG: " + fullImg);
                PngDecodedImage decoded;
                string decErr;
                Assert.True(PngDecoder.Decode(System.IO.File.ReadAllBytes(fullImg), 256, out decoded, out decErr), imgName + ": " + decErr);
                Assert.True(decoded.Width > 0 && decoded.Height > 0);
            }

            // 2. ArenaCardDiy 完整解析 32 张卡并验证重序列化往返一致
            PlayableJsonImportResult parsed = PlayableCardJson.Deserialize(json);
            Assert.True(parsed.Ok, parsed.Error);
            Assert.Equal(32, parsed.Cards.Count);
            var byName = new Dictionary<string, PlayableCard>();
            for (int i = 0; i < parsed.Cards.Count; i++)
            {
                PlayableCard c = parsed.Cards[i];
                Assert.False(c.Effects.Lv1.IsEmpty, c.Visual.Name + " Lv1 empty");
                Assert.False(c.Effects.Lv2.IsEmpty, c.Visual.Name + " Lv2 empty");
                Assert.False(c.Effects.Lv3.IsEmpty, c.Visual.Name + " Lv3 empty");
                byName[c.Visual.Name] = c;
            }
            string roundTrip = PlayableCardJson.SerializePack(parsed.Cards, false);
            PlayableJsonImportResult reParsed = PlayableCardJson.Deserialize(roundTrip);
            Assert.True(reParsed.Ok, reParsed.Error);
            Assert.Equal(32, reParsed.Cards.Count);

            // 3. 逐门派实测代表性复杂卡牌结算数值：
            // 3a. 藏锋剑阵 Lv2：获得2加攻(已有1 -> 3) -> 防+4+3*2=10 -> 与剑阵相邻下回合加10防
            var sCangFeng = new FakeBattleState { PrevCardName = "玄武剑阵" };
            sCangFeng.SelfBuffs[EffectCatalog.BuffJiaGong] = 1;
            EffectEvaluator.ExecuteAllSync(byName["藏锋剑阵"].Effects.Lv2.OnPlay, sCangFeng, sCangFeng, null);
            Assert.Equal(3, sCangFeng.GetBuff(false, EffectCatalog.BuffJiaGong));
            Assert.Equal(10, sCangFeng.SelfDef);
            Assert.Equal(10, sCangFeng.GetBuff(false, EffectCatalog.BuffXiaHuiHeJiaFang));

            // 3b. 云剑·凝霜 Lv1：生命及上限+4、云海+2(原1->3)、连云(3次) -> 造成 2+(3+3)*2 = 14 伤害
            var sNingShuang = new FakeBattleState { SelfHp = 30, SelfMaxHp = 40, EnemyHp = 50, LianYun = true };
            sNingShuang.SelfBuffs[EffectCatalog.BuffLianYun] = 3;
            sNingShuang.SelfBuffs[EffectCatalog.BuffYunHai] = 1;
            EffectEvaluator.ExecuteAllSync(byName["云剑·凝霜"].Effects.Lv1.OnPlay, sNingShuang, sNingShuang, null);
            Assert.Equal(34, sNingShuang.SelfHp);
            Assert.Equal(44, sNingShuang.SelfMaxHp);
            Assert.Equal(14, sNingShuang.DealtDamageEnemy);

            // 3c. 星弈·弃子 Lv3：8攻×2；星位跳过3级「星弈·飞」 -> 加1星力 + 加3灵气
            var sQiZi = new FakeBattleState { XingWei = true, SelfAnima = 1, NextSkippedCardStar = 3, NextSkippedCardName = "星弈·飞" };
            var qiZiAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["星弈·弃子"].Effects.Lv3.OnPlay, sQiZi, sQiZi, op => qiZiAtks.Add(op));
            Assert.Single(qiZiAtks);
            Assert.Equal(8, qiZiAtks[0].Value);
            Assert.Equal(2, qiZiAtks[0].Count);
            Assert.Equal(1, sQiZi.GetBuff(false, EffectCatalog.BuffXingLi));
            Assert.Equal(4, sQiZi.SelfAnima);

            // 3d. 星弈·收官 Lv2：星力=6 -> 生命及上限+20+12=32；星力*5=30 >= 敌血28 -> 挂一次性敌出牌后扣30血触发器
            var sShouGuan = new FakeBattleState { SelfHp = 20, SelfMaxHp = 40, EnemyHp = 28, XingWei = true };
            sShouGuan.SelfBuffs[EffectCatalog.BuffXingLi] = 6;
            EffectEvaluator.ExecuteAllSync(byName["星弈·收官"].Effects.Lv2.OnPlay, sShouGuan, sShouGuan, null);
            Assert.Equal(52, sShouGuan.SelfHp);
            Assert.Equal(72, sShouGuan.SelfMaxHp);
            Assert.Single(sShouGuan.RegisteredTimedTriggers);
            Assert.Contains("enemy_after_card", sShouGuan.RegisteredTimedTriggers[0]);
            Assert.Contains(":m1:s30", sShouGuan.RegisteredTimedTriggers[0]);

            // 3e. 水灵·决堤 Lv1：水势5减半(扣3剩2) -> 14 + 3*4 = 26 攻
            var sJueTi = new FakeBattleState();
            sJueTi.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            sJueTi.SelfBuffs[EffectCatalog.BuffShuiShi] = 5;
            var jueTiAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["水灵·决堤"].Effects.Lv1.OnPlay, sJueTi, sJueTi, op => jueTiAtks.Add(op));
            Assert.Single(jueTiAtks);
            Assert.Equal(26, jueTiAtks[0].Value);
            Assert.Equal(2, sJueTi.GetBuff(false, EffectCatalog.BuffShuiShi));

            // 3f. 金灵·淬寒泉 Lv3 + 水灵·海无涯 Lv2
            var sCuiHan = new FakeBattleState();
            sCuiHan.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["金灵·淬寒泉"].Effects.Lv3.OnPlay, sCuiHan, sCuiHan, null);
            Assert.Single(sCuiHan.RegisteredDamageReduces);
            Assert.Equal("self:3x-5:0", sCuiHan.RegisteredDamageReduces[0]);
            Assert.True(sCuiHan.GrantedActionAgain);

            var sHaiWuYa = new FakeBattleState { SelfAnima = 0 };
            sHaiWuYa.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 4;
            EffectEvaluator.ExecuteAllSync(byName["水灵·海无涯"].Effects.Lv2.OnPlay, sHaiWuYa, sHaiWuYa, null);
            Assert.Equal(6, sHaiWuYa.SelfAnima);
            Assert.Equal(4, sHaiWuYa.GetBuff(false, EffectCatalog.BuffShuiShi));
            Assert.Equal(1, sHaiWuYa.ActivatedNextWuXingCount);

            // 3g. 炼魄掌 Lv1：体魄30/上限25 -> +2体魄=32 -> 耗尽超出7点 -> 回7血、10+7=17攻
            var sLianPo = new FakeBattleState { SelfHp = 30, SelfMaxHp = 60, SelfTiPo = 30, SelfTiPoMax = 25 };
            var lianPoAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["炼魄掌"].Effects.Lv1.OnPlay, sLianPo, sLianPo, op => lianPoAtks.Add(op));
            Assert.Equal(25, sLianPo.SelfTiPo);
            Assert.Equal(37, sLianPo.SelfHp);
            Assert.Single(lianPoAtks);
            Assert.Equal(17, lianPoAtks[0].Value);

            // 3h. 玄气调息 Lv2（偶数格）：气势+3(已有2->5)，自身负面4层 -> 回血 floor((13+4)*(100+50)/100) = 25
            var sXuanQi = new FakeBattleState { SelfHp = 10, SelfMaxHp = 80, SlotIndex = 2 };
            sXuanQi.SelfBuffs[EffectCatalog.BuffQiShi] = 2;
            sXuanQi.SelfBuffs[EffectCatalog.BuffNeiShang] = 4;
            EffectEvaluator.ExecuteAllSync(byName["玄气调息"].Effects.Lv2.OnPlay, sXuanQi, sXuanQi, null);
            Assert.Equal(35, sXuanQi.SelfHp);

            // 3i. 崩拳·气劲 Lv3：灵气7 -> 本牌 14+min(12,14)=26攻 + 下一张崩拳动态攻击附魔
            var sQiJin = new FakeBattleState { SelfAnima = 7 };
            var qiJinAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["崩拳·气劲"].Effects.Lv3.OnPlay, sQiJin, sQiJin, op => qiJinAtks.Add(op));
            Assert.Single(qiJinAtks);
            Assert.Equal(26, qiJinAtks[0].Value);
            Assert.Single(sQiJin.RegisteredAttackEnchants);
            Assert.Contains("崩拳:dyn", sQiJin.RegisteredAttackEnchants[0]);
        }

        [Fact]
        public void V070_NewEnginePrimitives_RoundTrip_And_Evaluation()
        {
            var card = new PlayableCard();
            card.Visual.Name = "v070积木综合测试";

            // 1. ReduceAmount 按量减耗
            card.Effects.Lv1.CostWaives.Add(new CostWaiveRule
            {
                WaiveTarget = EffectCatalog.WaiveAnima,
                Condition = new ConditionSpec { Kind = EffectCatalog.CondLianYun },
                ReduceAmount = new ValueExpr { Formula = "min(self_lianyun, 3)" }
            });

            // 2. ActBuff + RandomMaxExpr
            var rndBuff = EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffXingLi, 1);
            rndBuff.RandomMaxExpr = new ValueExpr { Formula = "3 + last_delta * 2" };
            card.Effects.Lv1.OnPlay.Add(rndBuff);

            // 3. ActBuff + NoOverflowDef
            var qishiNoDef = EffectStep.Buff(EffectCatalog.TargetSelf, EffectCatalog.BuffQiShi, 5);
            qishiNoDef.NoOverflowDef = true;
            card.Effects.Lv1.OnPlay.Add(qishiNoDef);

            // 4. ActAddXingWei(next) + ActActivateUnattackedWuXing
            var xwNext = new EffectStep { Kind = EffectCatalog.ActAddXingWei, Scope = "next" };
            card.Effects.Lv1.OnPlay.Add(xwNext);
            card.Effects.Lv1.OnPlay.Add(new EffectStep { Kind = EffectCatalog.ActActivateUnattackedWuXing });

            // 5. ActEnchantNext(beforeCard=true) + ActAddTrigger(sharedKey)
            var preEnc = new EffectStep { Kind = EffectCatalog.ActEnchantNext, FilterName = "崩拳", Count = 1, PassThroughLianBeng = true, BeforeCard = true };
            preEnc.ThenSteps.Add(EffectStep.Def(4));
            card.Effects.Lv1.OnPlay.Add(preEnc);

            var sharedTrig = new EffectStep { Kind = EffectCatalog.ActAddTrigger, Timing = EffectCatalog.TrigTurnEnd, DurationTurns = 1, MaxTriggers = 1, SharedKey = "test_shared" };
            sharedTrig.ThenSteps.Add(EffectStep.Anima(1));
            card.Effects.Lv1.OnPlay.Add(sharedTrig);

            // JSON 往返无损
            string serialized = PlayableCardJson.SerializeCard(card, false);
            PlayableJsonImportResult re = PlayableCardJson.Deserialize(serialized);
            Assert.True(re.Ok, re.Error);
            PlayableCard restored = re.Cards[0];
            Assert.Single(restored.Effects.Lv1.CostWaives);
            Assert.Equal("min(self_lianyun, 3)", restored.Effects.Lv1.CostWaives[0].ReduceAmount.Formula);
            Assert.Equal("3 + last_delta * 2", restored.Effects.Lv1.OnPlay[0].RandomMaxExpr.Formula);
            Assert.True(restored.Effects.Lv1.OnPlay[1].NoOverflowDef);
            Assert.Equal("next", restored.Effects.Lv1.OnPlay[2].Scope);
            Assert.Equal(EffectCatalog.ActActivateUnattackedWuXing, restored.Effects.Lv1.OnPlay[3].Kind);
            Assert.True(restored.Effects.Lv1.OnPlay[4].BeforeCard);
            Assert.Equal("test_shared", restored.Effects.Lv1.OnPlay[5].SharedKey);

            // 求值验证：LastDelta=2 -> RandomMax=7 -> Roll=7 -> 星力+7；已有4气势+5+额外2(模拟Buff769)=11 -> 上限6溢出5不转防；后1格星位；激活未攻击五行=3
            var st = new FakeBattleState { LastDelta = 2, SimulatedExtraQiShiBonus = 2, SimulatedUnattackedWuXingCount = 3 };
            st.SelfBuffs[EffectCatalog.BuffQiShi] = 4;
            EffectEvaluator.ExecuteAllSync(restored.Effects.Lv1.OnPlay, st, st, null);
            Assert.Equal(1, st.LastRollMin);
            Assert.Equal(7, st.LastRollMax);
            Assert.Equal(7, st.GetBuff(false, EffectCatalog.BuffXingLi));
            Assert.Equal(6, st.GetBuff(false, EffectCatalog.BuffQiShi));
            Assert.Equal(0, st.SelfDef);
            Assert.Equal("next", st.LastAddXingWeiMode);
            Assert.Equal(1, st.ActivatedUnattackedWuXingCalls);
            Assert.Equal(3, st.LastDelta);
            Assert.Single(st.RegisteredEnchants);
            Assert.Equal("崩拳:1:pt:pre", st.RegisteredEnchants[0]);
            Assert.Single(st.RegisteredTimedTriggers);
            Assert.Contains(":k=test_shared", st.RegisteredTimedTriggers[0]);

            // 新公式变量与去重缩放源验证
            st.UniqueKeywordPlays["self:灵剑"] = 4;
            st.LastCardAttackedSelf = 1;
            st.LastCardAttackedEnemy = 0;
            st.RecentUnattackedSelf = 2;
            st.TurnAttackCountSelf = 3;
            st.TurnAttackCountEnemy = 1;
            st.TurnPlayCountSelf = 2;
            st.TurnPlayCountEnemy = 4;
            st.PrevTurnDefGainedSelf = 25;
            st.EnchantGap = 1;
            int fv;
            Assert.True(FormulaEvaluator.TryEvaluate("unique_lingjian + last_card_attacked + enemy_last_card_attacked + recent_unattacked_2", st, out fv));
            Assert.Equal(7, fv);
            Assert.True(FormulaEvaluator.TryEvaluate("turn_attacks * 10 + enemy_turn_attacks + turn_plays + enemy_turn_plays + floor(prev_turn_def_gained / 10) + enchant_gap", st, out fv));
            Assert.Equal(40, fv);
            var scaleExpr = new ValueExpr { ScaleSource = EffectCatalog.ScaleUniqueKeywordPlayed, ScaleFilter = "灵剑", ScaleCap = 3 };
            Assert.Equal(3, EffectEvaluator.EvaluateValue(scaleExpr, st, null));
        }

        [Fact]
        public void V070_New32Cards2Pack_DualCompatible_AllPngsDecodable_And_MechanicsVerified()
        {
            string packDir = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", "packs", "new_32_cards2"));
            string jsonPath = System.IO.Path.Combine(packDir, "new_32_cards2.json");
            Assert.True(System.IO.File.Exists(jsonPath), "Missing pack file: " + jsonPath);
            string json = System.IO.File.ReadAllText(jsonPath, System.Text.Encoding.UTF8);

            // 1. CardDiy v4 无损解析 32 张卡面，且全部 32 张 PNG 通过纯托管 PngDecoder 解码
            DiyJsonImportResult diyRes = DiyCardJson.Deserialize(json);
            Assert.True(diyRes.Ok, diyRes.Error);
            Assert.Equal(32, diyRes.Cards.Count);
            string imgDir = System.IO.Path.Combine(packDir, "Images");
            for (int i = 0; i < diyRes.Cards.Count; i++)
            {
                DiyCard dc = diyRes.Cards[i];
                Assert.Null(dc.Validate());
                string imgName = dc.ArtImagePath;
                Assert.False(string.IsNullOrEmpty(imgName));
                string fullImg = System.IO.Path.Combine(imgDir, imgName);
                Assert.True(System.IO.File.Exists(fullImg), "Missing PNG: " + fullImg);
                PngDecodedImage decoded;
                string decErr;
                Assert.True(PngDecoder.Decode(System.IO.File.ReadAllBytes(fullImg), 256, out decoded, out decErr), imgName + ": " + decErr);
                Assert.Equal(180, decoded.Width);
                Assert.Equal(220, decoded.Height);
            }

            // 2. ArenaCardDiy v3 解析与往返序列化一致，且全部关闭自动描述
            PlayableJsonImportResult parsed = PlayableCardJson.Deserialize(json);
            Assert.True(parsed.Ok, parsed.Error);
            Assert.Equal(32, parsed.Cards.Count);
            var byName = new Dictionary<string, PlayableCard>();
            for (int i = 0; i < parsed.Cards.Count; i++)
            {
                PlayableCard c = parsed.Cards[i];
                Assert.False(c.Effects.AutoGenerateDesc, c.Visual.Name + " autoGenerateDesc should be false");
                Assert.False(c.Effects.Lv1.IsEmpty, c.Visual.Name + " Lv1 empty");
                Assert.False(c.Effects.Lv2.IsEmpty, c.Visual.Name + " Lv2 empty");
                Assert.False(c.Effects.Lv3.IsEmpty, c.Visual.Name + " Lv3 empty");
                byName[c.Visual.Name] = c;
            }
            string roundTrip = PlayableCardJson.SerializePack(parsed.Cards, false);
            PlayableJsonImportResult reParsed = PlayableCardJson.Deserialize(roundTrip);
            Assert.True(reParsed.Ok, reParsed.Error);
            Assert.Equal(32, reParsed.Cards.Count);

            // ── 一、云灵剑宗 ──
            // 云剑·松风 Lv2：防+9；连云上张攻击过 -> +2灵气；未攻击 -> +4剑意
            var sSongFeng1 = new FakeBattleState { LianYun = true, LastCardAttackedSelf = 1, SelfAnima = 1 };
            EffectEvaluator.ExecuteAllSync(byName["云剑·松风"].Effects.Lv2.OnPlay, sSongFeng1, sSongFeng1, null);
            Assert.Equal(9, sSongFeng1.SelfDef);
            Assert.Equal(3, sSongFeng1.SelfAnima);
            Assert.Equal(0, sSongFeng1.GetBuff(false, EffectCatalog.BuffJianYi));

            var sSongFeng2 = new FakeBattleState { LianYun = true, LastCardAttackedSelf = 0, SelfAnima = 1 };
            EffectEvaluator.ExecuteAllSync(byName["云剑·松风"].Effects.Lv2.OnPlay, sSongFeng2, sSongFeng2, null);
            Assert.Equal(9, sSongFeng2.SelfDef);
            Assert.Equal(1, sSongFeng2.SelfAnima);
            Assert.Equal(4, sSongFeng2.GetBuff(false, EffectCatalog.BuffJianYi));

            // 玄鹿灵剑 Lv2：剩余灵气<3 -> 12攻+2灵气；剩余灵气>=3 -> 造成12伤害+3剑气(625)
            var sXuanLu1 = new FakeBattleState { SelfAnima = 2 };
            var xlAtks1 = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["玄鹿灵剑"].Effects.Lv2.OnPlay, sXuanLu1, sXuanLu1, op => xlAtks1.Add(op));
            Assert.Single(xlAtks1);
            Assert.Equal(12, xlAtks1[0].Value);
            Assert.Equal(4, sXuanLu1.SelfAnima);

            var sXuanLu2 = new FakeBattleState { SelfAnima = 3, EnemyHp = 40 };
            var xlAtks2 = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["玄鹿灵剑"].Effects.Lv2.OnPlay, sXuanLu2, sXuanLu2, op => xlAtks2.Add(op));
            Assert.Empty(xlAtks2);
            Assert.Equal(12, sXuanLu2.DealtDamageEnemy);
            Assert.Equal(3, sXuanLu2.GetBuff(false, 625));

            // 狂剑·长啸 Lv2：奇数次狂剑 -> 加12防并再次行动；偶数次 -> 6攻×2+3剑意
            var sChangXiaoOdd = new FakeBattleState();
            sChangXiaoOdd.KeywordPlays["self:狂剑"] = 3;
            EffectEvaluator.ExecuteAllSync(byName["狂剑·长啸"].Effects.Lv2.OnPlay, sChangXiaoOdd, sChangXiaoOdd, null);
            Assert.Equal(12, sChangXiaoOdd.SelfDef);
            Assert.True(sChangXiaoOdd.GrantedActionAgain);

            var sChangXiaoEven = new FakeBattleState();
            sChangXiaoEven.KeywordPlays["self:狂剑"] = 2;
            var cxAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["狂剑·长啸"].Effects.Lv2.OnPlay, sChangXiaoEven, sChangXiaoEven, op => cxAtks.Add(op));
            Assert.Single(cxAtks);
            Assert.Equal(6, cxAtks[0].Value);
            Assert.Equal(2, cxAtks[0].Count);
            Assert.Equal(3, sChangXiaoEven.GetBuff(false, EffectCatalog.BuffJianYi));

            // 悬钟剑阵 Lv3：防+18 + 挂共享键回合末触发器；本回合未攻击时造成等同于当前防的伤害
            var sXuanZhong = new FakeBattleState { TurnAttackCountSelf = 0, EnemyHp = 50 };
            EffectEvaluator.ExecuteAllSync(byName["悬钟剑阵"].Effects.Lv3.OnPlay, sXuanZhong, sXuanZhong, null);
            Assert.Equal(18, sXuanZhong.SelfDef);
            Assert.Single(sXuanZhong.RegisteredTimedTriggers);
            Assert.Contains("turn_end:1:1:1", sXuanZhong.RegisteredTimedTriggers[0]);
            Assert.Contains(":k=xuanzhong_jianzhen", sXuanZhong.RegisteredTimedTriggers[0]);
            EffectEvaluator.ExecuteAllSync(sXuanZhong.RegisteredTimedTriggerSteps[0], sXuanZhong, sXuanZhong, null);
            Assert.Equal(18, sXuanZhong.DealtDamageEnemy);

            // 云剑·惊羽 Lv2：基础3攻×3，连云且前2张均未攻击 -> (3+2)攻×(3+2) = 5攻×5
            var sJingYu = new FakeBattleState { LianYun = true, RecentUnattackedSelf = 2 };
            var jingYuAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["云剑·惊羽"].Effects.Lv2.OnPlay, sJingYu, sJingYu, op => jingYuAtks.Add(op));
            Assert.Single(jingYuAtks);
            Assert.Equal(5, jingYuAtks[0].Value);
            Assert.Equal(5, jingYuAtks[0].Count);

            // 青鹤灵剑 Lv3：用过5种灵剑 -> 最多+3加攻 + 12攻
            var sQingHe = new FakeBattleState();
            sQingHe.UniqueKeywordPlays["self:灵剑"] = 5;
            var qingHeAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["青鹤灵剑"].Effects.Lv3.OnPlay, sQingHe, sQingHe, op => qingHeAtks.Add(op));
            Assert.Equal(3, sQingHe.GetBuff(false, EffectCatalog.BuffJiaGong));
            Assert.Single(qingHeAtks);
            Assert.Equal(12, qingHeAtks[0].Value);

            // 云剑·出岫 Lv2：连云4层 -> 减耗上限3灵气，加3云海 + 23攻
            var sChuXiu = new FakeBattleState { LianYun = true };
            sChuXiu.SelfBuffs[EffectCatalog.BuffLianYun] = 4;
            Assert.Single(byName["云剑·出岫"].Effects.Lv2.CostWaives);
            Assert.Equal(3, EffectEvaluator.EvaluateValue(byName["云剑·出岫"].Effects.Lv2.CostWaives[0].ReduceAmount, sChuXiu, null));
            var chuXiuAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["云剑·出岫"].Effects.Lv2.OnPlay, sChuXiu, sChuXiu, op => chuXiuAtks.Add(op));
            Assert.Equal(3, sChuXiu.GetBuff(false, EffectCatalog.BuffYunHai));
            Assert.Single(chuXiuAtks);
            Assert.Equal(23, chuXiuAtks[0].Value);

            // 山门剑阵 Lv1：奇数格加2灵气+挂耗尽灵气触发器；偶数格防+10、水月(202)+1、下张剑阵再次行动
            var sShanMenOdd = new FakeBattleState { SlotIndex = 1, SelfAnima = 0 };
            EffectEvaluator.ExecuteAllSync(byName["山门剑阵"].Effects.Lv1.OnPlay, sShanMenOdd, sShanMenOdd, null);
            Assert.Equal(2, sShanMenOdd.SelfAnima);
            Assert.Single(sShanMenOdd.RegisteredTimedTriggers);
            Assert.Contains("after_card", sShanMenOdd.RegisteredTimedTriggers[0]);
            Assert.Contains(":耗尽灵气:m1:", sShanMenOdd.RegisteredTimedTriggers[0]);

            var sShanMenEven = new FakeBattleState { SlotIndex = 2 };
            EffectEvaluator.ExecuteAllSync(byName["山门剑阵"].Effects.Lv1.OnPlay, sShanMenEven, sShanMenEven, null);
            Assert.Equal(10, sShanMenEven.SelfDef);
            Assert.Equal(1, sShanMenEven.GetBuff(false, 202));
            Assert.Single(sShanMenEven.RegisteredEnchants);
            Assert.Equal("剑阵:1:no", sShanMenEven.RegisteredEnchants[0]);

            // ── 二、七星阁 ──
            // 一炷幽香 Lv3：灵气+1、敌+1内伤、挂敌加灵触发器(+3内伤)
            var sYouXiang = new FakeBattleState { SelfAnima = 0 };
            EffectEvaluator.ExecuteAllSync(byName["一炷幽香"].Effects.Lv3.OnPlay, sYouXiang, sYouXiang, null);
            Assert.Equal(1, sYouXiang.SelfAnima);
            Assert.Equal(1, sYouXiang.GetBuff(true, EffectCatalog.BuffNeiShang));
            Assert.Single(sYouXiang.RegisteredTimedTriggers);
            Assert.Contains("enemy_on_gain", sYouXiang.RegisteredTimedTriggers[0]);
            Assert.Contains(":anima:m1:", sYouXiang.RegisteredTimedTriggers[0]);
            EffectEvaluator.ExecuteAllSync(sYouXiang.RegisteredTimedTriggerSteps[0], sYouXiang, sYouXiang, null);
            Assert.Equal(4, sYouXiang.GetBuff(true, EffectCatalog.BuffNeiShang));

            // 星弈·扳 Lv2：星力+3；星位反转自身出牌方向 + 后1格成为星位
            var sBan = new FakeBattleState { XingWei = true };
            EffectEvaluator.ExecuteAllSync(byName["星弈·扳"].Effects.Lv2.OnPlay, sBan, sBan, null);
            Assert.Equal(3, sBan.GetBuff(false, EffectCatalog.BuffXingLi));
            Assert.True(sBan.ReversedSelf);
            Assert.Equal("next", sBan.LastAddXingWeiMode);

            // 星弈·倒扑 Lv1：原有5星力，星位失去2星力 -> 随机1~(3+2*2=7)，掷出7 -> 最终星力 3+7=10 + 5攻×2
            var sDaoPu = new FakeBattleState { XingWei = true };
            sDaoPu.SelfBuffs[EffectCatalog.BuffXingLi] = 5;
            sDaoPu.RangeRollQueue.Enqueue(7);
            var daoPuAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["星弈·倒扑"].Effects.Lv1.OnPlay, sDaoPu, sDaoPu, op => daoPuAtks.Add(op));
            Assert.Equal(1, sDaoPu.LastRollMin);
            Assert.Equal(7, sDaoPu.LastRollMax);
            Assert.Equal(10, sDaoPu.GetBuff(false, EffectCatalog.BuffXingLi));
            Assert.Single(daoPuAtks);
            Assert.Equal(5, daoPuAtks[0].Value);
            Assert.Equal(2, daoPuAtks[0].Count);

            // 三更雷 Lv1 (1~12)：连续掷出 12, 12, 6 -> 触发全部 3 次攻击；掷出 5 -> 仅 1 次攻击
            var sSanGeng1 = new FakeBattleState();
            sSanGeng1.RangeRollQueue.Enqueue(12);
            sSanGeng1.RangeRollQueue.Enqueue(12);
            sSanGeng1.RangeRollQueue.Enqueue(6);
            var sgAtks1 = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["三更雷"].Effects.Lv1.OnPlay, sSanGeng1, sSanGeng1, op => sgAtks1.Add(op));
            Assert.Equal(3, sgAtks1.Count);
            Assert.Equal(12, sgAtks1[0].Value);
            Assert.Equal(12, sgAtks1[1].Value);
            Assert.Equal(6, sgAtks1[2].Value);

            var sSanGeng2 = new FakeBattleState();
            sSanGeng2.RangeRollQueue.Enqueue(5);
            var sgAtks2 = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["三更雷"].Effects.Lv1.OnPlay, sSanGeng2, sSanGeng2, op => sgAtks2.Add(op));
            Assert.Single(sgAtks2);
            Assert.Equal(5, sgAtks2[0].Value);

            // 飞蛾扑火 Lv2：星位且敌有5内伤 -> 减3内伤剩2，施加1+3=4外伤 + 4攻×2
            var sFeiE = new FakeBattleState { XingWei = true };
            sFeiE.EnemyBuffs[EffectCatalog.BuffNeiShang] = 5;
            var feiEAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["飞蛾扑火"].Effects.Lv2.OnPlay, sFeiE, sFeiE, op => feiEAtks.Add(op));
            Assert.Equal(2, sFeiE.GetBuff(true, EffectCatalog.BuffNeiShang));
            Assert.Equal(4, sFeiE.GetBuff(true, EffectCatalog.BuffWaiShang));
            Assert.Single(feiEAtks);
            Assert.Equal(4, feiEAtks[0].Value);
            Assert.Equal(2, feiEAtks[0].Count);

            // 长明心法 Lv2：灵气+2 + 持续回合末触发器（有灵气耗1加8血及上限，无灵气加2灵气）
            var sChangMing = new FakeBattleState { SelfHp = 20, SelfMaxHp = 40, SelfAnima = 0 };
            EffectEvaluator.ExecuteAllSync(byName["长明心法"].Effects.Lv2.OnPlay, sChangMing, sChangMing, null);
            Assert.Equal(2, sChangMing.SelfAnima);
            Assert.Single(byName["长明心法"].Effects.Lv2.Triggers);
            EffectEvaluator.ExecuteAllSync(byName["长明心法"].Effects.Lv2.Triggers[0].Steps, sChangMing, sChangMing, null);
            Assert.Equal(1, sChangMing.SelfAnima);
            Assert.Equal(28, sChangMing.SelfHp);
            Assert.Equal(48, sChangMing.SelfMaxHp);

            // 灯花卜吉 Lv2：无卦象加4卦象+1灵气；有卦象耗1卦象加17血及上限并再次行动
            var sDengHua1 = new FakeBattleState { SelfAnima = 0 };
            EffectEvaluator.ExecuteAllSync(byName["灯花卜吉"].Effects.Lv2.OnPlay, sDengHua1, sDengHua1, null);
            Assert.Equal(4, sDengHua1.GetBuff(false, EffectCatalog.BuffGuaXiang));
            Assert.Equal(1, sDengHua1.SelfAnima);
            var sDengHua2 = new FakeBattleState { SelfHp = 20, SelfMaxHp = 40 };
            sDengHua2.SelfBuffs[EffectCatalog.BuffGuaXiang] = 2;
            EffectEvaluator.ExecuteAllSync(byName["灯花卜吉"].Effects.Lv2.OnPlay, sDengHua2, sDengHua2, null);
            Assert.Equal(1, sDengHua2.GetBuff(false, EffectCatalog.BuffGuaXiang));
            Assert.Equal(37, sDengHua2.SelfHp);
            Assert.Equal(57, sDengHua2.SelfMaxHp);
            Assert.True(sDengHua2.GrantedActionAgain);

            // 流萤引路 Lv2：灵气+2 + 先机挂下张牌后反转方向附魔
            var sLiuYing = new FakeBattleState { XianJi = true, SelfAnima = 0 };
            EffectEvaluator.ExecuteAllSync(byName["流萤引路"].Effects.Lv2.OnPlay, sLiuYing, sLiuYing, null);
            Assert.Equal(2, sLiuYing.SelfAnima);
            Assert.Single(sLiuYing.RegisteredEnchants);
            EffectEvaluator.ExecuteAllSync(sLiuYing.RegisteredEnchantSteps[0], sLiuYing, sLiuYing, null);
            Assert.True(sLiuYing.ReversedSelf);

            // ── 三、五行道盟 ──
            // 神机连弩 Lv2：金灵+木灵双激活 -> 注册首次攻击后+5锋锐 + 4攻×3
            var sLianNu = new FakeBattleState();
            sLianNu.SelfBuffs[EffectCatalog.BuffJiHuoJinLing] = 1;
            sLianNu.SelfBuffs[EffectCatalog.BuffJiHuoMuLing] = 1;
            var lianNuAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["神机连弩"].Effects.Lv2.OnPlay, sLianNu, sLianNu, op => lianNuAtks.Add(op));
            Assert.Single(sLianNu.RegisteredAttackEnchants);
            Assert.Single(lianNuAtks);
            Assert.Equal(4, lianNuAtks[0].Value);
            Assert.Equal(3, lianNuAtks[0].Count);
            EffectEvaluator.ExecuteAllSync(sLianNu.RegisteredAttackEnchantOnHitSteps[0], sLianNu, sLianNu, null);
            Assert.Equal(5, sLianNu.GetBuff(false, EffectCatalog.BuffFengRui));

            // 五行更鼓 Lv2：灵气+3，激活3种未攻击五行 -> 4攻×3
            var sGengGu = new FakeBattleState { SelfAnima = 0, SimulatedUnattackedWuXingCount = 3 };
            var gengGuAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["五行更鼓"].Effects.Lv2.OnPlay, sGengGu, sGengGu, op => gengGuAtks.Add(op));
            Assert.Equal(3, sGengGu.SelfAnima);
            Assert.Equal(1, sGengGu.ActivatedUnattackedWuXingCalls);
            Assert.Single(gengGuAtks);
            Assert.Equal(4, gengGuAtks[0].Value);
            Assert.Equal(3, gengGuAtks[0].Count);

            // 土灵·戍楼 Lv2：防+15，土灵挂防减半后触发器；有防则12攻，无防则+9防
            var sShuLou = new FakeBattleState();
            sShuLou.SelfBuffs[EffectCatalog.BuffJiHuoTuLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["土灵·戍楼"].Effects.Lv2.OnPlay, sShuLou, sShuLou, null);
            Assert.Equal(15, sShuLou.SelfDef);
            Assert.Single(sShuLou.RegisteredTimedTriggers);
            Assert.Contains("turn_start_after_def", sShuLou.RegisteredTimedTriggers[0]);
            var shuLouAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(sShuLou.RegisteredTimedTriggerSteps[0], sShuLou, sShuLou, op => shuLouAtks.Add(op));
            Assert.Single(shuLouAtks);
            Assert.Equal(12, shuLouAtks[0].Value);
            sShuLou.SelfDef = 0;
            EffectEvaluator.ExecuteAllSync(sShuLou.RegisteredTimedTriggerSteps[0], sShuLou, sShuLou, null);
            Assert.Equal(9, sShuLou.SelfDef);

            // 木灵·昙花现 Lv1：灵气+1，木灵再动+回合末触发器（攻击4次 -> 回12血；未攻击 -> +2加攻）
            var sTanHua = new FakeBattleState { SelfHp = 20, SelfMaxHp = 50, SelfAnima = 0, TurnAttackCountSelf = 4 };
            sTanHua.SelfBuffs[EffectCatalog.BuffJiHuoMuLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["木灵·昙花现"].Effects.Lv1.OnPlay, sTanHua, sTanHua, null);
            Assert.Equal(1, sTanHua.SelfAnima);
            Assert.True(sTanHua.GrantedActionAgain);
            Assert.Single(sTanHua.RegisteredTimedTriggers);
            EffectEvaluator.ExecuteAllSync(sTanHua.RegisteredTimedTriggerSteps[0], sTanHua, sTanHua, null);
            Assert.Equal(32, sTanHua.SelfHp);
            sTanHua.TurnAttackCountSelf = 0;
            EffectEvaluator.ExecuteAllSync(sTanHua.RegisteredTimedTriggerSteps[0], sTanHua, sTanHua, null);
            Assert.Equal(2, sTanHua.GetBuff(false, EffectCatalog.BuffJiaGong));

            // 火灵·烧连营 Lv2：敌减12血及上限 + 挂敌3次出牌后触发器（敌牌未攻击 -> 再减5血及上限）
            var sLianYing = new FakeBattleState { EnemyHp = 50, EnemyMaxHp = 50, LastCardAttackedEnemy = 0 };
            sLianYing.SelfBuffs[EffectCatalog.BuffJiHuoHuoLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["火灵·烧连营"].Effects.Lv2.OnPlay, sLianYing, sLianYing, null);
            Assert.Equal(38, sLianYing.EnemyHp);
            Assert.Equal(38, sLianYing.EnemyMaxHp);
            Assert.Single(sLianYing.RegisteredTimedTriggers);
            Assert.Contains("enemy_after_card", sLianYing.RegisteredTimedTriggers[0]);
            Assert.Contains(":m3:", sLianYing.RegisteredTimedTriggers[0]);
            EffectEvaluator.ExecuteAllSync(sLianYing.RegisteredTimedTriggerSteps[0], sLianYing, sLianYing, null);
            Assert.Equal(33, sLianYing.EnemyHp);
            Assert.Equal(33, sLianYing.EnemyMaxHp);

            // 土灵·点兵 Lv3：上回合加过35防 -> 追加3次(上限) -> 12攻×5
            var sDianBing = new FakeBattleState { PrevTurnDefGainedSelf = 35 };
            sDianBing.SelfBuffs[EffectCatalog.BuffJiHuoTuLing] = 1;
            var dianBingAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["土灵·点兵"].Effects.Lv3.OnPlay, sDianBing, sDianBing, op => dianBingAtks.Add(op));
            Assert.Single(dianBingAtks);
            Assert.Equal(12, dianBingAtks[0].Value);
            Assert.Equal(5, dianBingAtks[0].Count);

            // 金灵·听风 Lv3：偶数格水势+4，仅水灵激活也满足「金灵或水灵」 -> 挂被攻击前17攻触发器
            var sTingFeng = new FakeBattleState { SlotIndex = 4 };
            sTingFeng.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["金灵·听风"].Effects.Lv3.OnPlay, sTingFeng, sTingFeng, null);
            Assert.Equal(4, sTingFeng.GetBuff(false, EffectCatalog.BuffShuiShi));
            Assert.Single(sTingFeng.RegisteredTimedTriggers);
            Assert.Contains("before_attacked", sTingFeng.RegisteredTimedTriggers[0]);
            var tfAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(sTingFeng.RegisteredTimedTriggerSteps[0], sTingFeng, sTingFeng, op => tfAtks.Add(op));
            Assert.Single(tfAtks);
            Assert.Equal(17, tfAtks[0].Value);

            // 水灵·玉漏 Lv2：水势+3；水灵时水势>=灵气则再次行动，否则加3灵气
            var sYuLou1 = new FakeBattleState { SelfAnima = 3 };
            sYuLou1.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["水灵·玉漏"].Effects.Lv2.OnPlay, sYuLou1, sYuLou1, null);
            Assert.Equal(3, sYuLou1.GetBuff(false, EffectCatalog.BuffShuiShi));
            Assert.True(sYuLou1.GrantedActionAgain);

            var sYuLou2 = new FakeBattleState { SelfAnima = 5 };
            sYuLou2.SelfBuffs[EffectCatalog.BuffJiHuoShuiLing] = 1;
            EffectEvaluator.ExecuteAllSync(byName["水灵·玉漏"].Effects.Lv2.OnPlay, sYuLou2, sYuLou2, null);
            Assert.False(sYuLou2.GrantedActionAgain);
            Assert.Equal(8, sYuLou2.SelfAnima);

            // ── 四、锻玄宗 ──
            // 梅花桩 Lv2：防+7、体魄+2、身法不足5加至5
            var sMeiHua = new FakeBattleState();
            sMeiHua.SelfBuffs[EffectCatalog.BuffShenFa] = 2;
            EffectEvaluator.ExecuteAllSync(byName["梅花桩"].Effects.Lv2.OnPlay, sMeiHua, sMeiHua, null);
            Assert.Equal(7, sMeiHua.SelfDef);
            Assert.Equal(2, sMeiHua.SelfTiPo);
            Assert.Equal(5, sMeiHua.GetBuff(false, EffectCatalog.BuffShenFa));

            // 抱元守一 Lv2：灵气+2 + 持续触发器（灵气>=耗生命则回7血，否则加2灵气）
            var sBaoYuan = new FakeBattleState { SelfHp = 20, SelfMaxHp = 50, SelfAnima = 3, LastDelta = 4 };
            EffectEvaluator.ExecuteAllSync(byName["抱元守一"].Effects.Lv2.OnPlay, sBaoYuan, sBaoYuan, null);
            Assert.Equal(5, sBaoYuan.SelfAnima);
            Assert.Single(byName["抱元守一"].Effects.Lv2.Triggers);
            EffectEvaluator.ExecuteAllSync(byName["抱元守一"].Effects.Lv2.Triggers[0].Steps, sBaoYuan, sBaoYuan, null);
            Assert.Equal(27, sBaoYuan.SelfHp);
            sBaoYuan.SelfAnima = 2;
            sBaoYuan.LastDelta = 4;
            EffectEvaluator.ExecuteAllSync(byName["抱元守一"].Effects.Lv2.Triggers[0].Steps, sBaoYuan, sBaoYuan, null);
            Assert.Equal(4, sBaoYuan.SelfAnima);

            // 铁索缚身 Lv2：灵气+1、自身+2困缚(已有3->5，最多计4层) -> 造成 4*8=32 伤害
            var sTieSuo = new FakeBattleState { SelfAnima = 0, EnemyHp = 50 };
            sTieSuo.SelfBuffs[EffectCatalog.BuffKunFu] = 3;
            EffectEvaluator.ExecuteAllSync(byName["铁索缚身"].Effects.Lv2.OnPlay, sTieSuo, sTieSuo, null);
            Assert.Equal(1, sTieSuo.SelfAnima);
            Assert.Equal(5, sTieSuo.GetBuff(false, EffectCatalog.BuffKunFu));
            Assert.Equal(32, sTieSuo.DealtDamageEnemy);
            // 崩拳·绕桩 Lv2：14攻 + 注册出牌前崩拳附魔（gap=0 -> +3气势；gap=1 -> +3体魄）
            var sRaoZhuang = new FakeBattleState { EnchantGap = 0 };
            var rzAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["崩拳·绕桩"].Effects.Lv2.OnPlay, sRaoZhuang, sRaoZhuang, op => rzAtks.Add(op));
            Assert.Single(rzAtks);
            Assert.Equal(14, rzAtks[0].Value);
            Assert.Single(sRaoZhuang.RegisteredEnchants);
            Assert.Equal("崩拳:1:pt:pre", sRaoZhuang.RegisteredEnchants[0]);
            EffectEvaluator.ExecuteAllSync(sRaoZhuang.RegisteredEnchantSteps[0], sRaoZhuang, sRaoZhuang, null);
            Assert.Equal(3, sRaoZhuang.GetBuff(false, EffectCatalog.BuffQiShi));
            sRaoZhuang.EnchantGap = 2;
            EffectEvaluator.ExecuteAllSync(sRaoZhuang.RegisteredEnchantSteps[0], sRaoZhuang, sRaoZhuang, null);
            Assert.Equal(3, sRaoZhuang.SelfTiPo);

            // 崩拳·换步 Lv3：22攻 + 注册出牌前崩拳附魔（首张 turn_plays==1 -> +10身法；非首张 -> +2加攻）
            var sHuanBu = new FakeBattleState { TurnPlayCountSelf = 1 };
            var hbAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["崩拳·换步"].Effects.Lv3.OnPlay, sHuanBu, sHuanBu, op => hbAtks.Add(op));
            Assert.Single(hbAtks);
            Assert.Equal(22, hbAtks[0].Value);
            Assert.Equal("崩拳:1:pt:pre", sHuanBu.RegisteredEnchants[0]);
            EffectEvaluator.ExecuteAllSync(sHuanBu.RegisteredEnchantSteps[0], sHuanBu, sHuanBu, null);
            Assert.Equal(10, sHuanBu.GetBuff(false, EffectCatalog.BuffShenFa));
            sHuanBu.TurnPlayCountSelf = 2;
            EffectEvaluator.ExecuteAllSync(sHuanBu.RegisteredEnchantSteps[0], sHuanBu, sHuanBu, null);
            Assert.Equal(2, sHuanBu.GetBuff(false, EffectCatalog.BuffJiaGong));

            // 脱枷步 Lv2：3困缚+已有2外伤 -> 转为5外伤 -> 回 min(5,4)*4=16 血 -> 身法+13
            var sTuoJia = new FakeBattleState { SelfHp = 20, SelfMaxHp = 60 };
            sTuoJia.SelfBuffs[EffectCatalog.BuffKunFu] = 3;
            sTuoJia.SelfBuffs[EffectCatalog.BuffWaiShang] = 2;
            EffectEvaluator.ExecuteAllSync(byName["脱枷步"].Effects.Lv2.OnPlay, sTuoJia, sTuoJia, null);
            Assert.Equal(0, sTuoJia.GetBuff(false, EffectCatalog.BuffKunFu));
            Assert.Equal(5, sTuoJia.GetBuff(false, EffectCatalog.BuffWaiShang));
            Assert.Equal(36, sTuoJia.SelfHp);
            Assert.Equal(13, sTuoJia.GetBuff(false, EffectCatalog.BuffShenFa));

            // 旋风连环腿 Lv3：身法10 -> 耗9身法剩1 -> 6攻×(2+3)=6攻×5
            var sXuanFeng = new FakeBattleState();
            sXuanFeng.SelfBuffs[EffectCatalog.BuffShenFa] = 10;
            var xfAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["旋风连环腿"].Effects.Lv3.OnPlay, sXuanFeng, sXuanFeng, op => xfAtks.Add(op));
            Assert.Equal(1, sXuanFeng.GetBuff(false, EffectCatalog.BuffShenFa));
            Assert.Single(xfAtks);
            Assert.Equal(6, xfAtks[0].Value);
            Assert.Equal(5, xfAtks[0].Count);

            // 擎天掌 Lv2：体魄52(+5气势) + 原有4气势 + 额外Buff769(+2气势) = 11，上限6 -> 溢出5点全不转防 -> 14+5*3=29攻
            var sQingTian = new FakeBattleState { SelfTiPo = 52, SelfDef = 0, SimulatedExtraQiShiBonus = 2 };
            sQingTian.SelfBuffs[EffectCatalog.BuffQiShi] = 4;
            var qtAtks = new List<ResolvedBattleOp>();
            EffectEvaluator.ExecuteAllSync(byName["擎天掌"].Effects.Lv2.OnPlay, sQingTian, sQingTian, op => qtAtks.Add(op));
            Assert.Equal(6, sQingTian.GetBuff(false, EffectCatalog.BuffQiShi));
            Assert.Equal(0, sQingTian.SelfDef);
            Assert.Single(qtAtks);
            Assert.Equal(29, qtAtks[0].Value);
        }

        [Fact]
        public void V072_AttackPotency_And_DamageReduceTracker_Regression()
        {
            // 1. 虚弱/破绽自定义倍率注入原生 YinFuYuJian 查询：破绽+20% -> 60%，虚弱-15% -> 25%
            var srcMgr = new object();
            var dstMgr = new object();
            var pot = new AttackPotency(srcMgr, dstMgr, -15, 20);
            pot.Observe(dstMgr, false, true);
            Assert.True(pot.HasRate(dstMgr, false));
            Assert.Equal(60, pot.ReadRate(dstMgr, 0));
            Assert.False(pot.HasRate(dstMgr, false));

            pot.Observe(srcMgr, true, true);
            Assert.True(pot.HasRate(srcMgr, false));
            Assert.Equal(25, pot.ReadRate(srcMgr, 0));

            // 无视虚弱时不得凭空造出虚弱倍率
            pot.Observe(srcMgr, true, true);
            pot.Observe(srcMgr, true, false);
            Assert.False(pot.HasRate(srcMgr, false));

            // 自伤场景下攻防为同一对象，破绽与虚弱两次读取互不干扰，且叠加真实音符玉简(60)
            var selfMgr = new object();
            var selfPot = new AttackPotency(selfMgr, selfMgr, -15, 20);
            selfPot.Observe(selfMgr, false, true);
            Assert.True(selfPot.HasRate(selfMgr, true));
            Assert.Equal(80, selfPot.ReadRate(selfMgr, 60));
            selfPot.Observe(selfMgr, true, true);
            Assert.True(selfPot.HasRate(selfMgr, true));
            Assert.Equal(45, selfPot.ReadRate(selfMgr, 60));

            // 2. 减伤次数盾验收：下 1 次减 3，连续受两次 5 点普通伤害 -> 依次为 2、5
            var defender = new object();
            var tracker = new DamageReduceTracker();
            tracker.Add(defender, 1, 3, 0);
            bool consumed1;
            int dmg1 = tracker.Apply(defender, 5, out consumed1);
            Assert.True(consumed1);
            Assert.Equal(2, dmg1);
            bool consumed2;
            int dmg2 = tracker.Apply(defender, 5, out consumed2);
            Assert.False(consumed2);
            Assert.Equal(5, dmg2);

            // 保底 1 点伤害与限时过期
            tracker.Add(defender, 2, 10, 1);
            bool consumed3;
            Assert.Equal(1, tracker.Apply(defender, 4, out consumed3));
            Assert.True(consumed3);
            Assert.True(tracker.TickTurn(defender));
            bool consumed4;
            Assert.Equal(4, tracker.Apply(defender, 4, out consumed4));
            Assert.False(consumed4);
        }

        [Fact]
        public void V072_ZongZiBuffIds_Excludes394_And_CountsOnlyRealZongZi()
        {
            // 394 在 2026-12-31 新版中为 XiaCiJiaShengMingDuoJia（招式词缀 283），绝不能计入粽子种类
            Assert.DoesNotContain(394, EffectCatalog.ZongZiBuffIds);

            var st = new FakeBattleState();
            st.SelfBuffs[394] = 3;
            Assert.Equal(0, st.GetZongZiCount(false));

            st.SelfBuffs[EffectCatalog.BuffDouShaZong] = 1;
            st.SelfBuffs[EffectCatalog.BuffWuMiZong] = 2;
            Assert.Equal(2, st.GetZongZiCount(false));
        }

        [Fact]
        public void V072_LocalLibraryStore_SubdirIsolation_And_ReadOnlyRecovery_NoRollback()
        {
            string tempRoot = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "ArenaCardDiyStoreTest_" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tempRoot);
            string primaryPath = LocalLibraryStore.ResolvePrimaryPath(tempRoot);
            try
            {
                // 1. 首次保存到独立子目录 CardDiy/ArenaCardDiy/，根目录无任何 .json（避免 ImportLatestJson 误选）
                var lib = new PlayableCardLibrary();
                var c = new PlayableCard();
                c.Visual.Id = "ro_test_1";
                c.Visual.Name = "初始版本";
                lib.AddCard(c);

                string saved1;
                bool rec1;
                string err1;
                Assert.True(LocalLibraryStore.TrySave(tempRoot, lib.ExportAllJson(false), out saved1, out rec1, out err1), err1);
                Assert.False(rec1);
                Assert.Equal(primaryPath, saved1);
                Assert.Empty(System.IO.Directory.GetFiles(tempRoot, "*.json"));

                // 2. 将主存档设为只读后编辑并保存 -> 自动落盘完整恢复副本，重启后无回滚
                System.IO.File.SetAttributes(primaryPath, System.IO.FileAttributes.ReadOnly);
                c.Visual.Name = "只读期间新编辑";
                string saved2;
                bool rec2;
                string err2;
                Assert.True(LocalLibraryStore.TrySave(tempRoot, lib.ExportAllJson(false), out saved2, out rec2, out err2));
                Assert.True(rec2);
                Assert.NotEqual(primaryPath, saved2);
                Assert.True(System.IO.File.Exists(saved2));

                string loadedJson;
                string loadedPath;
                long loadedTicks;
                Assert.True(LocalLibraryStore.TryLoadNewest(tempRoot, out loadedJson, out loadedPath, out loadedTicks));
                Assert.Equal(saved2, loadedPath);
                PlayableJsonImportResult parsed = PlayableCardJson.Deserialize(loadedJson);
                Assert.True(parsed.Ok, parsed.Error);
                Assert.Equal("只读期间新编辑", parsed.Cards[0].Visual.Name);

                // 3. 解除只读后再次保存 -> 写回主存档并清理恢复副本
                System.IO.File.SetAttributes(primaryPath, System.IO.FileAttributes.Normal);
                c.Visual.Name = "恢复正常写入";
                string saved3;
                bool rec3;
                string err3;
                Assert.True(LocalLibraryStore.TrySave(tempRoot, lib.ExportAllJson(false), out saved3, out rec3, out err3), err3);
                Assert.False(rec3);
                Assert.Equal(primaryPath, saved3);
                Assert.False(System.IO.File.Exists(saved2));

                Assert.True(LocalLibraryStore.TryLoadNewest(tempRoot, out loadedJson, out loadedPath, out loadedTicks));
                Assert.Equal(primaryPath, loadedPath);
                Assert.Equal("恢复正常写入", PlayableCardJson.Deserialize(loadedJson).Cards[0].Visual.Name);
            }
            finally
            {
                try
                {
                    if (System.IO.File.Exists(primaryPath))
                        System.IO.File.SetAttributes(primaryPath, System.IO.FileAttributes.Normal);
                    if (System.IO.Directory.Exists(tempRoot))
                        System.IO.Directory.Delete(tempRoot, true);
                }
                catch (System.Exception) { }
            }
        }
    }
}
