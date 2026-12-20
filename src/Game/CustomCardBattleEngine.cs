#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using ArenaCardDiy.Core;
using Proto;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Unity;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场自定义卡牌实战执行引擎（v0.3.0 零反射、零虚拟表风险、与 com.yx.arena 57 个钩子零重叠）：
    ///   - 开局与被动/炼化体系：
    ///       * BattleExecuter.BeforeBattleStarted(2)          ：重置战局状态、记录先手角色与随机种子；
    ///       * FaZeFunctions.OnBattleStarted(1)               ：激活牌组内被动生效规则 + 执行备战期已炼化自制牌（灵植牌）开局效果；
    ///       * BattleCharacter.TriggerOpening(4)              ：原生亮牌弹框驱动自定义牌 [开局] 积木；
    ///       * ReadyLayer.OnRefineSucceed(1)                  ：零冲突捕获练习场备战期炼化自制牌（按编辑方 UID 独立记忆）。
    ///   - 出牌、免耗、耗尽、附魔与崩拳连传导：
    ///       * CardActionBase.CheckAnima(2)                   ：支持条件免除灵气/生命消耗；
    ///       * CardActionBase.CheckAdjacentEffectsBeforeCard  ：主攻前积木、持续出牌替换、原生攻击/施法动画直通；
    ///       * CardActionBase.CheckAdjacentEffectsAfterCard   ：还原临时配置、主攻后与击伤积木、[耗尽]/免消耗处理、崩拳·连顺延附魔、出牌后触发器；
    ///       * BattleCharacter.CalculateAttack(2) + DamageInfo.Create(7)：驱动「下一次攻击附带效果」与「虚弱/破绽倍率提升或降低」；
    ///       * BattleCharacter.ShiftKeYinCard / OnTurnEnded / AfterHpModifyEffect：驱动回合计数与各时机持续/被动触发器；
    ///       * BattleCharacter.ModifyTiPo / ModifyBuffValue / ModifyDef / ModifyAnima / ModifyMaxHp：驱动持续增益修改器、效果替换器与非攻牌施法哨兵。
    /// </summary>
    public sealed class CustomCardBattleEngine
    {
        const int MaxTriggerRecursionDepth = 4;
        const int FallbackCastSentinel = 1999999999;

        sealed class ActiveCardFrame
        {
            public CardActionBase Action;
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
            public int MaxTriggers;
            public int TriggeredCount;
            public List<EffectStep> Steps;
            public CardItem SourceCardItem;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class ActiveModifier
        {
            public BattleCharacter Owner;
            public string TargetKind;
            public int BuffId;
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
            public int BaseCardId;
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

        sealed class BattleEffectAdapter : IBattleEffectState, IBattleEffectSink
        {
            readonly CustomCardBattleEngine _engine;
            readonly BattleCharacter _src;
            readonly BattleCharacter _dst;
            readonly CardActionBase _action;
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
                int baseCardId)
            {
                _engine = engine;
                _src = src;
                _dst = dst;
                _action = action;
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
                if (_cardItem != null) return !_cardItem.hadUsed;
                return _engine.GetTurnNumber(_src) <= 1;
            }

            public bool IsXianShou()
            {
                return _src != null && _engine._firstMover == _src;
            }

            public bool IsHouZhao()
            {
                if (_src == null) return false;
                if (_action != null)
                {
                    try { return _action.CheckHouZhao(_src); }
                    catch (Exception) { }
                }
                if (_cardItem != null && _cardItem.hadUsed) return true;
                return _src.HasBuff(BuffType.XiaCiHouZhaoZhiJieChuFa);
            }

            public bool IsXingWei()
            {
                if (_src == null || _cardItem == null) return false;
                if (_action != null)
                {
                    try { return _action.CheckXingWei(_src, _cardItem.gridNumber); }
                    catch (Exception) { }
                }
                return _src.IsXingWei(_cardItem.gridNumber);
            }

            public int GetSlotIndex()
            {
                if (_cardItem == null) return 0;
                return _cardItem.gridNumber >= 0 ? (_cardItem.gridNumber + 1) : 0;
            }

            public int GetTurnNumber()
            {
                return _engine.GetTurnNumber(_src);
            }

            public string GetNeighborCardName(bool next)
            {
                if (_src == null || _cardItem == null || _cardItem.gridNumber < 0) return "";
                try
                {
                    CardConfig neighbor = next
                        ? CardActionBase.GetNextGridCardConfig(_src, _cardItem.gridNumber)
                        : CardActionBase.GetPreviousGridCardConfig(_src, _cardItem.gridNumber);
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
                if (buffId <= 0) return _src.GetWuXingActiveCount() > 0;
                return _src.HasBuff((BuffType)buffId);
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

            public void SkipNextCard(bool enemy, int count)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && count > 0)
                {
                    c.RightMoveCardItems(count, true);
                }
            }

            public void ReversePlayOrder(bool enemy)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null)
                {
                    c.ReverseCardItems();
                }
            }

            public void SwapCards(bool enemy, string mode, int gridA, int gridB)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return;
                List<CardItem> deck = c.GetBattleDeckCardItemList();
                if (deck == null || deck.Count < 2) return;

                int n = deck.Count;
                int a;
                int b;
                if (mode == EffectCatalog.SwapCustom)
                {
                    a = gridA - 1;
                    b = gridB - 1;
                }
                else if (mode == EffectCatalog.SwapFirstLast)
                {
                    a = 0;
                    b = n - 1;
                }
                else if (mode == EffectCatalog.SwapPrev)
                {
                    int cur = (_cardItem != null && _cardItem.gridNumber >= 0 && !enemy) ? _cardItem.gridNumber : 0;
                    a = cur;
                    b = (cur - 1 + n) % n;
                }
                else
                {
                    int cur = (_cardItem != null && _cardItem.gridNumber >= 0 && !enemy) ? _cardItem.gridNumber : 0;
                    a = cur;
                    b = (cur + 1) % n;
                }

                if (a >= 0 && a < n && b >= 0 && b < n && a != b)
                {
                    c.SwapGridCardIds(a, b);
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
                if (_src != null && _cardItem != null)
                {
                    _src.AddXingWei(_cardItem.gridNumber, true);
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
                    ci.Upgrade(CardUseType.斗法阶段);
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
        readonly List<CardProgressEntry> _cardProgress = new List<CardProgressEntry>();
        readonly List<CardItemPlayCounter> _cardItemPlays = new List<CardItemPlayCounter>();
        readonly List<CharacterCounter> _turnCounts = new List<CharacterCounter>();
        readonly List<CharacterCounter> _turnActionAgainCapDeltas = new List<CharacterCounter>();
        readonly List<RefinedRecord> _refinedCards = new List<RefinedRecord>();
        readonly BattleRngBox _rng = new BattleRngBox();

        BattleCharacter _firstMover;
        int _playSeq;
        int _triggerDepth;
        bool _inModifierApply;
        bool _inReplaceApply;
        bool _modifyDefHookInstalled;

        public CustomCardBattleEngine(ModContext ctx, CustomCardRegistry registry)
        {
            _ctx = ctx;
            _registry = registry;
        }

        public void Install()
        {
            // 全部采用非虚、与 com.yx.arena 57 个钩子零重叠的站点
            _ctx.Hooks.TryPrefix("BattleExecuter", "BeforeBattleStarted", 2, OnBeforeBattleStarted);
            _ctx.Hooks.TryPostfix("FaZeFunctions", "OnBattleStarted", 1, OnFaZeBattleStartedPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "TriggerOpening", 4, OnTriggerOpeningPrefix);
            _ctx.Hooks.TryPostfix("ReadyLayer", "OnRefineSucceed", 1, OnRefineSucceedPostfix);

            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAnima", 2, OnCheckAnimaPrefix);
            _ctx.Hooks.TryPostfix("CardActionBase", "CheckAnima", 2, OnCheckAnimaPostfix);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsBeforeCard", 2, OnBeforeCardAdjacent);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsAfterCard", 1, OnAfterCardAdjacent);

            _ctx.Hooks.TryPrefix("BattleCharacter", "ShiftKeYinCard", 0, OnTurnStartViaKeYin);
            _ctx.Hooks.TryPostfix("BattleCharacter", "OnTurnEnded", 0, OnTurnEndedPostfix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "AfterHpModifyEffect", 1, OnAfterHpModifyPostfix);

            _ctx.Hooks.TryPrefix("BattleCharacter", "CalculateAttack", 2, OnCalculateAttackPrefix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "CalculateAttack", 2, OnCalculateAttackPostfix);
            _ctx.Hooks.TryPrefix("DamageInfo", "Create", 7, OnDamageInfoCreatePrefix);

            // 持续属性/Buff 修改器与效果替换器；ModifyDef 同时承接纯状态/Buff 牌原生施法动画的 OnCast 哨兵
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyTiPo", 1, OnModifyTiPoPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyBuffValue", 2, OnModifyBuffValuePrefix);
            _modifyDefHookInstalled = _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyDef", 3, OnModifyDefPrefix) != null;
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyAnima", 2, OnModifyAnimaPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyMaxHp", 2, OnModifyMaxHpPrefix);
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
            _cardProgress.Clear();
            _cardItemPlays.Clear();
            _turnCounts.Clear();
            _turnActionAgainCapDeltas.Clear();
            _firstMover = null;
            _playSeq = 0;
            _triggerDepth = 0;
            _inModifierApply = false;
            _inReplaceApply = false;
        }

        // ── 炼化自制牌管理（供工作台查询与清空，离开练习场自动清空） ───────

        public int GetRefinedCountForUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return 0;
            int cnt = 0;
            for (int i = 0; i < _refinedCards.Count; i++)
            {
                if (string.Equals(_refinedCards[i].OwnerUid, uid, StringComparison.Ordinal)) cnt++;
            }
            return cnt;
        }

        public List<string> GetRefinedNamesForUid(string uid)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(uid)) return res;
            for (int i = 0; i < _refinedCards.Count; i++)
            {
                RefinedRecord r = _refinedCards[i];
                if (string.Equals(r.OwnerUid, uid, StringComparison.Ordinal))
                {
                    res.Add(r.CardName + "(" + N(r.Star) + "星)");
                }
            }
            return res;
        }

        public int ClearRefinedForUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return 0;
            int removed = 0;
            for (int i = _refinedCards.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_refinedCards[i].OwnerUid, uid, StringComparison.Ordinal))
                {
                    _refinedCards.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        public void ClearAllRefined()
        {
            _refinedCards.Clear();
        }

        // ── 开局、被动生效、炼化灵植与开局亮牌钩子 ─────────────────────────

        bool OnBeforeBattleStarted(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            ResetBattleState();
            if (h.Args != null && h.Args.Length >= 1)
            {
                _firstMover = h.Args[0] as BattleCharacter;
            }
            _rng.State = (uint)(Time.frameCount * 2654435761L + 1337L);
            if (_rng.State == 0u) _rng.State = 1u;
            return true;
        }

        void OnFaZeBattleStartedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length < 1) return;
            BattleCharacter owner = h.Args[0] as BattleCharacter;
            if (owner == null) return;
            BattleCharacter opponent = ResolveOpponent(owner);

            try
            {
                // 1. 激活牌组中自定义牌的「放入牌组即被动生效」规则
                List<CardItem> deck = owner.GetBattleDeckCardItemList();
                if (deck != null)
                {
                    for (int i = 0; i < deck.Count; i++)
                    {
                        CardItem ci = deck[i];
                        if (ci == null || ci.cardConfig == null) continue;
                        int cid = ci.cardConfig.id;
                        if (!PlayableCard.IsCustomCardId(cid)) continue;
                        PlayableCard card = _registry.FindByRuntimeCardId(cid);
                        if (card == null) continue;
                        int star = PlayableCard.ExtractStar(cid);
                        int rStar;
                        StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);
                        if (plan == null) continue;

                        int baseId = PlayableCard.ExtractBaseId(cid);
                        RegisterPassiveRulesFromPlan(owner, opponent, ci, plan, baseId);
                    }
                }

                // 2. 执行本方在备战阶段炼化的自定义牌（灵植牌模式）对局开局效果
                string uid = GetCharacterUid(owner);
                if (!string.IsNullOrEmpty(uid) && _refinedCards.Count > 0)
                {
                    for (int i = 0; i < _refinedCards.Count; i++)
                    {
                        RefinedRecord rec = _refinedCards[i];
                        if (!string.Equals(rec.OwnerUid, uid, StringComparison.Ordinal)) continue;
                        PlayableCard card = _registry.FindByRuntimeCardId(rec.RuntimeCardId);
                        if (card == null) continue;
                        int rStar;
                        StarEffectPlan plan = card.Effects.ResolvePlanForStar(rec.Star, out rStar);
                        if (plan == null) continue;

                        int baseId = PlayableCard.ExtractBaseId(rec.RuntimeCardId);
                        if (plan.OnRefine.Count > 0 && opponent != null)
                        {
                            var adapter = new BattleEffectAdapter(this, owner, opponent, null, null, null, baseId);
                            var atkSink = new SecondaryAttackSink(this, owner, opponent);
                            EffectEvaluator.ExecuteAllSync(plan.OnRefine, adapter, adapter, atkSink.OnAttack);
                        }
                        // 若该炼化牌还配置了持续触发器/修改器/替换器/倍率规则，一并在本场激活
                        RegisterPlanTriggers(owner, null, plan, baseId, 0, false);
                        RegisterPlanModifiers(owner, plan, false);
                        RegisterPlanReplaces(owner, plan, baseId, false);
                        RegisterPlanPotencies(owner, opponent, plan, false);

                        if (_ctx != null)
                        {
                            _ctx.Log.Info("[炼化生效] " + rec.CardName + "(" + N(rec.Star) + "星) 开局触发完成");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义开局被动/炼化生效异常", ex);
            }
        }

        bool OnTriggerOpeningPrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null || h.Args == null || h.Args.Length < 4) return true;
            if (!(h.Args[0] is int) || !(h.Args[2] is bool)) return true;

            int grid = (int)h.Args[0];
            bool judge = (bool)h.Args[2];
            List<CardItem> deck = owner.GetBattleDeckCardItemList();
            if (deck == null || grid < 0 || grid >= deck.Count) return true;

            CardItem ci = deck[grid];
            if (ci == null || ci.cardConfig == null) return true;
            int cid = ci.cardConfig.id;
            if (!PlayableCard.IsCustomCardId(cid)) return true;

            PlayableCard card = _registry.FindByRuntimeCardId(cid);
            if (card == null) return true;
            int star = PlayableCard.ExtractStar(cid);
            int rStar;
            StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);
            if (plan == null || plan.OnOpening.Count == 0) return true;

            if (judge)
            {
                // 告知原生系统此格存在开局效果，由游戏原生播放亮牌弹框动画后再回调 judge=false
                h.Skip(true);
                return false;
            }

            try
            {
                BattleCharacter opponent = ResolveOpponent(owner);
                if (opponent != null && !IsCharacterDead(owner) && !IsCharacterDead(opponent))
                {
                    int baseId = PlayableCard.ExtractBaseId(cid);
                    var adapter = new BattleEffectAdapter(this, owner, opponent, null, ci, null, baseId);
                    var atkSink = new SecondaryAttackSink(this, owner, opponent);
                    EffectEvaluator.ExecuteAllSync(plan.OnOpening, adapter, adapter, atkSink.OnAttack);
                    if (_ctx != null)
                    {
                        _ctx.Log.Info("[开局生效] " + card.Visual.Name + "(" + N(star) + "星) 格" + N(grid + 1) + " 触发完成");
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义开局积木执行异常", ex);
            }

            h.Skip(true);
            return false;
        }

        void OnRefineSucceedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length < 1) return;
            CardInfo info = h.Args[0] as CardInfo;
            if (info == null || !PlayableCard.IsCustomCardId(info.id)) return;

            PlayableCard card = _registry.FindByRuntimeCardId(info.id);
            if (card == null) return;
            int star = PlayableCard.ExtractStar(info.id);
            int rStar;
            StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);
            if (plan == null) return;

            bool hasRefineEffect = plan.OnRefine.Count > 0
                || card.Visual.CardType == CardDiy.Core.DiyCardType.Refine
                || plan.Triggers.Count > 0 || plan.Modifiers.Count > 0
                || plan.Replaces.Count > 0 || plan.Potencies.Count > 0;
            if (!hasRefineEffect) return;

            string uid = ArenaDetector.GetEditingSideUid();
            if (string.IsNullOrEmpty(uid)) return;

            var rec = new RefinedRecord();
            rec.OwnerUid = uid;
            rec.RuntimeCardId = info.id;
            rec.CardName = string.IsNullOrEmpty(card.Visual.Name) ? "未命名" : card.Visual.Name;
            rec.Star = star;
            _refinedCards.Add(rec);

            int total = GetRefinedCountForUid(uid);
            string msg = "已炼化【" + rec.CardName + "(" + N(star) + "星)】：对局开始时自动生效（当前方已炼化 " + N(total) + " 张）";
            Ui.Toast(msg);
            if (_ctx != null) _ctx.Log.Info("[炼化记录] " + msg);
        }

        // ── 条件免除灵气 / 生命消耗（零冲突钩子 CardActionBase.CheckAnima） ─

        bool OnCheckAnimaPrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            CardActionBase action = h.Instance as CardActionBase;
            if (action == null || action.cardConfig == null || h.Args == null || h.Args.Length < 2) return true;
            CardConfig cfg = action.cardConfig;
            if (!PlayableCard.IsCustomCardId(cfg.id)) return true;

            BattleCharacter src = h.Args[0] as BattleCharacter;
            BattleCharacter dst = h.Args[1] as BattleCharacter;
            if (src == null || dst == null) return true;

            PlayableCard card = _registry.FindByRuntimeCardId(cfg.id);
            if (card == null) return true;
            int star = PlayableCard.ExtractStar(cfg.id);
            int rStar;
            StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);
            if (plan == null || plan.CostWaives.Count == 0) return true;

            int baseId = PlayableCard.ExtractBaseId(cfg.id);
            var adapter = new BattleEffectAdapter(this, src, dst, action, action.cardItem, null, baseId);
            bool waiveAnima = false;
            bool waiveHp = false;
            for (int i = 0; i < plan.CostWaives.Count; i++)
            {
                CostWaiveRule rule = plan.CostWaives[i];
                if (rule == null) continue;
                if (rule.WaiveTarget != EffectCatalog.WaiveAnima
                    && rule.WaiveTarget != EffectCatalog.WaiveHp
                    && rule.WaiveTarget != EffectCatalog.WaiveAllCosts)
                {
                    continue;
                }
                if (!EffectEvaluator.EvaluateCondition(rule.Condition, adapter)) continue;
                if (rule.WaiveTarget == EffectCatalog.WaiveAnima || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                    waiveAnima = true;
                if (rule.WaiveTarget == EffectCatalog.WaiveHp || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                    waiveHp = true;
            }

            if (!waiveAnima && !waiveHp) return true;

            var pw = new PendingCostWaive();
            pw.Action = action;
            pw.Config = cfg;
            if (waiveAnima && cfg.anima < 0)
            {
                pw.TouchedAnima = true;
                pw.SavedAnima = cfg.anima;
                cfg.anima = 0;
            }
            if (waiveHp && cfg.hpCost > 0)
            {
                pw.TouchedHpCost = true;
                pw.SavedHpCost = cfg.hpCost;
                cfg.hpCost = 0;
            }
            if (pw.TouchedAnima || pw.TouchedHpCost)
            {
                _pendingWaives.Add(pw);
            }
            return true;
        }

        void OnCheckAnimaPostfix(HookContext h)
        {
            if (_pendingWaives.Count == 0) return;
            CardActionBase action = h.Instance as CardActionBase;
            bool animaPassed = false;
            if (h.Result != null)
            {
                try { animaPassed = Convert.ToInt32(h.Result, CultureInfo.InvariantCulture) == 1; }
                catch (Exception) { }
            }

            for (int i = _pendingWaives.Count - 1; i >= 0; i--)
            {
                PendingCostWaive pw = _pendingWaives[i];
                if (pw.Action != action) continue;
                if (pw.TouchedAnima && pw.Config != null)
                {
                    pw.Config.anima = pw.SavedAnima;
                    pw.TouchedAnima = false;
                }
                if (!animaPassed && pw.TouchedHpCost && pw.Config != null)
                {
                    pw.Config.hpCost = pw.SavedHpCost;
                    pw.TouchedHpCost = false;
                }
                if (!pw.TouchedAnima && !pw.TouchedHpCost)
                {
                    _pendingWaives.RemoveAt(i);
                }
                break;
            }
        }

        void RestorePendingWaiveForAction(CardActionBase action)
        {
            for (int i = _pendingWaives.Count - 1; i >= 0; i--)
            {
                PendingCostWaive pw = _pendingWaives[i];
                if (action != null && pw.Action != action) continue;
                if (pw.TouchedAnima && pw.Config != null) pw.Config.anima = pw.SavedAnima;
                if (pw.TouchedHpCost && pw.Config != null) pw.Config.hpCost = pw.SavedHpCost;
                _pendingWaives.RemoveAt(i);
            }
        }

        void RestoreAllPendingWaives()
        {
            RestorePendingWaiveForAction(null);
        }

        // ── 出牌前后核心调度 ──────────────────────────────────────────────

        bool OnBeforeCardAdjacent(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            CardActionBase action = h.Instance as CardActionBase;
            if (action == null || h.Args == null || h.Args.Length < 2) return true;

            // CheckCardCost 已在此前完成，立即还原可能免除过的 hpCost
            RestorePendingWaiveForAction(action);

            BattleCharacter src = h.Args[0] as BattleCharacter;
            BattleCharacter dst = h.Args[1] as BattleCharacter;
            if (src == null || dst == null) return true;

            _playSeq++;
            var frame = new ActiveCardFrame();
            frame.Action = action;
            frame.Src = src;
            frame.Dst = dst;
            frame.CardItem = action.cardItem;
            frame.PlaySeq = _playSeq;

            CardConfig cfg = action.cardConfig;
            if (cfg != null)
            {
                frame.BaseCardId = PlayableCard.IsCustomCardId(cfg.id)
                    ? PlayableCard.ExtractBaseId(cfg.id)
                    : CardFactory.GetBaseCardId(cfg.id);
            }

            _cardStack.Add(frame);

            // 检查是否有「出牌效果替换」持续规则匹配当前出牌
            List<EffectStep> overrideOnPlay = null;
            CollectPlayCardReplaces(frame, cfg, out overrideOnPlay);

            if (cfg == null || !PlayableCard.IsCustomCardId(cfg.id))
            {
                return true;
            }

            PrepareCustomCardBeforeExecuted(frame, cfg, overrideOnPlay);
            return true;
        }

        void CollectPlayCardReplaces(ActiveCardFrame frame, CardConfig cfg, out List<EffectStep> overrideSteps)
        {
            overrideSteps = null;
            if (_activeReplaces.Count == 0 || frame == null || frame.Src == null || cfg == null) return;
            string cardName = cfg.name ?? "";
            bool isCustom = PlayableCard.IsCustomCardId(cfg.id);

            for (int i = 0; i < _activeReplaces.Count; i++)
            {
                ActiveReplace r = _activeReplaces[i];
                if (r.Owner != frame.Src) continue;
                if (r.SourceKind != EffectCatalog.RepPlayCard) continue;
                if (r.MaxTriggers > 0 && r.TriggeredCount >= r.MaxTriggers) continue;
                if (!MatchesCardFilter(frame.Src, cfg, frame.CardItem, r.FilterName)) continue;

                r.TriggeredCount++;
                if (isCustom && r.Mode == EffectCatalog.RepModeReplace && overrideSteps == null)
                {
                    overrideSteps = r.Steps;
                }
                else if (r.Steps != null && r.Steps.Count > 0)
                {
                    if (frame.PostCardExtraSteps == null) frame.PostCardExtraSteps = new List<EffectStep>();
                    for (int k = 0; k < r.Steps.Count; k++) frame.PostCardExtraSteps.Add(r.Steps[k]);
                }
            }
        }

        void PrepareCustomCardBeforeExecuted(ActiveCardFrame frame, CardConfig cfg, List<EffectStep> overrideOnPlay)
        {
            try
            {
                PlayableCard card = _registry.FindByRuntimeCardId(cfg.id);
                if (card == null)
                {
                    if (_ctx != null) _ctx.Log.Warn("自定义牌未在注册表中找到：id=" + N(cfg.id));
                    return;
                }

                int star = PlayableCard.ExtractStar(cfg.id);
                int resolvedStar;
                StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out resolvedStar);

                IncrementCardPlayCount(frame.Src, frame.BaseCardId);

                // 预先判定「满足条件此牌不消耗/不耗尽」
                if (plan != null && plan.CostWaives.Count > 0)
                {
                    var preAdapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, frame.BaseCardId);
                    for (int i = 0; i < plan.CostWaives.Count; i++)
                    {
                        CostWaiveRule cw = plan.CostWaives[i];
                        if (cw != null && cw.WaiveTarget == EffectCatalog.WaiveCardConsume
                            && EffectEvaluator.EvaluateCondition(cw.Condition, preAdapter))
                        {
                            frame.WaiveCardConsume = true;
                            break;
                        }
                    }
                }

                ResetConfigCombatFields(cfg);

                // 若被持续「出牌替换器」替换，构造临时执行计划
                StarEffectPlan execPlan = plan;
                if (overrideOnPlay != null)
                {
                    var tempPlan = new StarEffectPlan();
                    for (int i = 0; i < overrideOnPlay.Count; i++) tempPlan.OnPlay.Add(overrideOnPlay[i]);
                    if (plan != null)
                    {
                        for (int i = 0; i < plan.Triggers.Count; i++) tempPlan.Triggers.Add(plan.Triggers[i]);
                        for (int i = 0; i < plan.Modifiers.Count; i++) tempPlan.Modifiers.Add(plan.Modifiers[i]);
                        for (int i = 0; i < plan.Replaces.Count; i++) tempPlan.Replaces.Add(plan.Replaces[i]);
                        for (int i = 0; i < plan.Potencies.Count; i++) tempPlan.Potencies.Add(plan.Potencies[i]);
                    }
                    execPlan = tempPlan;
                }

                bool canUseFallbackCast = _modifyDefHookInstalled && frame.Src != null && frame.Src.animator != null;

                if (!EffectEvaluator.PlanContainsEnemyAttack(execPlan))
                {
                    if (canUseFallbackCast)
                    {
                        ArmFallbackCastAnimation(frame, cfg, execPlan, card.Visual.Name, star, resolvedStar);
                        return;
                    }
                    ExecuteNonAttackPlanNow(frame, execPlan, card.Visual.Name, star, resolvedStar, false);
                    return;
                }

                // 含攻击分支：注册打出期持续规则（跳过已在开局被动注册过的 PassiveInDeck 项）
                RegisterPlayRulesFromPlan(frame, execPlan);

                var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, frame.BaseCardId);
                var cursor = new EffectStepCursor(execPlan.OnPlay);
                frame.Adapter = adapter;

                bool didAnyNonAttack = false;
                bool preparedPrimaryAttack = false;

                while (!cursor.IsFinished)
                {
                    if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) break;

                    ResolvedBattleOp op = cursor.NextOp(adapter, adapter);
                    if (op == null) break;

                    if (EffectEvaluator.ApplyNonAttackOp(op, adapter))
                    {
                        if (op.Value <= 0) continue;

                        if (!op.TargetEnemy)
                        {
                            ExecuteSecondaryAttack(frame.Src, frame.Dst, op);
                            didAnyNonAttack = true;
                            continue;
                        }

                        int hits = op.Count < 1 ? 1 : op.Count;
                        int baseDmg = op.Value;

                        if (op.JianYiMult > 1)
                        {
                            int curJianYi = frame.Src.GetBuffValue(BuffType.JianYi);
                            if (curJianYi > 0)
                            {
                                long extra = (long)curJianYi * (long)(op.JianYiMult - 1);
                                long sum = (long)baseDmg + extra;
                                baseDmg = sum > int.MaxValue ? int.MaxValue : (int)sum;
                            }
                        }

                        if (op.QiShiMult > 1)
                        {
                            frame.Src.SetBuffValue(BuffType.QiShiBeiLv, op.QiShiMult);
                        }

                        if (op.IgnoreDef)
                        {
                            frame.SavedIgnoreDefStacks = frame.Src.GetBuffValue(BuffType.WuShiFangYu);
                            frame.PendingRestoreIgnoreDef = true;
                            if (frame.SavedIgnoreDefStacks < hits)
                            {
                                frame.Src.SetBuffValue(BuffType.WuShiFangYu, hits);
                            }
                        }

                        cfg.attack = baseDmg;
                        cfg.attackCount = hits;
                        cfg.randomAttack = 0;
                        frame.TouchedConfig = cfg;
                        frame.RemainingCursor = cursor;
                        preparedPrimaryAttack = true;

                        if (_ctx != null)
                        {
                            string fbNote = resolvedStar != star ? ("，回退" + N(resolvedStar) + "星") : "";
                            _ctx.Log.Info("[自定义出牌] " + card.Visual.Name + "(" + N(star) + "星" + fbNote + ") -> 原生攻击 " + N(baseDmg) + "×" + N(hits));
                        }
                        break;
                    }
                    else
                    {
                        didAnyNonAttack = true;
                    }
                }

                if (!preparedPrimaryAttack)
                {
                    if (canUseFallbackCast)
                    {
                        ArmFallbackCastAnimation(frame, cfg, null, card.Visual.Name, star, resolvedStar);
                    }
                    if (_ctx != null)
                    {
                        string fbNote = resolvedStar != star ? ("，回退" + N(resolvedStar) + "星") : "";
                        string animTag = canUseFallbackCast ? "施法动画 + " : "";
                        string detail = didAnyNonAttack ? (animTag + "状态/功能生效") : (canUseFallbackCast ? "施法动画（未触发攻击）" : "未触发攻击");
                        _ctx.Log.Info("[自定义出牌] " + card.Visual.Name + "(" + N(star) + "星" + fbNote + ") -> " + detail);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义卡牌主攻前执行异常", ex);
                ResetConfigCombatFields(cfg);
            }
        }

        bool OnAfterCardAdjacent(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            if (_cardStack.Count == 0) return true;

            CardActionBase action = h.Instance as CardActionBase;
            RestorePendingWaiveForAction(action);
            ActiveCardFrame frame = PopMatchingFrame(action);
            if (frame == null) return true;

            try
            {
                RestoreFrameTempState(frame);

                if (frame.DeferredNonAttackPlan != null)
                {
                    ExecuteDeferredNonAttackPlan(frame, false);
                }

                if (frame.RemainingCursor != null && frame.Adapter != null && !frame.RemainingCursor.IsFinished)
                {
                    while (!frame.RemainingCursor.IsFinished)
                    {
                        if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) break;
                        ResolvedBattleOp op = frame.RemainingCursor.NextOp(frame.Adapter, frame.Adapter);
                        if (op == null) break;
                        if (EffectEvaluator.ApplyNonAttackOp(op, frame.Adapter))
                        {
                            ExecuteSecondaryAttack(frame.Src, frame.Dst, op);
                        }
                    }
                }

                // 处理「耗尽」机制与「条件不消耗/不耗尽此牌」
                ApplyExhaustAndConsumeWaive(frame);

                // 执行持续「出牌附加替换器」的额外步骤
                if (frame.PostCardExtraSteps != null && frame.PostCardExtraSteps.Count > 0
                    && !IsCharacterDead(frame.Src) && !IsCharacterDead(frame.Dst))
                {
                    var extraAdapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, frame.BaseCardId);
                    var extraAtk = new SecondaryAttackSink(this, frame.Src, frame.Dst);
                    EffectEvaluator.ExecuteAllSync(frame.PostCardExtraSteps, extraAdapter, extraAdapter, extraAtk.OnAttack);
                }

                // 结算匹配本张牌的「下张牌/关键词附魔」（支持崩拳·连顺延给下一张）
                FireMatchingEnchants(frame);

                // 结算「每次出牌后」持续触发器（自身）与「敌方每次出牌后」持续触发器（对手）
                if (_activeTriggers.Count > 0 && frame.Src != null)
                {
                    FireTriggers(frame.Src, EffectCatalog.TrigAfterCard, true, frame.PlaySeq);
                    if (frame.Dst != null)
                    {
                        FireTriggers(frame.Dst, EffectCatalog.TrigEnemyAfterCard, false, frame.PlaySeq);
                    }
                }
            }
            catch (Exception ex)
            {
                RestoreFrameTempState(frame);
                if (_ctx != null) _ctx.Log.Error("自定义卡牌主攻后结算异常", ex);
            }
            return true;
        }

        void ApplyExhaustAndConsumeWaive(ActiveCardFrame frame)
        {
            if (frame == null || frame.CardItem == null || frame.Action == null || frame.Action.cardConfig == null) return;
            int cid = frame.Action.cardConfig.id;
            if (!PlayableCard.IsCustomCardId(cid)) return;

            PlayableCard card = _registry.FindByRuntimeCardId(cid);
            if (card == null) return;

            int star = PlayableCard.ExtractStar(cid);
            int rStar;
            StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);

            int itemPlays = IncrementCardItemPlayCount(frame.CardItem);

            // 若满足「不消耗此牌/不耗尽」条件，取消原生 OnBeforeExecuted 设置的 skip 与置灰
            if (frame.WaiveCardConsume)
            {
                frame.CardItem.skip = false;
                frame.CardItem.SetGray(false);
                return;
            }

            // 显式 ExhaustUses > 0，或卡面原始文本含 [耗尽] 时自动按 1 次耗尽生效
            int exhaustUses = plan != null ? plan.ExhaustUses : 0;
            if (exhaustUses <= 0 && card.Visual != null)
            {
                string rawDesc = star == 3 ? card.Visual.DescLv3 : (star == 2 ? card.Visual.DescLv2 : card.Visual.DescLv1);
                if (!string.IsNullOrEmpty(rawDesc) && rawDesc.IndexOf("[耗尽]", StringComparison.Ordinal) >= 0)
                {
                    exhaustUses = 1;
                }
            }

            if (exhaustUses > 0 && itemPlays >= exhaustUses)
            {
                frame.CardItem.skip = true;
                frame.CardItem.SetGray(true);
            }
        }

        // ── 回合开始 / 回合结束 / 掉血与回复触发器 ─────────────────────────

        bool OnTurnStartViaKeYin(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                IncrementTurnNumber(owner);
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(owner, EffectCatalog.TrigTurnStart, false, _playSeq);
                }
            }
            return true;
        }

        void OnTurnEndedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            RestoreAllPendingWaives();
            RestoreAllTouchedConfigs();
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                RestoreTurnActionAgainCapDelta(owner);
                if (_activeTriggers.Count > 0)
                {
                    FireTriggers(owner, EffectCatalog.TrigTurnEnd, false, _playSeq);
                }
            }
        }

        void OnAfterHpModifyPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return;
            int hpDelta = (int)h.Args[0];
            if (hpDelta == 0) return;

            BattleCharacter target = h.Instance as BattleCharacter;
            if (target == null) return;

            if (hpDelta > 0)
            {
                // 持续效果替换器：恢复生命时替换或额外转化
                if (!_inReplaceApply && _activeReplaces.Count > 0)
                {
                    bool replaced = TryRunReplaces(target, EffectCatalog.RepHeal, 0, hpDelta);
                    if (replaced)
                    {
                        _inReplaceApply = true;
                        try { target.ModifyHp(-hpDelta, 0f, false, 0, true); }
                        finally { _inReplaceApply = false; }
                    }
                }
                return;
            }

            // hpDelta < 0：实际掉血 → 记入击伤标记与本次攻击伤害统计
            int dmg = -hpDelta;
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Dst == target)
                {
                    _cardStack[i].WoundedEnemy = true;
                }
            }
            for (int i = _calcAttackStack.Count - 1; i >= 0; i--)
            {
                if (_calcAttackStack[i].Dst == target)
                {
                    _calcAttackStack[i].Wounded = true;
                    _calcAttackStack[i].DamageDealt += dmg;
                }
            }

            if (_activeTriggers.Count == 0) return;

            FireTriggers(target, EffectCatalog.TrigOnHit, false, _playSeq);
            BattleCharacter attacker = ResolveOpponent(target);
            if (attacker != null)
            {
                FireTriggers(attacker, EffectCatalog.TrigOnWound, false, _playSeq);
            }
        }

        // ── 下一次攻击附带效果 + 虚弱/破绽倍率增减（CalculateAttack & DamageInfo.Create） ─

        bool OnCalculateAttackPrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            BattleCharacter src = h.Instance as BattleCharacter;
            if (src == null) return true;
            BattleCharacter dst = ResolveOpponent(src);

            var frame = new CalcAttackFrame();
            frame.Src = src;
            frame.Dst = dst;

            // 匹配并消费「下一次攻击附带」附魔（对自制攻击牌与原版攻击牌全部生效！）
            if (_activeAttackEnchants.Count > 0 && h.Args != null && h.Args.Length >= 2 && (h.Args[1] is int))
            {
                int bonusDmg = 0;
                bool needIgnoreDef = false;
                int maxQiShi = 1;
                int maxJianYi = 1;

                for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                {
                    ActiveAttackEnchant enc = _activeAttackEnchants[i];
                    if (enc.Owner != src) continue;
                    if (enc.RegisteredOnPlaySeq == _playSeq && _cardStack.Count > 0 && _cardStack[_cardStack.Count - 1].Src == src)
                    {
                        // 同一张牌内的后续攻击不误吞同牌刚挂的「下一次攻击」？
                        // 若牌内先挂下次攻击再自身攻击则直接生效（允许“下次攻击+5，6攻”连写！）
                    }
                    if (enc.RemainingCharges <= 0)
                    {
                        _activeAttackEnchants.RemoveAt(i);
                        continue;
                    }

                    enc.RemainingCharges--;
                    if (enc.RemainingCharges <= 0) _activeAttackEnchants.RemoveAt(i);

                    bonusDmg += enc.BonusDamage;
                    if (enc.IgnoreDef) needIgnoreDef = true;
                    if (enc.QiShiMult > maxQiShi) maxQiShi = enc.QiShiMult;
                    if (enc.JianYiMult > maxJianYi) maxJianYi = enc.JianYiMult;
                    if (enc.OnHitSteps != null && enc.OnHitSteps.Count > 0)
                    {
                        if (frame.PendingOnHit == null) frame.PendingOnHit = new List<PendingOnHitEntry>();
                        var entry = new PendingOnHitEntry();
                        entry.Steps = enc.OnHitSteps;
                        entry.BaseCardId = enc.BaseCardId;
                        frame.PendingOnHit.Add(entry);
                    }
                }

                if (maxJianYi > 1)
                {
                    int curJy = src.GetBuffValue(BuffType.JianYi);
                    if (curJy > 0) bonusDmg += curJy * (maxJianYi - 1);
                }
                if (bonusDmg != 0)
                {
                    int curSrcAtk = (int)h.Args[1];
                    long nextAtk = (long)curSrcAtk + (long)bonusDmg;
                    if (nextAtk < 1) nextAtk = 1;
                    if (nextAtk > int.MaxValue) nextAtk = int.MaxValue;
                    h.Args[1] = (int)nextAtk;
                }
                if (needIgnoreDef)
                {
                    frame.SavedIgnoreDef = src.GetBuffValue(BuffType.WuShiFangYu);
                    frame.RestoreIgnoreDef = true;
                    if (frame.SavedIgnoreDef < 1) src.SetBuffValue(BuffType.WuShiFangYu, 1);
                }
                if (maxQiShi > 1)
                {
                    frame.SavedQiShiMult = src.GetBuffValue(BuffType.QiShiBeiLv);
                    frame.RestoreQiShiMult = true;
                    if (frame.SavedQiShiMult < maxQiShi) src.SetBuffValue(BuffType.QiShiBeiLv, maxQiShi);
                }
            }

            _calcAttackStack.Add(frame);
            return true;
        }

        void OnCalculateAttackPostfix(HookContext h)
        {
            if (_calcAttackStack.Count == 0) return;
            CalcAttackFrame frame = _calcAttackStack[_calcAttackStack.Count - 1];
            _calcAttackStack.RemoveAt(_calcAttackStack.Count - 1);

            if (frame.RestoreIgnoreDef && frame.Src != null)
            {
                int cur = frame.Src.GetBuffValue(BuffType.WuShiFangYu);
                if (cur > frame.SavedIgnoreDef) frame.Src.SetBuffValue(BuffType.WuShiFangYu, frame.SavedIgnoreDef);
            }
            if (frame.RestoreQiShiMult && frame.Src != null)
            {
                frame.Src.SetBuffValue(BuffType.QiShiBeiLv, frame.SavedQiShiMult);
            }

            if (frame.PendingOnHit != null && frame.Src != null && frame.Dst != null
                && !IsCharacterDead(frame.Src) && !IsCharacterDead(frame.Dst)
                && _triggerDepth < MaxTriggerRecursionDepth)
            {
                _triggerDepth++;
                try
                {
                    for (int i = 0; i < frame.PendingOnHit.Count; i++)
                    {
                        PendingOnHitEntry entry = frame.PendingOnHit[i];
                        var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, null, null, null, entry.BaseCardId);
                        adapter.SeedLocalContext(frame.DamageDealt, frame.Wounded);
                        var atkSink = new SecondaryAttackSink(this, frame.Src, frame.Dst);
                        EffectEvaluator.ExecuteAllSync(entry.Steps, adapter, adapter, atkSink.OnAttack);
                    }
                }
                catch (Exception ex)
                {
                    if (_ctx != null) _ctx.Log.Error("下一次攻击附带效果执行异常", ex);
                }
                finally
                {
                    _triggerDepth--;
                }
            }
        }

        bool OnDamageInfoCreatePrefix(HookContext h)
        {
            if (_calcAttackStack.Count == 0 || _activePotencies.Count == 0 || !ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 3 || !(h.Args[2] is int)) return true;

            int dmgTypeInt = -1;
            if (h.Args[1] is DamageType) dmgTypeInt = (int)(DamageType)h.Args[1];
            else if (h.Args[1] is int) dmgTypeInt = (int)h.Args[1];
            if (dmgTypeInt != (int)DamageType.Attack) return true;

            CalcAttackFrame top = _calcAttackStack[_calcAttackStack.Count - 1];
            BattleCharacter attacker = top.Src;
            BattleCharacter defender = top.Dst;
            if (attacker == null || defender == null) return true;

            bool hasXuRuo = attacker.HasBuff(BuffType.XuRuo) && !attacker.HasBuff(BuffType.WuShiXuRuo);
            bool hasPoZhan = defender.HasBuff(BuffType.PoZhan);
            if (!hasXuRuo && !hasPoZhan) return true;

            int xuruoDelta = hasXuRuo ? GetPotencyDeltaPct(attacker, EffectCatalog.PotencyXuRuo) : 0;
            int pozhanDelta = hasPoZhan ? GetPotencyDeltaPct(defender, EffectCatalog.PotencyPoZhan) : 0;
            if (xuruoDelta == 0 && pozhanDelta == 0) return true;

            double baseMult = 1.0;
            if (hasPoZhan)
            {
                double pz = defender.HasBuff(BuffType.YinFuYuJian)
                    ? (defender.GetBuffValue(BuffType.YinFuYuJian) / 100.0)
                    : 0.4;
                baseMult += pz;
            }
            if (hasXuRuo)
            {
                double xr = attacker.HasBuff(BuffType.YinFuYuJian)
                    ? (attacker.GetBuffValue(BuffType.YinFuYuJian) / 100.0)
                    : 0.4;
                baseMult -= xr;
            }
            if (defender.HasBuff(BuffType.QianDun)) baseMult -= 0.4;

            double newMult = baseMult + (pozhanDelta / 100.0) - (xuruoDelta / 100.0);
            if (baseMult < 0.05) baseMult = 0.05;
            if (newMult < 0.05) newMult = 0.05;

            int origDmg = (int)h.Args[2];
            if (origDmg <= 0) return true;
            double scaled = origDmg * (newMult / baseMult);
            int adjusted = (int)Math.Floor(scaled + 1e-6);
            if (adjusted < 1) adjusted = 1;
            h.Args[2] = adjusted;
            return true;
        }

        // ── 持续属性/Buff 增益修改器 + 持续效果替换器 + 非攻牌施法哨兵 ─────

        bool OnModifyTiPoPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepTiPo, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModTiPo, 0);
            return true;
        }

        bool OnModifyBuffValuePrefix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 2 || !(h.Args[1] is int)) return true;
            int buffId = 0;
            if (h.Args[0] is BuffType) buffId = (int)(BuffType)h.Args[0];
            else if (h.Args[0] is int) buffId = (int)h.Args[0];
            if (buffId <= 0 || buffId == EffectCatalog.BuffTiPo) return true;

            if (TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepBuff, buffId)) return true;
            if (EffectCatalog.IsDebuff(buffId) && TryInterceptReplaceOnDelta(h, 1, EffectCatalog.RepDebuffAny, buffId)) return true;

            if (!_inModifierApply && _activeModifiers.Count > 0)
            {
                ApplyModifierDelta(h, 1, EffectCatalog.ModBuff, buffId);
            }
            return true;
        }

        bool OnModifyDefPrefix(HookContext h)
        {
            if (TryHandleFallbackCastSentinel(h)) return true;
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepDef, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModDef, 0);
            return true;
        }

        bool OnModifyAnimaPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepAnima, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModAnima, 0);
            return true;
        }

        bool OnModifyMaxHpPrefix(HookContext h)
        {
            if (TryInterceptReplaceOnDelta(h, 0, EffectCatalog.RepMaxHp, 0)) return true;
            ApplyModifierDelta(h, 0, EffectCatalog.ModMaxHp, 0);
            return true;
        }

        bool TryInterceptReplaceOnDelta(HookContext h, int deltaArgIdx, string repSourceKind, int buffId)
        {
            if (_inReplaceApply || _activeReplaces.Count == 0 || !ArenaDetector.IsInArena()) return false;
            if (h.Args == null || h.Args.Length <= deltaArgIdx || !(h.Args[deltaArgIdx] is int)) return false;
            int delta = (int)h.Args[deltaArgIdx];
            if (delta <= 0) return false;

            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return false;

            bool replaced = TryRunReplaces(owner, repSourceKind, buffId, delta);
            if (replaced)
            {
                h.Args[deltaArgIdx] = 0;
            }
            return replaced;
        }

        bool TryRunReplaces(BattleCharacter owner, string repSourceKind, int buffId, int origDelta)
        {
            if (_inReplaceApply || _activeReplaces.Count == 0 || owner == null || origDelta <= 0) return false;
            if (_triggerDepth >= MaxTriggerRecursionDepth) return false;

            BattleCharacter opponent = ResolveOpponent(owner);
            bool anyFullReplace = false;

            _inReplaceApply = true;
            _triggerDepth++;
            try
            {
                for (int i = 0; i < _activeReplaces.Count; i++)
                {
                    ActiveReplace r = _activeReplaces[i];
                    if (r.Owner != owner) continue;
                    if (!string.Equals(r.SourceKind, repSourceKind, StringComparison.Ordinal)) continue;
                    if (repSourceKind == EffectCatalog.RepBuff && r.SourceBuffId != buffId) continue;
                    if (r.MaxTriggers > 0 && r.TriggeredCount >= r.MaxTriggers) continue;

                    r.TriggeredCount++;
                    if (r.Mode == EffectCatalog.RepModeReplace) anyFullReplace = true;

                    if (r.Steps != null && r.Steps.Count > 0 && opponent != null
                        && !IsCharacterDead(owner) && !IsCharacterDead(opponent))
                    {
                        var adapter = new BattleEffectAdapter(this, owner, opponent, null, null, null, r.BaseCardId);
                        adapter.SeedLocalContext(origDelta, false);
                        var atkSink = new SecondaryAttackSink(this, owner, opponent);
                        EffectEvaluator.ExecuteAllSync(r.Steps, adapter, adapter, atkSink.OnAttack);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("持续效果替换器执行异常", ex);
            }
            finally
            {
                _triggerDepth--;
                _inReplaceApply = false;
            }
            return anyFullReplace;
        }

        bool TryHandleFallbackCastSentinel(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return false;
            int delta = (int)h.Args[0];
            if (delta != FallbackCastSentinel) return false;

            h.Args[0] = 0;

            BattleCharacter owner = h.Instance as BattleCharacter;
            ActiveCardFrame frame = FindPendingFallbackCastFrame(owner);
            if (frame != null)
            {
                frame.PendingFallbackCast = false;
                if (frame.DeferredNonAttackPlan != null)
                {
                    ExecuteDeferredNonAttackPlan(frame, true);
                }
            }
            return true;
        }

        ActiveCardFrame FindPendingFallbackCastFrame(BattleCharacter owner)
        {
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                ActiveCardFrame f = _cardStack[i];
                if (f.PendingFallbackCast && (owner == null || f.Src == owner)) return f;
            }
            return null;
        }

        static void ArmFallbackCastAnimation(
            ActiveCardFrame frame,
            CardConfig cfg,
            StarEffectPlan deferredPlan,
            string cardName,
            int star,
            int resolvedStar)
        {
            cfg.def = FallbackCastSentinel;
            frame.TouchedConfig = cfg;
            frame.PendingFallbackCast = true;
            frame.DeferredNonAttackPlan = deferredPlan;
            frame.DeferredCardName = cardName ?? "";
            frame.DeferredStar = star;
            frame.DeferredResolvedStar = resolvedStar;
        }

        void ExecuteDeferredNonAttackPlan(ActiveCardFrame frame, bool viaCastAnim)
        {
            if (frame == null || frame.DeferredNonAttackPlan == null) return;
            StarEffectPlan plan = frame.DeferredNonAttackPlan;
            frame.DeferredNonAttackPlan = null;
            ExecuteNonAttackPlanNow(frame, plan, frame.DeferredCardName, frame.DeferredStar, frame.DeferredResolvedStar, viaCastAnim);
        }

        void ExecuteNonAttackPlanNow(
            ActiveCardFrame frame,
            StarEffectPlan plan,
            string cardName,
            int star,
            int resolvedStar,
            bool viaCastAnim)
        {
            if (frame == null || plan == null) return;
            try
            {
                if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) return;

                RegisterPlayRulesFromPlan(frame, plan);

                bool didAnyStep = false;
                if (plan.OnPlay.Count > 0)
                {
                    var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, frame.BaseCardId);
                    var cursor = new EffectStepCursor(plan.OnPlay);
                    frame.Adapter = adapter;

                    while (!cursor.IsFinished)
                    {
                        if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) break;
                        ResolvedBattleOp op = cursor.NextOp(adapter, adapter);
                        if (op == null) break;
                        if (EffectEvaluator.ApplyNonAttackOp(op, adapter))
                        {
                            ExecuteSecondaryAttack(frame.Src, frame.Dst, op);
                        }
                        didAnyStep = true;
                    }
                }

                if (_ctx != null)
                {
                    string fbNote = resolvedStar != star ? ("，回退" + N(resolvedStar) + "星") : "";
                    string animTag = viaCastAnim ? "施法动画 + " : "";
                    string detail;
                    if (didAnyStep) detail = animTag + "状态/功能生效";
                    else if (plan.Triggers.Count > 0 || plan.Modifiers.Count > 0 || plan.Replaces.Count > 0 || plan.Potencies.Count > 0)
                        detail = animTag + "持续/替换/修改器生效";
                    else
                        detail = viaCastAnim ? "施法动画（未配置出牌积木）" : "未配置出牌积木";
                    _ctx.Log.Info("[自定义出牌] " + (cardName ?? "") + "(" + N(star) + "星" + fbNote + ") -> " + detail);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义非攻击卡牌结算异常", ex);
            }
        }

        void ApplyModifierDelta(HookContext h, int deltaArgIdx, string targetKind, int buffId)
        {
            if (_inModifierApply || _activeModifiers.Count == 0 || !ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length <= deltaArgIdx || !(h.Args[deltaArgIdx] is int)) return;
            int delta = (int)h.Args[deltaArgIdx];
            if (delta <= 0) return;

            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return;

            int extra = 0;
            for (int i = 0; i < _activeModifiers.Count; i++)
            {
                ActiveModifier mod = _activeModifiers[i];
                if (mod.Owner != owner) continue;
                if (!string.Equals(mod.TargetKind, targetKind, StringComparison.Ordinal)) continue;
                if (targetKind == EffectCatalog.ModBuff && mod.BuffId != buffId) continue;
                if (mod.MaxTriggers > 0 && mod.TriggeredCount >= mod.MaxTriggers) continue;

                mod.TriggeredCount++;
                extra += mod.Bonus;
            }

            if (extra != 0)
            {
                long sum = (long)delta + (long)extra;
                if (sum < 0) sum = 0;
                h.Args[deltaArgIdx] = sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        // ── 规则注册与附魔/触发器派发 ─────────────────────────────────────

        void RegisterPassiveRulesFromPlan(BattleCharacter owner, BattleCharacter opponent, CardItem ci, StarEffectPlan plan, int baseId)
        {
            if (owner == null || plan == null) return;
            bool forcePassive = plan.IsPassiveCard;

            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                TriggerHook th = plan.Triggers[i];
                if (th == null || th.Steps.Count == 0) continue;
                if (!forcePassive && !th.PassiveInDeck) continue;
                AddActiveTrigger(owner, ci, th, baseId, 0);
            }
            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                StatModifierHook m = plan.Modifiers[i];
                if (m == null || m.Bonus == 0) continue;
                if (!forcePassive && !m.PassiveInDeck) continue;
                AddActiveModifier(owner, m);
            }
            for (int i = 0; i < plan.Replaces.Count; i++)
            {
                EffectReplaceRule r = plan.Replaces[i];
                if (r == null || r.Steps.Count == 0) continue;
                if (!forcePassive && !r.PassiveInDeck) continue;
                AddActiveReplace(owner, r, baseId);
            }
            for (int i = 0; i < plan.Potencies.Count; i++)
            {
                DebuffPotencyRule p = plan.Potencies[i];
                if (p == null || p.DeltaPct == 0) continue;
                if (!forcePassive && !p.PassiveInDeck) continue;
                BattleCharacter target = p.Target == EffectCatalog.TargetEnemy ? opponent : owner;
                if (target != null) RegisterPotency(target, p.DebuffKind, p.DeltaPct);
            }
        }

        void RegisterPlayRulesFromPlan(ActiveCardFrame frame, StarEffectPlan plan)
        {
            if (frame == null || plan == null || plan.IsPassiveCard) return;
            RegisterPlanTriggers(frame.Src, frame.CardItem, plan, frame.BaseCardId, frame.PlaySeq, true);
            RegisterPlanModifiers(frame.Src, plan, true);
            RegisterPlanReplaces(frame.Src, plan, frame.BaseCardId, true);
            RegisterPlanPotencies(frame.Src, frame.Dst, plan, true);
        }

        void RegisterPlanTriggers(BattleCharacter owner, CardItem ci, StarEffectPlan plan, int baseId, int playSeq, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Triggers.Count == 0) return;
            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                TriggerHook th = plan.Triggers[i];
                if (th == null || th.Steps.Count == 0) continue;
                if (skipPassiveInDeck && th.PassiveInDeck) continue;
                AddActiveTrigger(owner, ci, th, baseId, playSeq);
            }
        }

        void AddActiveTrigger(BattleCharacter owner, CardItem ci, TriggerHook th, int baseId, int playSeq)
        {
            var active = new ActiveTrigger();
            active.Owner = owner;
            active.Timing = th.Timing;
            active.MaxTriggers = th.MaxTriggers;
            active.TriggeredCount = 0;
            active.Steps = th.Steps;
            active.SourceCardItem = ci;
            active.RegisteredOnPlaySeq = playSeq;
            active.BaseCardId = baseId;
            _activeTriggers.Add(active);
        }

        void RegisterPlanModifiers(BattleCharacter owner, StarEffectPlan plan, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Modifiers.Count == 0) return;
            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                StatModifierHook m = plan.Modifiers[i];
                if (m == null || m.Bonus == 0) continue;
                if (skipPassiveInDeck && m.PassiveInDeck) continue;
                AddActiveModifier(owner, m);
            }
        }

        void AddActiveModifier(BattleCharacter owner, StatModifierHook m)
        {
            var active = new ActiveModifier();
            active.Owner = owner;
            active.TargetKind = m.TargetKind;
            active.BuffId = m.BuffId;
            active.Bonus = m.Bonus;
            active.MaxTriggers = m.MaxTriggers;
            active.TriggeredCount = 0;
            _activeModifiers.Add(active);
        }

        void RegisterPlanReplaces(BattleCharacter owner, StarEffectPlan plan, int baseId, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Replaces.Count == 0) return;
            for (int i = 0; i < plan.Replaces.Count; i++)
            {
                EffectReplaceRule r = plan.Replaces[i];
                if (r == null || r.Steps.Count == 0) continue;
                if (skipPassiveInDeck && r.PassiveInDeck) continue;
                AddActiveReplace(owner, r, baseId);
            }
        }

        void AddActiveReplace(BattleCharacter owner, EffectReplaceRule r, int baseId)
        {
            var active = new ActiveReplace();
            active.Owner = owner;
            active.SourceKind = r.SourceKind;
            active.SourceBuffId = r.SourceBuffId;
            active.FilterName = r.FilterName ?? "";
            active.Mode = r.Mode;
            active.MaxTriggers = r.MaxTriggers;
            active.TriggeredCount = 0;
            active.Steps = r.Steps;
            active.BaseCardId = baseId;
            _activeReplaces.Add(active);
        }

        void RegisterPlanPotencies(BattleCharacter owner, BattleCharacter opponent, StarEffectPlan plan, bool skipPassiveInDeck)
        {
            if (owner == null || plan == null || plan.Potencies.Count == 0) return;
            for (int i = 0; i < plan.Potencies.Count; i++)
            {
                DebuffPotencyRule p = plan.Potencies[i];
                if (p == null || p.DeltaPct == 0) continue;
                if (skipPassiveInDeck && p.PassiveInDeck) continue;
                BattleCharacter target = p.Target == EffectCatalog.TargetEnemy ? opponent : owner;
                if (target != null) RegisterPotency(target, p.DebuffKind, p.DeltaPct);
            }
        }

        void RegisterPotency(BattleCharacter target, string debuffKind, int deltaPct)
        {
            if (target == null || deltaPct == 0) return;
            var p = new ActivePotency();
            p.Owner = target;
            p.DebuffKind = EffectCatalog.NormalizePotencyTarget(debuffKind);
            p.DeltaPct = deltaPct;
            _activePotencies.Add(p);
        }

        int GetPotencyDeltaPct(BattleCharacter target, string debuffKind)
        {
            if (target == null || _activePotencies.Count == 0) return 0;
            int sum = 0;
            for (int i = 0; i < _activePotencies.Count; i++)
            {
                ActivePotency p = _activePotencies[i];
                if (p.Owner == target && string.Equals(p.DebuffKind, debuffKind, StringComparison.Ordinal))
                {
                    sum += p.DeltaPct;
                }
            }
            return sum;
        }

        void RegisterEnchant(BattleCharacter owner, string filterName, int charges, bool passThroughLianBeng, List<EffectStep> steps, int baseCardId)
        {
            if (owner == null || charges <= 0 || steps == null || steps.Count == 0) return;
            var enc = new ActiveEnchant();
            enc.Owner = owner;
            enc.FilterName = filterName ?? "";
            enc.RemainingCharges = charges;
            enc.PassThroughLianBeng = passThroughLianBeng;
            enc.Steps = steps;
            enc.RegisteredOnPlaySeq = _playSeq;
            enc.BaseCardId = baseCardId;
            _activeEnchants.Add(enc);
        }

        void RegisterAttackEnchant(BattleCharacter owner, int charges, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, List<EffectStep> onHitSteps, int baseCardId)
        {
            if (owner == null || charges <= 0) return;
            var enc = new ActiveAttackEnchant();
            enc.Owner = owner;
            enc.RemainingCharges = charges;
            enc.BonusDamage = bonusDamage;
            enc.IgnoreDef = ignoreDef;
            enc.QiShiMult = qiShiMult < 1 ? 1 : qiShiMult;
            enc.JianYiMult = jianYiMult < 1 ? 1 : jianYiMult;
            enc.OnHitSteps = onHitSteps;
            enc.RegisteredOnPlaySeq = _playSeq;
            enc.BaseCardId = baseCardId;
            _activeAttackEnchants.Add(enc);
        }

        bool IsCardLianBengPassThrough(CardConfig cfg)
        {
            if (cfg == null) return false;

            // 与 DarkSun.HotUpdate.dll BattleCardClassification.IsLianBeng IL 精确对齐（零反射）：
            // 原版「崩拳·连」(10000035) 及梦境连崩 (10030082 / 10040082)
            int nativeBase = CardFactory.GetBaseCardId(cfg.id);
            if (nativeBase == 10000035 || cfg.id == 10030082 || cfg.id == 10040082)
            {
                return true;
            }

            if (PlayableCard.IsCustomCardId(cfg.id))
            {
                PlayableCard custom = _registry.FindByRuntimeCardId(cfg.id);
                if (custom != null)
                {
                    int rStar;
                    StarEffectPlan p = custom.Effects.ResolvePlanForStar(PlayableCard.ExtractStar(cfg.id), out rStar);
                    if (p != null && p.IsLianBengPassThrough) return true;
                }
            }

            string name = cfg.name ?? "";
            return name.IndexOf("崩拳", StringComparison.Ordinal) >= 0
                && name.IndexOf("连", StringComparison.Ordinal) >= 0;
        }

        static bool MatchesCardFilter(BattleCharacter owner, CardConfig cfg, CardItem ci, string filterName)
        {
            if (string.IsNullOrEmpty(filterName)) return true;
            if (cfg == null) return false;
            string cardName = cfg.name ?? "";
            if (cardName.IndexOf(filterName, StringComparison.Ordinal) >= 0) return true;

            if (filterName == "崩拳")
            {
                int nativeBase = CardFactory.GetBaseCardId(cfg.id);
                if (nativeBase == 10000080 || nativeBase == 10000087) return true;
                if (owner != null && (owner.HasBuff(BuffType.BengTianBu) || owner.HasBuff(BuffType.XiaZhangPaiSuanBengQuan)))
                    return true;
                return false;
            }
            if (filterName == "云剑")
            {
                return owner != null
                    && (owner.HasBuff(BuffType.XiaZhangPaiSuanZuoYunJian)
                        || owner.HasBuff(BuffType.SuoYouPaiShiZuoYunJian)
                        || owner.HasBuff(BuffType.WanNengJian));
            }
            if (filterName == "狂剑")
            {
                return owner != null
                    && (owner.HasBuff(BuffType.XiaZhangPaiSuanZuoKuangJian)
                        || owner.HasBuff(BuffType.WanNengJian));
            }
            if (filterName == "灵剑")
            {
                return owner != null && owner.HasBuff(BuffType.WanNengJian);
            }
            if (filterName == "后招")
            {
                return cfg.desc != null && cfg.desc.IndexOf("后招", StringComparison.Ordinal) >= 0;
            }
            return false;
        }

        void FireMatchingEnchants(ActiveCardFrame frame)
        {
            if (frame == null || frame.Src == null || _activeEnchants.Count == 0) return;
            if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) return;
            if (_triggerDepth >= MaxTriggerRecursionDepth) return;

            CardConfig cfg = frame.Action != null ? frame.Action.cardConfig : null;
            bool isLianBeng = IsCardLianBengPassThrough(cfg);

            _triggerDepth++;
            try
            {
                for (int i = _activeEnchants.Count - 1; i >= 0; i--)
                {
                    ActiveEnchant enc = _activeEnchants[i];
                    if (enc.Owner != frame.Src) continue;
                    if (enc.RegisteredOnPlaySeq == frame.PlaySeq) continue;
                    if (enc.RemainingCharges <= 0)
                    {
                        _activeEnchants.RemoveAt(i);
                        continue;
                    }
                    if (!MatchesCardFilter(frame.Src, cfg, frame.CardItem, enc.FilterName)) continue;

                    // 崩拳·连顺延机制：当前牌为崩拳·连且开启顺延时，触发效果但不消耗附魔层数，顺延给第三张牌！
                    if (!(enc.PassThroughLianBeng && isLianBeng))
                    {
                        enc.RemainingCharges--;
                        if (enc.RemainingCharges <= 0) _activeEnchants.RemoveAt(i);
                    }

                    var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, enc.BaseCardId);
                    var atkSink = new SecondaryAttackSink(this, frame.Src, frame.Dst);
                    EffectEvaluator.ExecuteAllSync(enc.Steps, adapter, adapter, atkSink.OnAttack);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("下张牌附魔执行异常", ex);
            }
            finally
            {
                _triggerDepth--;
            }
        }

        void FireTriggers(BattleCharacter owner, string timing, bool skipCurrentPlaySeq, int currentSeq)
        {
            if (owner == null || _triggerDepth >= MaxTriggerRecursionDepth) return;
            if (IsCharacterDead(owner)) return;

            BattleCharacter opponent = ResolveOpponent(owner);
            if (opponent == null || IsCharacterDead(opponent)) return;

            _triggerDepth++;
            try
            {
                for (int i = 0; i < _activeTriggers.Count; i++)
                {
                    ActiveTrigger trig = _activeTriggers[i];
                    if (trig.Owner != owner) continue;
                    if (!string.Equals(trig.Timing, timing, StringComparison.Ordinal)) continue;
                    if (skipCurrentPlaySeq && trig.RegisteredOnPlaySeq == currentSeq) continue;
                    if (trig.MaxTriggers > 0 && trig.TriggeredCount >= trig.MaxTriggers) continue;

                    trig.TriggeredCount++;

                    var adapter = new BattleEffectAdapter(this, owner, opponent, null, trig.SourceCardItem, null, trig.BaseCardId);
                    var atkSink = new SecondaryAttackSink(this, owner, opponent);
                    EffectEvaluator.ExecuteAllSync(trig.Steps, adapter, adapter, atkSink.OnAttack);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义持续触发器执行异常（" + timing + "）", ex);
            }
            finally
            {
                _triggerDepth--;
            }
        }

        // ── 次级/追击攻击结算（完整同步下一次攻击附魔 + 虚弱/破绽倍率 + 木刺） ─

        internal void ExecuteSecondaryAttack(BattleCharacter src, BattleCharacter dst, ResolvedBattleOp op)
        {
            if (op == null || op.Value <= 0 || src == null) return;
            BattleCharacter target = op.TargetEnemy ? dst : src;
            if (target == null || IsCharacterDead(target)) return;

            int hits = op.Count < 1 ? 1 : op.Count;
            bool hasJianYiLiuZhuan = src.HasBuff(BuffType.JianYiLiuZhuan);
            int fengRui = src.GetBuffValue(BuffType.FengRui);

            for (int h = 0; h < hits; h++)
            {
                if (IsCharacterDead(src) || IsCharacterDead(target)) break;

                int bonusDmg = 0;
                bool enchantIgnoreDef = false;
                int qiShiMult = op.QiShiMult < 1 ? 1 : op.QiShiMult;
                int jianYiMult = op.JianYiMult < 1 ? 1 : op.JianYiMult;
                List<PendingOnHitEntry> onHitList = null;

                if (op.TargetEnemy && _activeAttackEnchants.Count > 0)
                {
                    for (int i = _activeAttackEnchants.Count - 1; i >= 0; i--)
                    {
                        ActiveAttackEnchant enc = _activeAttackEnchants[i];
                        if (enc.Owner != src) continue;
                        if (enc.RemainingCharges <= 0) { _activeAttackEnchants.RemoveAt(i); continue; }
                        enc.RemainingCharges--;
                        if (enc.RemainingCharges <= 0) _activeAttackEnchants.RemoveAt(i);

                        bonusDmg += enc.BonusDamage;
                        if (enc.IgnoreDef) enchantIgnoreDef = true;
                        if (enc.QiShiMult > qiShiMult) qiShiMult = enc.QiShiMult;
                        if (enc.JianYiMult > jianYiMult) jianYiMult = enc.JianYiMult;
                        if (enc.OnHitSteps != null && enc.OnHitSteps.Count > 0)
                        {
                            if (onHitList == null) onHitList = new List<PendingOnHitEntry>();
                            var entry = new PendingOnHitEntry();
                            entry.Steps = enc.OnHitSteps;
                            entry.BaseCardId = enc.BaseCardId;
                            onHitList.Add(entry);
                        }
                    }
                }

                long dmg = (long)op.Value + (long)bonusDmg;
                dmg += src.GetBuffValue(BuffType.JiaGong);
                dmg -= src.GetBuffValue(BuffType.JianGong);

                int qiShi = src.GetBuffValue(BuffType.QiShi);
                if (qiShi > 0) dmg += (long)qiShi * (long)qiShiMult;

                int jianYi = src.GetBuffValue(BuffType.JianYi);
                if (jianYi > 0)
                {
                    dmg += (long)jianYi * (long)jianYiMult;
                    if (!hasJianYiLiuZhuan) src.RemoveBuff(BuffType.JianYi);
                }

                if (dmg < 1) dmg = 1;

                // 叠加原版虚弱/破绽 + 自定义虚弱/破绽倍率增减
                double mult = 1.0;
                if (src.HasBuff(BuffType.XuRuo) && !src.HasBuff(BuffType.WuShiXuRuo))
                {
                    double xr = src.HasBuff(BuffType.YinFuYuJian) ? (src.GetBuffValue(BuffType.YinFuYuJian) / 100.0) : 0.4;
                    xr += GetPotencyDeltaPct(src, EffectCatalog.PotencyXuRuo) / 100.0;
                    mult -= xr;
                }
                if (target.HasBuff(BuffType.PoZhan))
                {
                    double pz = target.HasBuff(BuffType.YinFuYuJian) ? (target.GetBuffValue(BuffType.YinFuYuJian) / 100.0) : 0.4;
                    pz += GetPotencyDeltaPct(target, EffectCatalog.PotencyPoZhan) / 100.0;
                    mult += pz;
                }
                if (target.HasBuff(BuffType.QianDun)) mult -= 0.4;
                if (mult < 0.05) mult = 0.05;

                double finalDouble = Math.Floor(dmg * mult + 1e-6);
                int finalDmg = finalDouble < 1.0 ? 1 : (finalDouble > int.MaxValue ? int.MaxValue : (int)finalDouble);

                bool ignoreDef = op.IgnoreDef || enchantIgnoreDef;
                if (!ignoreDef && src.HasBuff(BuffType.WuShiFangYu))
                {
                    ignoreDef = true;
                    src.ModifyBuffValue(BuffType.WuShiFangYu, -1);
                }

                // 木刺（原生 645）：攻击时吸取等量生命
                int muCi = src.GetBuffValue(BuffType.MuCi);
                if (muCi > 0 && target != src)
                {
                    target.ModifyHp(-muCi, 0f, false, 0, false);
                    src.ModifyHp(muCi, 0f, false, 0, false);
                }

                int hpBefore = target.battleTempData != null ? target.battleTempData.hp : 0;
                DamageInfo info = DamageInfo.Create(
                    src,
                    DamageType.Attack,
                    finalDmg,
                    false,
                    !ignoreDef,
                    fengRui,
                    "FX_DefaultdHit");
                target.OnHit(info);
                int hpAfter = target.battleTempData != null ? target.battleTempData.hp : 0;
                int actualLoss = hpBefore > hpAfter ? (hpBefore - hpAfter) : 0;

                if (onHitList != null && !IsCharacterDead(src) && !IsCharacterDead(target) && _triggerDepth < MaxTriggerRecursionDepth)
                {
                    _triggerDepth++;
                    try
                    {
                        for (int k = 0; k < onHitList.Count; k++)
                        {
                            PendingOnHitEntry entry = onHitList[k];
                            var adapter = new BattleEffectAdapter(this, src, target, null, null, null, entry.BaseCardId);
                            adapter.SeedLocalContext(actualLoss, actualLoss > 0);
                            var atkSink = new SecondaryAttackSink(this, src, target);
                            EffectEvaluator.ExecuteAllSync(entry.Steps, adapter, adapter, atkSink.OnAttack);
                        }
                    }
                    finally
                    {
                        _triggerDepth--;
                    }
                }
            }
        }

        // ── 帧与计数辅助 ──────────────────────────────────────────────────

        ActiveCardFrame PopMatchingFrame(CardActionBase action)
        {
            if (_cardStack.Count == 0) return null;
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Action == action)
                {
                    ActiveCardFrame f = _cardStack[i];
                    _cardStack.RemoveAt(i);
                    return f;
                }
            }
            ActiveCardFrame top = _cardStack[_cardStack.Count - 1];
            _cardStack.RemoveAt(_cardStack.Count - 1);
            return top;
        }

        static void RestoreFrameTempState(ActiveCardFrame frame)
        {
            if (frame == null) return;
            frame.PendingFallbackCast = false;
            if (frame.TouchedConfig != null)
            {
                ResetConfigCombatFields(frame.TouchedConfig);
                frame.TouchedConfig = null;
            }
            if (frame.PendingRestoreIgnoreDef)
            {
                frame.PendingRestoreIgnoreDef = false;
                if (frame.Src != null)
                {
                    int cur = frame.Src.GetBuffValue(BuffType.WuShiFangYu);
                    if (cur > frame.SavedIgnoreDefStacks)
                    {
                        frame.Src.SetBuffValue(BuffType.WuShiFangYu, frame.SavedIgnoreDefStacks);
                    }
                }
            }
        }

        void RestoreAllTouchedConfigs()
        {
            for (int i = 0; i < _cardStack.Count; i++)
            {
                RestoreFrameTempState(_cardStack[i]);
            }
        }

        static void ResetConfigCombatFields(CardConfig cfg)
        {
            if (cfg == null) return;
            cfg.attack = 0;
            cfg.attackCount = 0;
            cfg.randomAttack = 0;
            cfg.def = 0;
            cfg.randomDef = 0;
            cfg.jianYi = 0;
            cfg.guaXiang = 0;
        }

        int IncrementCardItemPlayCount(CardItem item)
        {
            if (item == null) return 0;
            for (int i = 0; i < _cardItemPlays.Count; i++)
            {
                if (_cardItemPlays[i].Item == item)
                {
                    _cardItemPlays[i].Count++;
                    return _cardItemPlays[i].Count;
                }
            }
            var entry = new CardItemPlayCounter();
            entry.Item = item;
            entry.Count = 1;
            _cardItemPlays.Add(entry);
            return 1;
        }

        int GetTurnNumber(BattleCharacter owner)
        {
            if (owner == null) return 1;
            for (int i = 0; i < _turnCounts.Count; i++)
            {
                if (_turnCounts[i].Owner == owner) return _turnCounts[i].Value > 0 ? _turnCounts[i].Value : 1;
            }
            return 1;
        }

        void IncrementTurnNumber(BattleCharacter owner)
        {
            if (owner == null) return;
            for (int i = 0; i < _turnCounts.Count; i++)
            {
                if (_turnCounts[i].Owner == owner)
                {
                    _turnCounts[i].Value++;
                    return;
                }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = 1;
            _turnCounts.Add(entry);
        }

        void AddTurnActionAgainCapDelta(BattleCharacter owner, int delta)
        {
            if (owner == null || delta == 0) return;
            for (int i = 0; i < _turnActionAgainCapDeltas.Count; i++)
            {
                if (_turnActionAgainCapDeltas[i].Owner == owner)
                {
                    _turnActionAgainCapDeltas[i].Value += delta;
                    return;
                }
            }
            var entry = new CharacterCounter();
            entry.Owner = owner;
            entry.Value = delta;
            _turnActionAgainCapDeltas.Add(entry);
        }

        void RestoreTurnActionAgainCapDelta(BattleCharacter owner)
        {
            if (owner == null || owner.battleTempData == null) return;
            for (int i = _turnActionAgainCapDeltas.Count - 1; i >= 0; i--)
            {
                if (_turnActionAgainCapDeltas[i].Owner != owner) continue;
                int d = _turnActionAgainCapDeltas[i].Value;
                _turnActionAgainCapDeltas.RemoveAt(i);
                int next = owner.battleTempData.actionAgainPerRound - d;
                if (next < 1) next = 1;
                if (next > 8) next = 8;
                owner.battleTempData.actionAgainPerRound = next;
            }
        }

        CardProgressEntry GetOrCreateProgress(BattleCharacter owner, int baseCardId)
        {
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e;
            }
            var created = new CardProgressEntry();
            created.Owner = owner;
            created.BaseCardId = baseCardId;
            _cardProgress.Add(created);
            return created;
        }

        int GetCardGrowth(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return 0;
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e.GrowthValue;
            }
            return 0;
        }

        void AddCardGrowth(BattleCharacter owner, int baseCardId, int delta)
        {
            if (owner == null || baseCardId <= 0 || delta == 0) return;
            CardProgressEntry e = GetOrCreateProgress(owner, baseCardId);
            long next = (long)e.GrowthValue + (long)delta;
            if (next < 0) next = 0;
            if (next > 99999) next = 99999;
            e.GrowthValue = (int)next;
        }

        int GetCardPlayCount(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return 0;
            for (int i = 0; i < _cardProgress.Count; i++)
            {
                CardProgressEntry e = _cardProgress[i];
                if (e.Owner == owner && e.BaseCardId == baseCardId) return e.PlayCount;
            }
            return 0;
        }

        void IncrementCardPlayCount(BattleCharacter owner, int baseCardId)
        {
            if (owner == null || baseCardId <= 0) return;
            CardProgressEntry e = GetOrCreateProgress(owner, baseCardId);
            e.PlayCount++;
        }

        static string GetCharacterUid(BattleCharacter c)
        {
            if (c == null || c.battleTempData == null || c.battleTempData.playerData == null
                || c.battleTempData.playerData.publicData == null)
            {
                return "";
            }
            return c.battleTempData.playerData.publicData.uid ?? "";
        }

        static BattleCharacter ResolveOpponent(BattleCharacter c)
        {
            if (c == null) return null;
            if (c.defaultOpponentTarget != null) return c.defaultOpponentTarget;
            BattleExecuter ex = c.battleExecuter;
            if (ex == null) return null;
            return c == ex.leftCharacter ? ex.rightCharacter : ex.leftCharacter;
        }

        static bool IsCharacterDead(BattleCharacter c)
        {
            return c != null && c.battleTempData != null && c.battleTempData.hp <= 0;
        }

        static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }
    }
}
#endif
