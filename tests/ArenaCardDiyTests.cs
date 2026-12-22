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
        public bool WoundedThisCard;
        public int LastDelta;
        public int GrowthValue;
        public int PlayCount = 1;
        public int NextPercentRoll = 10;
        public int NextRangeRoll = -1;

        public readonly Dictionary<int, int> SelfBuffs = new Dictionary<int, int>();
        public readonly Dictionary<int, int> EnemyBuffs = new Dictionary<int, int>();
        public readonly Dictionary<string, int> KeywordPlays = new Dictionary<string, int>();
        public readonly Dictionary<string, int> DeckKeywords = new Dictionary<string, int>();
        public readonly List<string> RegisteredAliases = new List<string>();
        public readonly List<string> RegisteredCostSubs = new List<string>();
        public readonly List<string> RegisteredTimedTriggers = new List<string>();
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
        public int GetDeckKeywordCount(bool enemy, string filterName)
        {
            string key = (enemy ? "enemy:" : "self:") + (filterName ?? "");
            int v;
            return DeckKeywords.TryGetValue(key, out v) ? v : 0;
        }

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
            if (NextRangeRoll >= 0) return NextRangeRoll;
            return maxInclusive;
        }

        public void ApplyDef(bool enemy, int delta)
        {
            if (enemy) EnemyDef += delta; else SelfDef += delta;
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
        public void RegisterEnchantNext(string filterName, int count, bool passThroughLianBeng, List<EffectStep> steps)
        {
            RegisteredEnchants.Add((filterName ?? "") + ":" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (passThroughLianBeng ? "pt" : "no"));
        }

        public void RegisterEnchantNextAttack(int count, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, List<EffectStep> onHitSteps)
        {
            RegisteredAttackEnchants.Add(
                count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + bonusDamage.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":"
                + (ignoreDef ? "ign" : "def") + ":"
                + (onHitSteps != null ? onHitSteps.Count : 0).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public void RegisterStatAlias(bool enemy, string sourceStat, int targetBuffId, int durationTurns)
        {
            RegisteredAliases.Add((enemy ? "enemy:" : "self:") + sourceStat + "->" + targetBuffId + ":" + durationTurns);
        }

        public void RegisterCostSub(string filterName, string resource, int buffId, int costAmount, int durationTurns)
        {
            RegisteredCostSubs.Add((filterName ?? "") + ":" + resource + ":" + buffId + ":" + costAmount + ":" + durationTurns);
        }

        public void RegisterTimedTrigger(string timing, string filterName, int threshold, int durationTurns, List<EffectStep> steps)
        {
            RegisteredTimedTriggers.Add(timing + ":" + threshold + ":" + durationTurns + ":" + (steps != null ? steps.Count : 0));
        }

        public void GrantActionAgain() { GrantedActionAgain = true; }
        public void ModifyActionAgainCap(bool enemy, int delta, bool turnOnly)
        {
            if (enemy) EnemyActionAgainCapDelta += delta; else SelfActionAgainCapDelta += delta;
            LastActionAgainCapTurnOnly = turnOnly;
        }
        public void SkipTurn(bool enemy, int turns) { if (enemy) SkippedTurnsEnemy += turns; else SkippedTurnsSelf += turns; }
        public void SkipNextCard(bool enemy, int count) { if (enemy) SkippedCardsEnemy += count; else SkippedCardsSelf += count; }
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
        public void AddXingWei() { AddedXingWei = true; }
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
            state.SelfBuffs[EffectCatalog.BuffHongZaoZong] = 1;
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
    }
}
