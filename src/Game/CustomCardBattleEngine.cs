#if YX_GAME
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using ArenaCardDiy.Core;
using Proto;
using Yx.ModSdk;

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
    public sealed partial class CustomCardBattleEngine
    {
        const int MaxTriggerRecursionDepth = 4;
        const int FallbackCastSentinel = 1999999999;

        sealed class ActiveCardFrame
        {
            public CardActionBase Action;
            public object ExecContext;
            public BattleCardInfo CardInfo;
            public int GridPos = -1;
            public bool HouZhaoEvaluated;
            public bool HouZhaoResult;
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
            public int AttackHitCount;
            public bool DidAttack;
            public bool DepletedAnima;
            public string LastSkippedCardName = "";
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
            public object Execution;
            public AttackPotency Potency;
            public BattleCharacter Src;
            public BattleCharacter Dst;
            public bool Skipped;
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
            public int SeedDelta;
            public string SharedKey = "";
            public List<EffectStep> Steps;
            public CardItem SourceCardItem;
            public int RegisteredOnPlaySeq;
            public int BaseCardId;
        }

        sealed class ActiveStatAlias
        {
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
            public bool DidAttack;
        }

        sealed class SharedFireEntry
        {
            public BattleCharacter Owner;
            public string Key;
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
            public bool BeforeCard;
            public int CardsSinceRegistered;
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
            public string FilterName;
            public bool PassThroughLianBeng;
            public ValueExpr BonusExpr;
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
            readonly CardActionBase _action;
            readonly CardItem _cardItem;
            readonly ActiveCardFrame _frame;
            readonly BattleCardInfo _cardInfo;
            readonly object _execContext;
            readonly int _baseCardId;
            int _localLastDelta;
            bool _localWounded;
            int _localEnchantGap;
            bool _localHouZhaoEvaluated;
            bool _localHouZhaoResult;
            string _localSkippedCardName = "";

            public BattleEffectAdapter(
                CustomCardBattleEngine engine,
                BattleCharacter src,
                BattleCharacter dst,
                CardActionBase action,
                CardItem cardItem,
                ActiveCardFrame frame,
                int baseCardId)
                : this(engine, src, dst, action, cardItem, frame, frame != null ? frame.CardInfo : null, frame != null ? frame.ExecContext : null, baseCardId)
            {
            }

            public BattleEffectAdapter(
                CustomCardBattleEngine engine,
                BattleCharacter src,
                BattleCharacter dst,
                CardActionBase action,
                CardItem cardItem,
                ActiveCardFrame frame,
                BattleCardInfo cardInfo,
                object execContext,
                int baseCardId)
            {
                _engine = engine;
                _src = src;
                _dst = dst;
                _action = action;
                _cardItem = cardItem;
                _frame = frame;
                _cardInfo = cardInfo;
                _execContext = execContext ?? (frame != null ? frame.ExecContext : null);
                _baseCardId = baseCardId;
            }

            BattleCardInfo ResolveCurrentCardInfo()
            {
                if (_frame != null && _frame.CardInfo != null) return _frame.CardInfo;
                if (_cardInfo != null) return _cardInfo;
                int gp = ResolveCurrentGridPos();
                return (_src != null && gp >= 0) ? SafeGetBattleCardInfo(_src, gp) : null;
            }

            int ResolveCurrentGridPos()
            {
                if (_frame != null && _frame.GridPos >= 0) return _frame.GridPos;
                BattleCardInfo info = (_frame != null && _frame.CardInfo != null) ? _frame.CardInfo : _cardInfo;
                return ResolveGridPos(_src, _cardItem, info);
            }

            public void SeedLocalContext(int lastDelta, bool wounded)
            {
                _localLastDelta = lastDelta < 0 ? 0 : lastDelta;
                _localWounded = wounded;
            }

            public void SeedEnchantGap(int gap)
            {
                _localEnchantGap = gap < 0 ? 0 : gap;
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
                return CharGetBuffValue(Pick(enemy), BuffType.TiPo);
            }

            public int GetTiPoMax(bool enemy)
            {
                return CharGetBuffValue(Pick(enemy), BuffType.TiPoShangXian);
            }

            public int GetBuff(bool enemy, int buffId)
            {
                if (buffId <= 0) return 0;
                BattleCharacter c = Pick(enemy);
                int v = CharGetBuffValue(c, (BuffType)buffId);
                if (c != null && _engine._activeStatAliases.Count > 0 && !_engine._inAliasRead)
                {
                    int bonus = _engine.GetStatAliasBonus(c, buffId);
                    if (bonus > 0)
                    {
                        long sum = (long)v + (long)bonus;
                        v = sum > int.MaxValue ? int.MaxValue : (int)sum;
                    }
                }
                return v;
            }

            public int GetDebuffCount(bool enemy)
            {
                return CharGetDebuffCount(Pick(enemy));
            }

            public int GetDebuffTypeCount(bool enemy)
            {
                return CharGetDebuffTypeCount(Pick(enemy));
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
                    if (CharHasBuff(c, (BuffType)EffectCatalog.ZongZiBuffIds[i])) total++;
                }
                return total;
            }

            public bool IsLianYun()
            {
                return CharHasBuff(_src, BuffType.LianYun);
            }

            public bool IsXianJi()
            {
                BattleCardInfo info = ResolveCurrentCardInfo();
                if (info != null) return !info.hasUsed;
                return _engine.GetTurnNumber(_src) <= 1;
            }

            public bool IsXianShou()
            {
                return _src != null && _engine._firstMover == _src;
            }

            public bool IsHouZhao()
            {
                if (_src == null) return false;
                if (_frame != null && _frame.HouZhaoEvaluated) return _frame.HouZhaoResult;
                if (_localHouZhaoEvaluated) return _localHouZhaoResult;

                bool res = false;
                object execCtx = _execContext ?? (_frame != null ? _frame.ExecContext : null);
                bool usedNative = false;
                if (execCtx != null)
                {
                    try
                    {
                        usedNative = _engine.EnsureNativeScope().TryCheckHouZhao(execCtx, out res);
                    }
                    catch (Exception)
                    {
                        usedNative = false;
                    }
                }
                if (!usedNative)
                {
                    BattleCardInfo info = ResolveCurrentCardInfo();
                    if (info != null && info.hasUsed)
                    {
                        res = true;
                    }
                    else if (CharHasBuff(_src, BuffType.XianFaZhiRen))
                    {
                        res = true;
                    }
                    else if (CharHasBuff(_src, BuffType.XiaCiHouZhaoZhiJieChuFa))
                    {
                        _src.ModifyBuffValue(BuffType.XiaCiHouZhaoZhiJieChuFa, -1);
                        res = true;
                    }
                }

                _localHouZhaoEvaluated = true;
                _localHouZhaoResult = res;
                if (_frame != null)
                {
                    _frame.HouZhaoEvaluated = true;
                    _frame.HouZhaoResult = res;
                }
                return res;
            }

            public bool IsXingWei()
            {
                if (_src == null) return false;
                if (CharHasBuff(_src, (BuffType)708)) return true;
                int gp = ResolveCurrentGridPos();
                return gp >= 0 && _src.IsXingWei(gp);
            }

            public int GetSlotIndex()
            {
                int gp = ResolveCurrentGridPos();
                return gp >= 0 ? (gp + 1) : 0;
            }

            public int GetTurnNumber()
            {
                return _engine.GetTurnNumber(_src);
            }

            public string GetNeighborCardName(bool next)
            {
                CardConfig neighbor = GetNeighborCardConfig(next);
                return (neighbor != null && neighbor.name != null) ? neighbor.name : "";
            }

            public bool MatchesNeighbor(bool next, string keyword)
            {
                if (string.IsNullOrEmpty(keyword)) return false;
                CardConfig neighbor = GetNeighborCardConfig(next);
                return MatchesCardFilter(_src, neighbor, null, keyword);
            }

            public string GetLastSkippedCardName()
            {
                if (_frame != null && !string.IsNullOrEmpty(_frame.LastSkippedCardName)) return _frame.LastSkippedCardName;
                return _localSkippedCardName ?? "";
            }

            CardConfig GetNeighborCardConfig(bool next)
            {
                int gp = ResolveCurrentGridPos();
                if (_src == null || gp < 0) return null;
                try
                {
                    return next
                        ? CardActionBase.GetNextGridCardConfig(_src, gp)
                        : CardActionBase.GetPreviousGridCardConfig(_src, gp);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            public bool IsWuXingActive(int buffId)
            {
                if (_src == null) return false;
                if (buffId <= 0)
                {
                    return _src.GetWuXingActiveCount() > 0
                        || CharHasBuff(_src, BuffType.UsedWuXing)
                        || CharHasBuff(_src, BuffType.XiaZhangPaiJiHuoWuXing);
                }
                if (CharHasBuff(_src, BuffType.XiaZhangPaiJiHuoWuXing)) return true;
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

            public int GetUniqueKeywordPlayedCount(bool enemy, string filterName)
            {
                return _engine.GetUniqueKeywordPlayedCount(Pick(enemy), filterName);
            }

            public int GetDeckKeywordCount(bool enemy, string filterName)
            {
                return _engine.GetDeckKeywordCount(Pick(enemy), filterName);
            }

            public int GetLastPlayedCardAttacked(bool enemy)
            {
                return _engine.GetLastPlayedCardAttacked(Pick(enemy));
            }

            public int GetRecentUnattackedCount(bool enemy, int lookback)
            {
                return _engine.GetRecentUnattackedCount(Pick(enemy), lookback);
            }

            public int GetTurnAttackCount(bool enemy)
            {
                return _engine.GetTurnAttackCount(Pick(enemy));
            }

            public int GetTurnPlayCount(bool enemy)
            {
                return _engine.GetTurnPlayCount(Pick(enemy));
            }

            public int GetPrevTurnDefGained(bool enemy)
            {
                return _engine.GetPrevTurnDefGained(Pick(enemy));
            }

            public int GetEnchantGap()
            {
                return _localEnchantGap;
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
                if (CharHasBuff(src, BuffType.GuaXiang))
                {
                    src.ModifyBuffValue(BuffType.GuaXiang, -1);
                    src.ModifyBuffValue(BuffType.GuaXiangShengXiaoCiShu, 1);
                    return true;
                }
                return false;
            }

            public int ApplyDef(bool enemy, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || delta == 0) return 0;
                int before = c.battleTempData != null ? c.battleTempData.def : 0;
                c.ModifyDef(delta, true, "FX_Def");
                int after = c.battleTempData != null ? c.battleTempData.def : before;
                return after > before ? (after - before) : 0;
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
                object execCtx = _execContext ?? (_frame != null ? _frame.ExecContext : null);
                try
                {
                    if (_engine.EnsureNativeScope().ApplyDamage(_src, c, info, execCtx))
                    {
                        return;
                    }
                }
                catch (Exception ex)
                {
                    if (_engine._ctx != null) _engine._ctx.Log.Warn("ApplyDamage 调用失败，回退 OnHit：" + ex.Message);
                }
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
                    c.characterUI.SetTipoUI(CharGetBuffValue(c, BuffType.TiPo), CharGetBuffValue(c, BuffType.TiPoShangXian));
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

            public int ModifyBuffNoOverflowDef(bool enemy, int buffId, int delta)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || buffId <= 0 || delta <= 0) return 0;
                BattleCharacter prevOwner = _engine._suppressQiShiOverflowOwner;
                int prevCap = _engine._capturedQiShiOverflow;
                _engine._suppressQiShiOverflowOwner = c;
                _engine._capturedQiShiOverflow = 0;
                int overflow = 0;
                try
                {
                    c.ModifyBuffValue((BuffType)buffId, delta);
                    overflow = _engine._capturedQiShiOverflow;
                }
                finally
                {
                    _engine._suppressQiShiOverflowOwner = prevOwner;
                    _engine._capturedQiShiOverflow = prevCap;
                }
                return overflow > 0 ? overflow : 0;
            }

            public void RemoveBuff(bool enemy, int buffId)
            {
                BattleCharacter c = Pick(enemy);
                if (c != null && buffId > 0) CharRemoveBuff(c, (BuffType)buffId);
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
                        int cur = CharGetBuffValue(from, bt);
                        if (cur <= 0) continue;
                        CharRemoveBuff(from, bt);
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
                        int cur = CharGetBuffValue(from, bt);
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
                int have = CharGetBuffValue(from, targetBt);
                if (have <= 0) return 0;
                int move = (amount <= 0 || amount >= have) ? have : amount;
                if (move >= have) CharRemoveBuff(from, targetBt);
                else from.ModifyBuffValue(targetBt, -move);
                to.ModifyBuffValue(targetBt, move);
                return move;
            }

            public int CleanseDebuff(bool enemy, int count)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return 0;
                int before = CharGetDebuffCount(c);
                c.RemoveAllDebuff(count);
                int after = CharGetDebuffCount(c);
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
                    int cur = CharGetBuffValue(c, bt);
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
                return buffId > 0 ? CharGetBuffValue(_src, (BuffType)buffId) : 0;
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

            public void RegisterEnchantNext(string filterName, int count, bool passThroughLianBeng, bool beforeCard, List<EffectStep> steps)
            {
                _engine.RegisterEnchant(_src, filterName, count, passThroughLianBeng, beforeCard, steps, _baseCardId);
            }

            public void RegisterEnchantNextAttack(int count, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, string filterName, bool passThroughLianBeng, ValueExpr bonusExpr, List<EffectStep> onHitSteps)
            {
                _engine.RegisterAttackEnchant(_src, count, bonusDamage, ignoreDef, qiShiMult, jianYiMult, filterName, passThroughLianBeng, bonusExpr, onHitSteps, _baseCardId);
            }

            public void RegisterStatAlias(bool enemy, string sourceStat, int targetBuffId, int durationTurns)
            {
                _engine.RegisterStatAlias(Pick(enemy), sourceStat, targetBuffId, durationTurns);
            }

            public void RegisterCostSub(string filterName, string resource, int buffId, int costAmount, int durationTurns)
            {
                _engine.RegisterCostSub(_src, filterName, resource, buffId, costAmount, durationTurns);
            }

            public void RegisterTimedTrigger(string timing, string filterName, int threshold, int durationTurns, int maxTriggers, int seedDelta, string sharedKey, List<EffectStep> steps)
            {
                _engine.RegisterTimedTrigger(_src, _cardItem, timing, filterName, threshold, durationTurns, maxTriggers, seedDelta, sharedKey, steps, _baseCardId);
            }

            public void RegisterDamageReduce(bool enemy, int charges, int reduceAmount, int durationTurns)
            {
                _engine.RegisterDamageReduce(Pick(enemy), charges, reduceAmount, durationTurns);
            }

            public void ActivateNextWuXing()
            {
                int gp = ResolveCurrentGridPos();
                if (_src == null || gp < 0) return;
                try
                {
                    CardConfig nextCfg = CardActionBase.GetNextGridCardConfig(_src, gp);
                    if (nextCfg != null && !string.IsNullOrEmpty(nextCfg.name))
                    {
                        _src.ActiveWuXingInName(nextCfg.name);
                    }
                }
                catch (Exception) { }
            }

            public int ActivateUnattackedWuXing()
            {
                return _engine.ActivateUnattackedWuXing(_src);
            }

            public void GrantActionAgain()
            {
                CharSetBuffValue(_src, BuffType.ExActionAgain, 1);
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

            public void AddXingWei(string mode)
            {
                int curGrid = ResolveCurrentGridPos();
                if (_src == null || curGrid < 0) return;
                int targetGrid = curGrid;
                if (mode == "next")
                {
                    try { targetGrid = CardActionBase.GetNextGrid(_src, curGrid); }
                    catch (Exception) { targetGrid = (curGrid + 1) % 8; }
                }
                else if (mode == "prev")
                {
                    try { targetGrid = CardActionBase.GetPreviousGrid(_src, curGrid); }
                    catch (Exception) { targetGrid = (curGrid + 7) % 8; }
                }
                _src.AddXingWei(targetGrid, true);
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
        readonly List<ActiveStatAlias> _activeStatAliases = new List<ActiveStatAlias>();
        readonly List<ActiveCostSub> _activeCostSubs = new List<ActiveCostSub>();
        readonly DamageReduceTracker _damageReduces = new DamageReduceTracker();
        SecondaryAttackScope _nativeScope;

        internal SecondaryAttackScope EnsureNativeScope()
        {
            if (_nativeScope == null) _nativeScope = new SecondaryAttackScope();
            return _nativeScope;
        }
        readonly int[] _defBeforeStack = new int[16];
        int _defBeforeDepth;
        readonly int[] _buffBeforeStack = new int[16];
        readonly int[] _buffIdStack = new int[16];
        int _buffBeforeDepth;
        readonly int[] _animaBeforeStack = new int[16];
        int _animaBeforeDepth;
        readonly List<CardProgressEntry> _cardProgress = new List<CardProgressEntry>();
        readonly List<CardItemPlayCounter> _cardItemPlays = new List<CardItemPlayCounter>();
        readonly List<PlayedCardRecord> _playedCards = new List<PlayedCardRecord>();
        readonly List<CharacterCounter> _turnCounts = new List<CharacterCounter>();
        readonly List<CharacterCounter> _turnAttackCounts = new List<CharacterCounter>();
        readonly List<CharacterCounter> _turnPlayCounts = new List<CharacterCounter>();
        readonly List<CharacterCounter> _curTurnDefGained = new List<CharacterCounter>();
        readonly List<CharacterCounter> _prevTurnDefGained = new List<CharacterCounter>();
        readonly List<BattleCharacter> _awaitingPostDefTurnStart = new List<BattleCharacter>();
        readonly List<SharedFireEntry> _sharedFiredThisTurn = new List<SharedFireEntry>();
        readonly List<CharacterCounter> _turnActionAgainCapDeltas = new List<CharacterCounter>();
        readonly List<RefinedRecord> _refinedCards = new List<RefinedRecord>();
        readonly List<BattleCharacter> _knownChars = new List<BattleCharacter>();
        readonly BattleRngBox _rng = new BattleRngBox();

        // ── 2026-12-31 新版 BattleTempData.buffs / BattleCardInfo / 内部上下文辅助 ─

        static FieldInfo s_fiBbmTempData;
        static bool s_bbmProbed;
        static FieldInfo s_fiCtxSrc;
        static FieldInfo s_fiCtxDst;
        static FieldInfo s_fiCtxCardItem;
        static FieldInfo s_fiCtxCardInfo;
        static bool s_ctxProbed;
        static FieldInfo s_fiTempBuffs;
        static bool s_tempBuffsProbed;

        static IDictionary GetRawBuffDict(BattleCharacter c)
        {
            if (c == null || c.battleTempData == null) return null;
            if (!s_tempBuffsProbed)
            {
                s_tempBuffsProbed = true;
                s_fiTempBuffs = typeof(BattleTempData).GetField("buffs", BindingFlags.Public | BindingFlags.Instance);
            }
            return s_fiTempBuffs != null ? (s_fiTempBuffs.GetValue(c.battleTempData) as IDictionary) : null;
        }

        static bool CharHasBuff(BattleCharacter c, BuffType bt)
        {
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return false;
            int key = (int)bt;
            if (!dict.Contains(key)) return false;
            object val = dict[key];
            return val is int && (int)val > 0;
        }

        static int CharGetBuffValue(BattleCharacter c, BuffType bt)
        {
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return 0;
            int key = (int)bt;
            if (!dict.Contains(key)) return 0;
            object val = dict[key];
            return val is int ? (int)val : 0;
        }

        static void CharSetBuffValue(BattleCharacter c, BuffType bt, int val)
        {
            if (val <= 0)
            {
                CharRemoveBuff(c, bt);
                return;
            }
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return;
            dict[(int)bt] = val;
            if (c.characterUI != null)
            {
                try { c.characterUI.RefreshBuff(bt, val); } catch (Exception) { }
            }
        }

        static void CharRemoveBuff(BattleCharacter c, BuffType bt)
        {
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return;
            int key = (int)bt;
            if (!dict.Contains(key)) return;
            dict.Remove(key);
            if (c.characterUI != null)
            {
                try { c.characterUI.RefreshBuff(bt, 0); } catch (Exception) { }
            }
        }

        static int CharGetDebuffCount(BattleCharacter c)
        {
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return 0;
            int total = 0;
            foreach (DictionaryEntry de in dict)
            {
                if (!(de.Key is int) || !(de.Value is int)) continue;
                int v = (int)de.Value;
                if (v <= 0) continue;
                int id = (int)de.Key;
                if (EffectCatalog.IsDebuff(id) || ConfigManager.GetBuffCategory((BuffType)id) == BuffCategory.Negative)
                {
                    total += v;
                }
            }
            return total;
        }

        static int CharGetDebuffTypeCount(BattleCharacter c)
        {
            IDictionary dict = GetRawBuffDict(c);
            if (dict == null) return 0;
            int types = 0;
            foreach (DictionaryEntry de in dict)
            {
                if (!(de.Key is int) || !(de.Value is int)) continue;
                if ((int)de.Value <= 0) continue;
                int id = (int)de.Key;
                if (EffectCatalog.IsDebuff(id) || ConfigManager.GetBuffCategory((BuffType)id) == BuffCategory.Negative)
                {
                    types++;
                }
            }
            return types;
        }

        static bool TryReadExecutionContext(object ctxObj, out BattleCharacter src, out BattleCharacter dst, out CardItem cardItem, out BattleCardInfo cardInfo)
        {
            src = null;
            dst = null;
            cardItem = null;
            cardInfo = null;
            if (ctxObj == null) return false;
            if (!s_ctxProbed)
            {
                s_ctxProbed = true;
                Type t = ctxObj.GetType();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                s_fiCtxSrc = t.GetField("src", flags);
                s_fiCtxDst = t.GetField("dst", flags);
                s_fiCtxCardItem = t.GetField("cardItem", flags);
                s_fiCtxCardInfo = t.GetField("battleCardInfo", flags);
            }
            if (s_fiCtxSrc != null) src = s_fiCtxSrc.GetValue(ctxObj) as BattleCharacter;
            if (s_fiCtxDst != null) dst = s_fiCtxDst.GetValue(ctxObj) as BattleCharacter;
            if (s_fiCtxCardItem != null) cardItem = s_fiCtxCardItem.GetValue(ctxObj) as CardItem;
            if (s_fiCtxCardInfo != null) cardInfo = s_fiCtxCardInfo.GetValue(ctxObj) as BattleCardInfo;
            return src != null;
        }

        static BattleCardInfo SafeGetBattleCardInfo(BattleCharacter owner, int gridPos)
        {
            if (owner == null || gridPos < 0 || owner.battleTempData == null) return null;
            List<BattleCardInfo> infos = owner.battleTempData.battleCardInfos;
            if (infos == null || gridPos >= infos.Count) return null;
            return infos[gridPos];
        }

        static int ResolveGridPos(BattleCharacter owner, CardItem item, BattleCardInfo info)
        {
            if (info != null && info.gridPos >= 0) return info.gridPos;
            if (owner == null || item == null) return -1;
            List<CardItem> deck = owner.GetBattleDeckCardItemList();
            if (deck != null)
            {
                for (int i = 0; i < deck.Count; i++)
                {
                    if (deck[i] == item) return i;
                }
            }
            if (owner.characterUI != null && owner.characterUI.battleCardItems != null)
            {
                List<CardItem> uiItems = owner.characterUI.battleCardItems;
                for (int i = 0; i < uiItems.Count; i++)
                {
                    if (uiItems[i] == item) return i;
                }
            }
            return -1;
        }

        static bool IsDeckItemSkipped(BattleCharacter owner, CardItem item)
        {
            int gp = ResolveGridPos(owner, item, null);
            BattleCardInfo info = SafeGetBattleCardInfo(owner, gp);
            return info != null && info.skip;
        }

        static void SetDeckCardSkip(BattleCharacter owner, BattleCardInfo info, CardItem item, bool skip)
        {
            if (info != null)
            {
                info.skip = skip;
                return;
            }
            int gp = ResolveGridPos(owner, item, null);
            BattleCardInfo resolved = SafeGetBattleCardInfo(owner, gp);
            if (resolved != null) resolved.skip = skip;
        }

        static void SwapDeckGridCards(BattleCharacter owner, int gridA, int gridB)
        {
            if (owner == null || gridA == gridB) return;
            BattleCardInfo infoA = SafeGetBattleCardInfo(owner, gridA);
            BattleCardInfo infoB = SafeGetBattleCardInfo(owner, gridB);
            if (infoA == null || infoB == null) return;
            int idA = infoA.id;
            int idB = infoB.id;
            if (idA <= 0 || idB <= 0) return;

            bool usedA = infoA.hasUsed;
            bool usedB = infoB.hasUsed;
            bool skipA = infoA.skip;
            bool skipB = infoB.skip;

            infoA.id = idB;
            infoB.id = idA;
            infoA.hasUsed = usedB;
            infoB.hasUsed = usedA;
            infoA.skip = skipB;
            infoB.skip = skipA;

            List<CardItem> deck = owner.GetBattleDeckCardItemList();
            if (deck != null)
            {
                if (gridA >= 0 && gridA < deck.Count && deck[gridA] != null)
                {
                    try { deck[gridA].InitData(idB, CardUseType.斗法阶段, 0, null, null); } catch (Exception) { }
                }
                if (gridB >= 0 && gridB < deck.Count && deck[gridB] != null)
                {
                    try { deck[gridB].InitData(idA, CardUseType.斗法阶段, 0, null, null); } catch (Exception) { }
                }
            }
        }

        void TrackBattleChar(BattleCharacter c)
        {
            if (c == null) return;
            for (int i = 0; i < _knownChars.Count; i++)
            {
                if (_knownChars[i] == c) return;
            }
            _knownChars.Add(c);
        }

        BattleCharacter ResolveOwnerByBuffManager(object mgrObj)
        {
            if (mgrObj == null) return null;
            if (!s_bbmProbed)
            {
                s_bbmProbed = true;
                s_fiBbmTempData = mgrObj.GetType().GetField("m_BattleTempData", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            BattleTempData td = s_fiBbmTempData != null ? (s_fiBbmTempData.GetValue(mgrObj) as BattleTempData) : null;
            if (td == null) return null;
            for (int i = 0; i < _knownChars.Count; i++)
            {
                BattleCharacter c = _knownChars[i];
                if (c != null && c.battleTempData == td) return c;
            }
            return null;
        }

        BattleCharacter _firstMover;
        BattleCharacter _pendingJumpToSelf;
        BattleCharacter _pendingSkipSelfOwner;
        int _pendingSkipSelfCount;
        bool _inDeferredSkip;
        BattleCharacter _suppressQiShiOverflowOwner;
        int _capturedQiShiOverflow;
        BattleCharacter _checkAnimaBeforeOwner;
        int _checkAnimaBeforeVal;
        BattleCharacter _lastDepletedAnimaOwner;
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
            // 全部采用非虚、与 com.yx.arena 57 个钩子零重叠的站点
            _ctx.Hooks.TryPrefix("BattleExecuter", "BeforeBattleStarted", 2, OnBeforeBattleStarted);
            _ctx.Hooks.TryPostfix("FaZeFunctions", "OnBattleStarted", 1, OnFaZeBattleStartedPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "TriggerOpening", 4, OnTriggerOpeningPrefix);
            _ctx.Hooks.TryPostfix("ReadyLayer", "OnRefineSucceed", 1, OnRefineSucceedPostfix);

            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAnima", 1, OnCheckAnimaPrefix);
            _ctx.Hooks.TryPostfix("CardActionBase", "CheckAnima", 1, OnCheckAnimaPostfix);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsBeforeCard", 1, OnBeforeCardAdjacent);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsAfterCard", 1, OnAfterCardAdjacent);
            _ctx.Hooks.TryPostfix("BattleCharacter", "PushCard", 1, OnPushCardPostfix);

            _ctx.Hooks.TryPostfix("BattleCharacter", "OnTurnEnded", 0, OnTurnEndedPostfix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "AfterHpModifyEffect", 1, OnAfterHpModifyPostfix);

            _ctx.Hooks.TryPrefix("BattleCharacter", "CalculateAttack", 3, OnCalculateAttackPrefix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "CalculateAttack", 3, OnCalculateAttackPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ApplyDamage", 3, OnApplyDamagePrefix);

            // 持续属性/Buff 修改器与效果替换器；ModifyDef 同时承接纯状态/Buff 牌原生施法动画的 OnCast 哨兵
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyTiPo", 1, OnModifyTiPoPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyBuffValue", 2, OnModifyBuffValuePrefix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "ModifyBuffValue", 2, OnModifyBuffValuePostfix);
            _modifyDefHookInstalled = _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyDef", 3, OnModifyDefPrefix) != null;
            _ctx.Hooks.TryPostfix("BattleCharacter", "ModifyDef", 3, OnModifyDefPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyAnima", 2, OnModifyAnimaPrefix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "ModifyAnima", 2, OnModifyAnimaPostfix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyMaxHp", 2, OnModifyMaxHpPrefix);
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
            _activeStatAliases.Clear();
            _activeCostSubs.Clear();
            _damageReduces.Clear();
            _defBeforeDepth = 0;
            _buffBeforeDepth = 0;
            _animaBeforeDepth = 0;
            _cardProgress.Clear();
            _cardItemPlays.Clear();
            _playedCards.Clear();
            _turnCounts.Clear();
            _turnAttackCounts.Clear();
            _turnPlayCounts.Clear();
            _curTurnDefGained.Clear();
            _prevTurnDefGained.Clear();
            _awaitingPostDefTurnStart.Clear();
            _sharedFiredThisTurn.Clear();
            _turnActionAgainCapDeltas.Clear();
            _knownChars.Clear();
            _firstMover = null;
            _pendingJumpToSelf = null;
            _pendingSkipSelfOwner = null;
            _pendingSkipSelfCount = 0;
            _inDeferredSkip = false;
            _suppressQiShiOverflowOwner = null;
            _capturedQiShiOverflow = 0;
            _checkAnimaBeforeOwner = null;
            _checkAnimaBeforeVal = 0;
            _lastDepletedAnimaOwner = null;
            _playSeq = 0;
            _triggerDepth = 0;
            _inModifierApply = false;
            _inReplaceApply = false;
            _inAliasRead = false;
            if (_statusHud != null) _statusHud.Hide();
        }
    }
}
#endif
