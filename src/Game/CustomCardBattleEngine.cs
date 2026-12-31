#if YX_GAME
using System;
using System.Collections.Generic;
using ArenaCardDiy.Core;
using Proto;
using Yx.ModSdk;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场自定义卡牌实战执行引擎（Steam 27809384）：
    ///   - 开局与被动/炼化体系：
    ///       * BattleExecuter.BeforeBattleStarted(2)          ：重置战局状态、记录先手角色与随机种子；
    ///       * FaZeFunctions.OnBattleStarted(1)               ：激活牌组内被动生效规则 + 执行备战期已炼化自制牌（灵植牌）开局效果；
    ///       * BattleCharacter.TriggerOpening(4)              ：原生亮牌弹框驱动自定义牌 [开局] 积木；
    ///       * ReadyLayer.OnRefineSucceed(1)                  ：零冲突捕获练习场备战期炼化自制牌（按编辑方 UID 独立记忆）。
    ///   - 出牌、免耗、耗尽、附魔与崩拳连传导：
    ///       * CardActionBase.CheckAnima(1)                   ：支持条件免除灵气/生命消耗；
    ///       * CardActionBase.CheckAdjacentEffectsBeforeCard  ：主攻前积木、持续出牌替换、原生攻击/施法动画直通；
    ///       * CardActionBase.CheckAdjacentEffectsAfterCard   ：还原临时配置、主攻后与击伤积木、[耗尽]/免消耗处理、崩拳·连顺延附魔、出牌后触发器；
    ///       * BattleCharacter.CalculateAttack(3) + ApplyDamage(3)：驱动「下一次攻击附带效果」与「虚弱/破绽倍率提升或降低」；
    ///       * BattleCharacter.ModifyBuffValue / OnTurnEnded / AfterHpModifyEffect：驱动回合计数与各时机持续/被动触发器；
    ///       * BattleCharacter.ModifyTiPo / ModifyBuffValue / ModifyDef / ModifyAnima / ModifyMaxHp：驱动持续增益修改器、效果替换器与非攻牌施法哨兵。
    /// </summary>
    public sealed partial class CustomCardBattleEngine
    {
        const int MaxTriggerRecursionDepth = 4;
        const int FallbackCastSentinel = 1999999999;

        sealed class ActiveCardFrame
        {
            public CardActionBase Action;
            public object Execution;
            public BattleCardInfo Slot;
            public BattleCharacter Src;
            public BattleCharacter Dst;
            public CardItem CardItem;
            public CardConfig TouchedConfig;
            public bool PendingRestoreIgnoreDef;
            public int SavedIgnoreDefStacks;
            public bool PendingFallbackCast;
            public StarEffectPlan DeferredNonAttackPlan;
            public string DeferredCardName;
            public int DeferredStar;
            public int DeferredResolvedStar;
            public bool WaiveCardConsume;
            public bool WoundedEnemy;
            public int LastDelta;
            public EffectStepCursor RemainingCursor;
            public BattleEffectAdapter Adapter;
            public int PlaySeq;
            public int BaseCardId;
            public List<EffectStep> PostCardExtraSteps;
        }

        sealed class PendingCostWaive
        {
            public CardActionBase Action;
            public CardConfig Config;
            public bool TouchedAnima;
            public int SavedAnima;
            public bool TouchedHpCost;
            public int SavedHpCost;
            public BattleCharacter SubSrc;
            public string SubResource;
            public int SubBuffId;
            public int SubAmount;
        }

        sealed class PendingOnHitEntry
        {
            public List<EffectStep> Steps;
            public int BaseCardId;
        }

        sealed class CalcAttackFrame
        {
            public BattleCharacter Src;
            public BattleCharacter Dst;
            public bool Wounded;
            public int DamageDealt;
            public bool RestoreIgnoreDef;
            public int SavedIgnoreDef;
            public bool RestoreQiShiMult;
            public int SavedQiShiMult;
            public List<PendingOnHitEntry> PendingOnHit;
        }

        sealed class ActiveTrigger
        {
            public BattleCharacter Owner;
            public string Timing;
            public string FilterName;
            public int MaxTriggers;
            public int TriggeredCount;
            public int RemainingTurns;
            public int Threshold = 1;
            public int Accum;
            public List<EffectStep> Steps;
            public CardItem SourceCardItem;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class ActiveStatAlias
        {
            public object Manager;
            public BattleCharacter Owner;
            public string SourceStat;
            public int TargetBuffId;
            public int RemainingTurns;
        }

        sealed class ActiveCostSub
        {
            public BattleCharacter Owner;
            public string FilterName;
            public string Resource;
            public int BuffId;
            public int CostAmount;
            public int RemainingTurns;
        }

        sealed class ActiveModifier
        {
            public BattleCharacter Owner;
            public string TargetKind;
            public int BuffId;
            public string FilterName;
            public int Bonus;
            public int MaxTriggers;
            public int TriggeredCount;
        }

        sealed class ActiveReplace
        {
            public BattleCharacter Owner;
            public string SourceKind;
            public int SourceBuffId;
            public string FilterName;
            public string Mode;
            public int MaxTriggers;
            public int TriggeredCount;
            public List<EffectStep> Steps;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class PlayedCardRecord
        {
            public BattleCharacter Owner;
            public CardConfig Config;
        }

        sealed class ActivePotency
        {
            public BattleCharacter Owner;
            public string DebuffKind;
            public int DeltaPct;
        }

        sealed class ActiveEnchant
        {
            public BattleCharacter Owner;
            public string FilterName;
            public int RemainingCharges;
            public bool PassThroughLianBeng;
            public List<EffectStep> Steps;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class ActiveAttackEnchant
        {
            public BattleCharacter Owner;
            public int RemainingCharges;
            public int BonusDamage;
            public bool IgnoreDef;
            public int QiShiMult;
            public int JianYiMult;
            public List<EffectStep> OnHitSteps;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class CardProgressEntry
        {
            public BattleCharacter Owner;
            public int BaseCardId;
            public int GrowthValue;
            public int PlayCount;
        }

        sealed class CardItemPlayCounter
        {
            public CardItem Item;
            public int Count;
        }

        sealed class CharacterCounter
        {
            public BattleCharacter Owner;
            public int Value;
        }

        sealed class RefinedRecord
        {
            public string OwnerUid;
            public int RuntimeCardId;
            public string CardName;
            public int Star;
        }

        sealed class BattleRngBox
        {
            public uint State;

            public int NextPercent()
            {
                uint x = State == 0 ? 2463534242u : State;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                State = x;
                return (int)(x % 100u);
            }

            public int NextRange(int minInclusive, int maxInclusive)
            {
                if (maxInclusive <= minInclusive) return minInclusive;
                uint x = State == 0 ? 2463534242u : State;
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                State = x;
                uint span = (uint)(maxInclusive - minInclusive + 1);
                return minInclusive + (int)(x % span);
            }
        }

        sealed partial class BattleEffectAdapter : IBattleEffectState, IBattleEffectSink
        {
            readonly CustomCardBattleEngine _engine;
            readonly BattleCharacter _src;
            readonly BattleCharacter _dst;
            readonly object _execution;
            readonly BattleCardInfo _slot;
            readonly CardItem _cardItem;
            readonly ActiveCardFrame _frame;
            readonly int _baseCardId;
            int _localLastDelta;
            bool _localWounded;

            public BattleEffectAdapter(
                CustomCardBattleEngine engine,
                BattleCharacter src,
                BattleCharacter dst,
                CardActionBase action,
                CardItem cardItem,
                ActiveCardFrame frame,
                int baseCardId, object execution = null, BattleCardInfo slot = null)
            {
                _engine = engine;
                _src = src;
                _dst = dst;
                _execution = frame == null ? execution : frame.Execution;
                _slot = frame == null ? slot : frame.Slot;
                if (_slot == null) _slot = NativeBattle.Slot(src, cardItem);
                _cardItem = cardItem;
                _frame = frame;
                _baseCardId = baseCardId;
            }

            public void SeedLocalContext(int lastDelta, bool wounded)
            {
                _localLastDelta = lastDelta < 0 ? 0 : lastDelta;
                _localWounded = wounded;
            }

            BattleCharacter Pick(bool enemy)
            {
                return enemy ? _dst : _src;
            }

            public int GetHp(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return (c != null && c.battleTempData != null) ? c.battleTempData.hp : 0;
            }

            public int GetMaxHp(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return (c != null && c.battleTempData != null) ? c.battleTempData.maxHp : 0;
            }

            public int GetDef(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return (c != null && c.battleTempData != null) ? c.battleTempData.def : 0;
            }

            public int GetAnima(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return (c != null && c.battleTempData != null) ? c.battleTempData.anima : 0;
            }

            public int GetTiPo(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return c != null ? c.GetBuffValue(BuffType.TiPo) : 0;
            }

            public int GetTiPoMax(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return c != null ? c.GetBuffValue(BuffType.TiPoShangXian) : 0;
            }

            public int GetBuff(bool enemy, int buffId)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || buffId <= 0) return 0;
                return c.GetBuffValue((BuffType)buffId);
            }

            public int GetDebuffCount(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return c != null ? c.GetDebuffCount() : 0;
            }

            public int GetDebuffTypeCount(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                return c != null ? c.GetDebuffTypeCount() : 0;
            }

            public int GetWuXingActiveCount()
            {
                return _src != null ? _src.GetWuXingActiveCount() : 0;
            }

            public int GetZongZiCount(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return 0;
                int total = 0;
                for (int i = 0; i < EffectCatalog.ZongZiBuffIds.Length; i++)
                {
                    if (c.HasBuff((BuffType)EffectCatalog.ZongZiBuffIds[i])) total++;
                }
                return total;
            }

            public bool IsLianYun()
            {
                if (_src == null) return false;
                return _src.HasBuff(BuffType.LianYun);
            }

            public bool IsXianJi()
            {
                if (_slot != null) return !_slot.hasUsed;
                return _engine.GetTurnNumber(_src) <= 1;
            }

            public bool IsXianShou()
            {
                return _src != null && _engine._firstMover == _src;
            }

            public bool IsHouZhao()
            {
                if (_src == null) return false;
                bool available = (_slot != null && _slot.hasUsed) || _src.HasBuff(BuffType.XianFaZhiRen)
                    || _src.HasBuff(BuffType.XiaCiHouZhaoZhiJieChuFa);
                return NativeBattle.CheckCondition(_execution, false, available);
            }

            public bool IsXingWei()
            {
                if (_src == null || _slot == null) return false;
                return NativeBattle.CheckCondition(_execution, true,
                    _src.IsXingWei(_slot.gridPos) || _src.HasBuff(BuffType.LongMaJingShen));
            }

            public int GetSlotIndex()
            {
                return _slot == null ? 0 : _slot.gridPos + 1;
            }

            public int GetTurnNumber()
            {
                return _engine.GetTurnNumber(_src);
            }

            public string GetNeighborCardName(bool next)
            {
                if (_src == null || _slot == null || _slot.gridPos < 0) return "";
                try
                {
                    CardConfig neighbor = next
                        ? CardActionBase.GetNextGridCardConfig(_src, _slot.gridPos)
                        : CardActionBase.GetPreviousGridCardConfig(_src, _slot.gridPos);
                    return (neighbor != null && neighbor.name != null) ? neighbor.name : "";
                }
                catch (Exception)
                {
                    return "";
                }
            }

            public bool IsWuXingActive(int buffId)
            {
                if (_src == null) return false;
                if (buffId <= 0)
                {
                    return _src.GetWuXingActiveCount() > 0
                        || _src.HasBuff(BuffType.UsedWuXing)
                        || _src.HasBuff(BuffType.XiaZhangPaiJiHuoWuXing);
                }
                if (_src.HasBuff(BuffType.XiaZhangPaiJiHuoWuXing)) return true;
                return CardActionBase.CheckWuXing(_src, (BuffType)buffId);
            }

            public bool HasWoundedThisCard()
            {
                return (_frame != null && _frame.WoundedEnemy) || _localWounded;
            }

            public int GetLastDelta()
            {
                return _frame != null ? _frame.LastDelta : _localLastDelta;
            }

            public int GetGrowthValue()
            {
                return _engine.GetCardGrowth(_src, _baseCardId);
            }

            public int GetPlayCount()
            {
                return _engine.GetCardPlayCount(_src, _baseCardId);
            }

            public int GetKeywordPlayedCount(bool enemy, string filterName)
            {
                return _engine.GetKeywordPlayedCount(Pick(enemy), filterName);
            }

            public int GetDeckKeywordCount(bool enemy, string filterName)
            {
                return _engine.GetDeckKeywordCount(Pick(enemy), filterName);
            }

            public int RollRandomPercent(bool useGuaXiang)
            {
                if (useGuaXiang && TryConsumeOneGuaXiang(_src)) return 0;
                return _engine._rng.NextPercent();
            }

            public int RollRandomRange(int minInclusive, int maxInclusive)
            {
                if (TryConsumeOneGuaXiang(_src)) return maxInclusive;
                return _engine._rng.NextRange(minInclusive, maxInclusive);
            }

            static bool TryConsumeOneGuaXiang(BattleCharacter src)
            {
                if (src == null) return false;
                if (src.HasBuff(BuffType.GuaXiang))
                {
                    src.ModifyBuffValue(BuffType.GuaXiang, -1);
                    src.ModifyBuffValue(BuffType.GuaXiangShengXiaoCiShu, 1);
                    return true;
                }
                return false;
            }

            public void ApplyDef(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && delta != 0) c.ModifyDef(delta, true, "FX_Def");
            }

            public void ApplyAnima(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && delta != 0) c.ModifyAnima(delta, true);
            }

            public void ApplyHeal(bool enemy, int amount)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && amount > 0) c.ModifyHp(amount, 0f, false, 0, false);
            }

            public void ApplyDirectDamage(bool enemy, int amount)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && amount > 0) c.ModifyHp(-amount, 0f, true, 0, false);
            }

            public void ApplyDealDamage(bool enemy, int amount)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || amount <= 0) return;
                DamageInfo info = DamageInfo.Create(_src, DamageType.Damage, amount, false, true, 0, "FX_DefaultdHit");
                c.OnHit(info);
            }

            public int ApplyLoseHpAndMaxHp(bool enemy, int amount)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || amount <= 0) return 0;
                c.ModifyHp(-amount, 0f, true, 0, false);
                c.ModifyMaxHp(-amount, true);
                return amount;
            }

            public void ApplyMaxHp(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && delta != 0) c.ModifyMaxHp(delta, true);
            }

            public void ApplyTiPo(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && delta != 0) c.ModifyTiPo(delta);
            }

            public void ApplyMaxTiPo(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || delta == 0) return;
                c.ModifyBuffValue(BuffType.TiPoShangXian, delta);
                if (c.characterUI != null)
                {
                    c.characterUI.SetTipoUI(c.GetBuffValue(BuffType.TiPo), c.GetBuffValue(BuffType.TiPoShangXian));
                }
            }

            public void ModifyBuff(bool enemy, int buffId, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && buffId > 0 && delta != 0)
                {
                    c.ModifyBuffValue((BuffType)buffId, delta);
                }
            }

            public void RemoveBuff(bool enemy, int buffId)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && buffId > 0) c.RemoveBuff((BuffType)buffId);
            }

            public int TransferBuff(bool toEnemy, string mode, int buffId, int amount)
            {
                BattleCharacter from = toEnemy ? _src : _dst;
                BattleCharacter to = toEnemy ? _dst : _src;
                if (from == null || to == null) return 0;

                int movedTotal = 0;
                if (mode == EffectCatalog.TransferAllDebuffs)
                {
                    for (int i = 0; i < EffectCatalog.DebuffIds.Length; i++)
                    {
                        BuffType bt = (BuffType)EffectCatalog.DebuffIds[i];
                        int cur = from.GetBuffValue(bt);
                        if (cur <= 0) continue;
                        from.RemoveBuff(bt);
                        to.ModifyBuffValue(bt, cur);
                        movedTotal += cur;
                    }
                    return movedTotal;
                }

                if (mode == EffectCatalog.TransferOneDebuff)
                {
                    int remain = amount <= 0 ? 1 : amount;
                    for (int i = 0; i < EffectCatalog.DebuffIds.Length && remain > 0; i++)
                    {
                        BuffType bt = (BuffType)EffectCatalog.DebuffIds[i];
                        int cur = from.GetBuffValue(bt);
                        if (cur <= 0) continue;
                        int take = cur < remain ? cur : remain;
                        from.ModifyBuffValue(bt, -take);
                        to.ModifyBuffValue(bt, take);
                        movedTotal += take;
                        remain -= take;
                    }
                    return movedTotal;
                }

                // TransferSpecific：amount <= 0 转移全部层数，否则至多转移 amount 层
                if (buffId <= 0) return 0;
                BuffType targetBt = (BuffType)buffId;
                int have = from.GetBuffValue(targetBt);
                if (have <= 0) return 0;
                int move = (amount <= 0 || amount >= have) ? have : amount;
                if (move >= have) from.RemoveBuff(targetBt);
                else from.ModifyBuffValue(targetBt, -move);
                to.ModifyBuffValue(targetBt, move);
                return move;
            }

            public int CleanseDebuff(bool enemy, int count)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return 0;
                int before = c.GetDebuffCount();
                c.RemoveAllDebuff(count);
                int after = c.GetDebuffCount();
                int removed = before - after;
                return removed > 0 ? removed : 0;
            }

            public int HalveDebuffs(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return 0;
                int totalRemoved = 0;
                for (int i = 0; i < EffectCatalog.DebuffIds.Length; i++)
                {
                    BuffType bt = (BuffType)EffectCatalog.DebuffIds[i];
                    int cur = c.GetBuffValue(bt);
                    if (cur <= 0) continue;
                    int remove = (cur + 1) / 2;
                    if (remove > cur) remove = cur;
                    if (remove > 0)
                    {
                        c.ModifyBuffValue(bt, -remove);
                        totalRemoved += remove;
                    }
                }
                return totalRemoved;
            }

            public int SpendResource(string resource, int buffId, int amount, bool exact)
            {
                if (_src == null) return exact ? -1 : 0;
                int have = ReadSelfResource(resource, buffId);
                if (have < 0) have = 0;

                int toSpend;
                if (exact)
                {
                    int req = amount < 0 ? 0 : amount;
                    if (req == 0) return 0;
                    if (have < req) return -1;
                    toSpend = req;
                }
                else
                {
                    if (have <= 0) return 0;
                    toSpend = (amount <= 0 || amount >= have) ? have : amount;
                }

                DeductSelfResource(resource, buffId, toSpend);
                return toSpend;
            }

            int ReadSelfResource(string resource, int buffId)
            {
                if (resource == EffectCatalog.ResAnima) return GetAnima(false);
                if (resource == EffectCatalog.ResTiPo) return GetTiPo(false);
                if (resource == EffectCatalog.ResHp) return GetHp(false);
                if (resource == EffectCatalog.ResDef) return GetDef(false);
                return buffId > 0 ? _src.GetBuffValue((BuffType)buffId) : 0;
            }

            void DeductSelfResource(string resource, int buffId, int amount)
            {
                if (amount <= 0 || _src == null) return;
                if (resource == EffectCatalog.ResAnima)
                {
                    _src.ModifyAnima(-amount, true);
                }
                else if (resource == EffectCatalog.ResTiPo)
                {
                    _src.ModifyTiPo(-amount);
                }
                else if (resource == EffectCatalog.ResHp)
                {
                    _src.ModifyHp(-amount, 0f, false, 0, true);
                }
                else if (resource == EffectCatalog.ResDef)
                {
                    _src.ModifyDef(-amount, true, "FX_Def");
                }
                else if (buffId > 0)
                {
                    _src.ModifyBuffValue((BuffType)buffId, -amount);
                    if (buffId == EffectCatalog.BuffGuaXiang)
                    {
                        _src.ModifyBuffValue(BuffType.GuaXiangShengXiaoCiShu, amount);
                    }
                }
            }

            public void SetLastDelta(int delta)
            {
                int safe = delta < 0 ? 0 : delta;
                _localLastDelta = safe;
                if (_frame != null) _frame.LastDelta = safe;
            }

            public void AddGrowth(int delta)
            {
                _engine.AddCardGrowth(_src, _baseCardId, delta);
            }

            public void RegisterEnchantNext(string filterName, int count, bool passThroughLianBeng, List<EffectStep> steps)
            {
                _engine.RegisterEnchant(_src, filterName, count, passThroughLianBeng, steps, _baseCardId);
            }

            public void RegisterEnchantNextAttack(int count, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, List<EffectStep> onHitSteps)
            {
                _engine.RegisterAttackEnchant(_src, count, bonusDamage, ignoreDef, qiShiMult, jianYiMult, onHitSteps, _baseCardId);
            }

            public void RegisterStatAlias(bool enemy, string sourceStat, int targetBuffId, int durationTurns)
            {
                _engine.RegisterStatAlias(Pick(enemy), sourceStat, targetBuffId, durationTurns);
            }

            public void RegisterCostSub(string filterName, string resource, int buffId, int costAmount, int durationTurns)
            {
                _engine.RegisterCostSub(_src, filterName, resource, buffId, costAmount, durationTurns);
            }

            public void RegisterTimedTrigger(string timing, string filterName, int threshold, int durationTurns, List<EffectStep> steps)
            {
                _engine.RegisterTimedTrigger(_src, _cardItem, timing, filterName, threshold, durationTurns, steps, _baseCardId);
            }

            public void GrantActionAgain()
            {
                if (_src != null) _src.SetBuffValue(BuffType.ExActionAgain, 1);
            }

            public void ModifyActionAgainCap(bool enemy, int delta, bool turnOnly)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || c.battleTempData == null || delta == 0) return;
                int before = c.battleTempData.actionAgainPerRound;
                int next = before + delta;
                if (next < 1) next = 1;
                if (next > 8) next = 8;
                int actual = next - before;
                c.battleTempData.actionAgainPerRound = next;
                if (turnOnly && actual != 0)
                {
                    _engine.AddTurnActionAgainCapDelta(c, actual);
                }
            }

            public void SkipTurn(bool enemy, int turns)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && turns > 0)
                {
                    c.ModifyBuffValue(BuffType.WuFaXingDong, turns);
                }
            }

            public void AddDebuffPotency(bool enemy, string debuffKind, int deltaPct)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && deltaPct != 0)
                {
                    _engine.RegisterPotency(c, debuffKind, deltaPct);
                }
            }

            public void AddXingWei()
            {
                if (_src != null && _slot != null)
                {
                    _src.AddXingWei(_slot.gridPos, true);
                }
            }

            public void UpgradeDeckCard(int count)
            {
                if (_src == null || count <= 0) return;
                List<CardItem> items = _src.characterUI != null ? _src.characterUI.battleCardItems : null;
                if (items == null) return;
                int upgraded = 0;
                for (int i = 0; i < items.Count && upgraded < count; i++)
                {
                    CardItem ci = items[i];
                    if (ci == null || ci.cardConfig == null) continue;
                    if (ci.cardConfig.noUpgrade || ci.cardConfig.rarity >= 2) continue;
                    int nextId = ci.cardConfig.id + PlayableCard.RarityStride;
                    if (!CardFactory.CheckCardExist(nextId)) continue;
                    BattleCardInfo info = NativeBattle.Slot(_src, ci);
                    if (info == null) continue;
                    ci.Upgrade(CardUseType.斗法阶段);
                    info.id = ci.cardInfo.id;
                    upgraded++;
                }
            }
        }

        sealed class SecondaryAttackSink
        {
            readonly CustomCardBattleEngine _engine;
            readonly BattleCharacter _src;
            readonly BattleCharacter _dst;

            public SecondaryAttackSink(CustomCardBattleEngine engine, BattleCharacter src, BattleCharacter dst)
            {
                _engine = engine;
                _src = src;
                _dst = dst;
            }

            public void OnAttack(ResolvedBattleOp op)
            {
                _engine.ExecuteSecondaryAttack(_src, _dst, op);
            }
        }

        readonly ModContext _ctx;
        readonly CustomCardRegistry _registry;
        readonly List<ActiveCardFrame> _cardStack = new List<ActiveCardFrame>();
        readonly List<PendingCostWaive> _pendingWaives = new List<PendingCostWaive>();
        readonly List<CalcAttackFrame> _calcAttackStack = new List<CalcAttackFrame>();
        readonly List<ActiveTrigger> _activeTriggers = new List<ActiveTrigger>();
        readonly List<ActiveModifier> _activeModifiers = new List<ActiveModifier>();
        readonly List<ActiveReplace> _activeReplaces = new List<ActiveReplace>();
        readonly List<ActivePotency> _activePotencies = new List<ActivePotency>();
        readonly List<ActiveEnchant> _activeEnchants = new List<ActiveEnchant>();
        readonly List<ActiveAttackEnchant> _activeAttackEnchants = new List<ActiveAttackEnchant>();
        readonly List<ActiveStatAlias> _activeStatAliases = new List<ActiveStatAlias>();
        readonly List<ActiveCostSub> _activeCostSubs = new List<ActiveCostSub>();
        readonly int[] _defBeforeStack = new int[16];
        int _defBeforeDepth;
        readonly List<CardProgressEntry> _cardProgress = new List<CardProgressEntry>();
        readonly List<CardItemPlayCounter> _cardItemPlays = new List<CardItemPlayCounter>();
        readonly List<PlayedCardRecord> _playedCards = new List<PlayedCardRecord>();
        readonly List<CharacterCounter> _turnCounts = new List<CharacterCounter>();
        readonly List<CharacterCounter> _turnActionAgainCapDeltas = new List<CharacterCounter>();
        readonly List<RefinedRecord> _refinedCards = new List<RefinedRecord>();
        readonly BattleRngBox _rng = new BattleRngBox();

        BattleCharacter _firstMover;
        BattleCharacter _pendingJumpToSelf;
        ActiveCardFrame _pendingConsumeWaive;
        int _playSeq;
        int _triggerDepth;
        bool _inModifierApply;
        bool _inReplaceApply;
        bool _inAliasRead;
        bool _modifyDefHookInstalled;
        CustomBattleStatusHud _statusHud;

        public CustomCardBattleEngine(ModContext ctx, CustomCardRegistry registry)
        {
            _ctx = ctx;
            _registry = registry;
            if (ctx != null) _statusHud = new CustomBattleStatusHud(ctx);
        }

        public void Install()
        {
            // ApplyDamage 与练习场伤害统计共用，保留原生执行与后续处理器。
            _ctx.Hooks.TryPrefix("BattleExecuter", "BeforeBattleStarted", 2, OnBeforeBattleStarted);
            _ctx.Hooks.TryPostfix("FaZeFunctions", "OnBattleStarted", 1, OnFaZeBattleStartedPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "TriggerOpening", 4, OnTriggerOpeningPrefix);
            _ctx.Hooks.TryPostfix("ReadyLayer", "OnRefineSucceed", 1, OnRefineSucceedPostfix);

            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAnima", 1, OnCheckAnimaPrefix);
            _ctx.Hooks.TryPostfix("CardActionBase", "CheckAnima", 1, OnCheckAnimaPostfix);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsBeforeCard", 1, OnBeforeCardAdjacent);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsAfterCard", 1, OnAfterCardAdjacent);
            _ctx.Hooks.TryPostfix("BattleCharacter", "PushCard", 1, OnPushCardPostfix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "UnshiftCard", 1, RestoreConsumeWaive);

            _ctx.Hooks.TryPostfix("BattleCharacter", "OnTurnEnded", 0, OnTurnEndedPostfix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "AfterHpModifyEffect", 1, OnAfterHpModifyPostfix);

            _ctx.Hooks.TryPrefix("BattleCharacter", "CalculateAttack", 3, OnCalculateAttackPrefix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "CalculateAttack", 3, OnCalculateAttackPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ApplyDamage", 3, OnApplyDamagePrefix);

            // 持续属性/Buff 修改器与效果替换器；ModifyDef 同时承接纯状态/Buff 牌原生施法动画的 OnCast 哨兵
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyTiPo", 1, OnModifyTiPoPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyBuffValue", 2, OnModifyBuffValuePrefix);
            _modifyDefHookInstalled = _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyDef", 3, OnModifyDefPrefix) != null;
            _ctx.Hooks.TryPostfix("BattleCharacter", "ModifyDef", 3, OnModifyDefPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyAnima", 2, OnModifyAnimaPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyMaxHp", 2, OnModifyMaxHpPrefix);
            _ctx.Hooks.TryPrefix("BattleBuffManager", "ApplyDelta", 2, OnApplyDelta);
            _ctx.Hooks.TryPostfix("BattleBuffManager", "ApplyDelta", 2, OnDeltaApplied);
            _ctx.Hooks.TryPostfix("BattleBuffManager", "Has", 1, OnHasBuffPostfix);
            _ctx.Hooks.TryPostfix("BattleBuffManager", "GetValue", 1, OnGetBuffValuePostfix);
        }

        public void HideHud()
        {
            if (_statusHud != null) _statusHud.Hide();
        }

        public void DestroyHud()
        {
            if (_statusHud != null) _statusHud.Destroy();
        }

        public void ResetBattleState()
        {
            RestoreAllPendingWaives();
            RestoreAllTouchedConfigs();
            _cardStack.Clear();
            _calcAttackStack.Clear();
            _activeTriggers.Clear();
            _activeModifiers.Clear();
            _activeReplaces.Clear();
            _activePotencies.Clear();
            _activeEnchants.Clear();
            _activeAttackEnchants.Clear();
            if (s_aliasEngine == this) s_aliasEngine = null;
            _activeStatAliases.Clear();
            _activeCostSubs.Clear();
            _defBeforeDepth = 0;
            _cardProgress.Clear();
            _cardItemPlays.Clear();
            _playedCards.Clear();
            _turnCounts.Clear();
            _turnActionAgainCapDeltas.Clear();
            _firstMover = null;
            _pendingJumpToSelf = null;
            _pendingConsumeWaive = null;
            _playSeq = 0;
            _triggerDepth = 0;
            _inModifierApply = false;
            _inReplaceApply = false;
            _inAliasRead = false;
            _changingStacks = 0;
            if (_statusHud != null) _statusHud.Hide();
        }
    }
}
#endif
