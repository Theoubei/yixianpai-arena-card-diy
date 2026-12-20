#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using ArenaCardDiy.Core;
using Proto;
using UnityEngine;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场自定义卡牌实战执行引擎（v0.2.0 零反射、零虚拟表风险、与练习场零钩子冲突）：
    ///   - 挂接全部非虚方法且与 com.yx.arena 57 个钩子零重叠：
    ///       * BattleExecuter.BeforeBattleStarted(2)          ：开局重置战局状态与随机种子；
    ///       * CardActionBase.CheckAdjacentEffectsBeforeCard(2)：直接拿 (src, dst)，执行主攻前积木，将主攻写入临时 CardConfig 交由游戏原版 FallbackCardAction 100% 原生调用 BattleCharacter.Attack（零反射、全套原生动画/剑意/气势/破绽/虚弱/护体/防御/伤害统计/64位血量池）；
    ///       * CardActionBase.CheckAdjacentEffectsAfterCard(1) ：立刻还原临时 CardConfig，按实时战况（含击伤状态）推进攻击后剩余积木、多段独立追击、下张牌/关键词附魔与出牌后触发器；
    ///       * BattleCharacter.ShiftKeYinCard(0) / OnTurnEnded(0) / AfterHpModifyEffect(1)：零冲突驱动每回合开始/结束/受伤/击伤触发器；
    ///       * BattleCharacter.ModifyTiPo / ModifyBuffValue / ModifyDef / ModifyAnima / ModifyMaxHp：零冲突驱动持续属性/Buff 增益修改器（如锟铻劲环）。
    /// </summary>
    public sealed class CustomCardBattleEngine
    {
        const int MaxTriggerRecursionDepth = 4;
        // 借助原版 FallbackCardAction.OnExecuted 原生触发 BattleCharacter.Cast(2) + WaitForEvent("OnCast") + Delay(300) + WaitForEnd(track)
        // 的临时防御哨兵值：零 spine-csharp 依赖、零反射、零新增钩子；在 ModifyDef 前置中立刻清零，不会真实加防或出盾牌特效。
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
            public bool WoundedEnemy;
            public int LastDelta;
            public EffectStepCursor RemainingCursor;
            public BattleEffectAdapter Adapter;
            public int PlaySeq;
            public int BaseCardId;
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

        sealed class ActiveEnchant
        {
            public BattleCharacter Owner;
            public string FilterName;
            public int RemainingCharges;
            public List<EffectStep> Steps;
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

            public int GetWuXingActiveCount()
            {
                return _src != null ? _src.GetWuXingActiveCount() : 0;
            }

            public bool IsLianYun()
            {
                if (_src == null) return false;
                return _src.HasBuff(BuffType.LianYun);
            }

            public bool IsHouZhao()
            {
                if (_src == null) return false;
                if (_action != null)
                {
                    try { return _action.CheckHouZhao(_src); }
                    catch (Exception) { }
                }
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

            public bool IsWuXingActive(int buffId)
            {
                if (_src == null) return false;
                if (buffId <= 0) return _src.GetWuXingActiveCount() > 0;
                return _src.HasBuff((BuffType)buffId);
            }

            public bool HasWoundedThisCard()
            {
                return _frame != null && _frame.WoundedEnemy;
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
                if (useGuaXiang && TryConsumeOneGuaXiang(_src))
                {
                    return 0;
                }
                return _engine._rng.NextPercent();
            }

            public int RollRandomRange(int minInclusive, int maxInclusive)
            {
                if (TryConsumeOneGuaXiang(_src))
                {
                    return maxInclusive;
                }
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
                    // SpendUpTo：amount <= 0 表示消耗全部；amount > 0 表示至多消耗 amount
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

            public void RegisterEnchantNext(string filterName, int count, List<EffectStep> steps)
            {
                _engine.RegisterEnchant(_src, filterName, count, steps, _baseCardId);
            }

            public void GrantActionAgain()
            {
                if (_src != null) _src.SetBuffValue(BuffType.ExActionAgain, 1);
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
        readonly List<ActiveTrigger> _activeTriggers = new List<ActiveTrigger>();
        readonly List<ActiveModifier> _activeModifiers = new List<ActiveModifier>();
        readonly List<ActiveEnchant> _activeEnchants = new List<ActiveEnchant>();
        readonly List<CardProgressEntry> _cardProgress = new List<CardProgressEntry>();
        readonly BattleRngBox _rng = new BattleRngBox();

        int _playSeq;
        int _triggerDepth;
        bool _inModifierApply;
        bool _modifyDefHookInstalled;

        public CustomCardBattleEngine(ModContext ctx, CustomCardRegistry registry)
        {
            _ctx = ctx;
            _registry = registry;
        }

        public void Install()
        {
            // 全部采用非虚、与 com.yx.arena 零重叠的钩子站点
            _ctx.Hooks.TryPrefix("BattleExecuter", "BeforeBattleStarted", 2, OnBeforeBattleStarted);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsBeforeCard", 2, OnBeforeCardAdjacent);
            _ctx.Hooks.TryPrefix("CardActionBase", "CheckAdjacentEffectsAfterCard", 1, OnAfterCardAdjacent);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ShiftKeYinCard", 0, OnTurnStartViaKeYin);
            _ctx.Hooks.TryPostfix("BattleCharacter", "OnTurnEnded", 0, OnTurnEndedPostfix);
            _ctx.Hooks.TryPostfix("BattleCharacter", "AfterHpModifyEffect", 1, OnAfterHpModifyPostfix);

            // 持续属性/Buff 增益修改器（零冲突）；ModifyDef 同时承接纯状态/Buff 牌原生施法动画的 OnCast 哨兵
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyTiPo", 1, OnModifyTiPoPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyBuffValue", 2, OnModifyBuffValuePrefix);
            _modifyDefHookInstalled = _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyDef", 3, OnModifyDefPrefix) != null;
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyAnima", 2, OnModifyAnimaPrefix);
            _ctx.Hooks.TryPrefix("BattleCharacter", "ModifyMaxHp", 2, OnModifyMaxHpPrefix);
        }

        public void ResetBattleState()
        {
            RestoreAllTouchedConfigs();
            _cardStack.Clear();
            _activeTriggers.Clear();
            _activeModifiers.Clear();
            _activeEnchants.Clear();
            _cardProgress.Clear();
            _playSeq = 0;
            _triggerDepth = 0;
            _inModifierApply = false;
        }

        bool OnBeforeBattleStarted(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            ResetBattleState();
            _rng.State = (uint)(Time.frameCount * 2654435761L + 1337L);
            if (_rng.State == 0u) _rng.State = 1u;
            return true;
        }

        /// <summary>
        /// 紧挨在 CardActionBase.OnExecuted 之前执行（非虚方法，直接拿到 BattleCharacter src & dst，零反射）：
        ///   - 为所有牌压入 ActiveCardFrame（以便追踪击伤与触发下张牌附魔/出牌后钩子）；
        ///   - 若是自定义牌：立即结算主攻之前的所有积木，并将首个对敌攻击写入临时 CardConfig，
        ///     随后交由游戏原版 FallbackCardAction.OnExecuted 100% 原生调用 BattleCharacter.Attack！
        /// </summary>
        bool OnBeforeCardAdjacent(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            CardActionBase action = h.Instance as CardActionBase;
            if (action == null || h.Args == null || h.Args.Length < 2) return true;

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

            if (cfg == null || !PlayableCard.IsCustomCardId(cfg.id))
            {
                return true;
            }

            PrepareCustomCardBeforeExecuted(frame, cfg);
            return true;
        }

        void PrepareCustomCardBeforeExecuted(ActiveCardFrame frame, CardConfig cfg)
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

                // 累计本场打出次数
                IncrementCardPlayCount(frame.Src, frame.BaseCardId);

                // 1. 始终先把临时 CardConfig 的战斗字段清零，避免上次残留
                ResetConfigCombatFields(cfg);

                bool canUseFallbackCast = _modifyDefHookInstalled && frame.Src != null && frame.Src.animator != null;

                // 2. 纯状态/Buff/功能/持续/附魔牌（不含对敌攻击步骤）：
                //    交由原版 FallbackCardAction.OnExecuted 原生播放 BattleCharacter.Cast(2) + WaitForEvent("OnCast")，
                //    在 OnCast 瞬间通过 ModifyDef 哨兵零副作用切回本引擎结算全部效果，再自然完成 Delay(300) 与 WaitForEnd(track)。
                if (!EffectEvaluator.PlanContainsEnemyAttack(plan))
                {
                    if (canUseFallbackCast)
                    {
                        ArmFallbackCastAnimation(frame, cfg, plan, card.Visual.Name, star, resolvedStar);
                        return;
                    }
                    ExecuteNonAttackPlanNow(frame, plan, card.Visual.Name, star, resolvedStar, false);
                    return;
                }

                // 3. 含攻击分支的牌：先注册本星级的持续触发器与持续属性/Buff 增益修改器，再推进主攻前积木
                RegisterPlanTriggers(frame, plan);
                RegisterPlanModifiers(frame.Src, plan);

                var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, frame.BaseCardId);
                var cursor = new EffectStepCursor(plan.OnPlay);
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
                            // 极少见的攻击自身：直接走 OnHit 结算后继续
                            ExecuteSecondaryAttack(frame.Src, frame.Dst, op);
                            didAnyNonAttack = true;
                            continue;
                        }

                        // 首个对敌攻击：交给游戏原生 FallbackCardAction.OnExecuted -> BattleCharacter.Attack！
                        int hits = op.Count < 1 ? 1 : op.Count;
                        int baseDmg = op.Value;

                        // 双倍/多倍剑意加成：额外补足 (JianYiMult - 1) * 当前剑意到基础攻击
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

                        // 双倍/多倍气势加成：直接使用游戏原生 BuffType.QiShiBeiLv (349)
                        if (op.QiShiMult > 1)
                        {
                            frame.Src.SetBuffValue(BuffType.QiShiBeiLv, op.QiShiMult);
                        }

                        // 无视防御：临时保障足够层数的 WuShiFangYu，出牌后还原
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

                // 条件攻击牌在本次未进入攻击分支（或攻值 <= 0）：补挂原生施法动画（不重复执行已结算的步骤）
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

        /// <summary>
        /// 紧挨在 CardActionBase.OnExecuted 之后、CardActionBase.OnAfterExecuted 内部必达执行：
        ///   1. 还原临时 CardConfig 与无视防御层数；
        ///   2. 推进自定义牌主攻之后的剩余积木（此时 WoundedEnemy 击伤标记已准确更新）；
        ///   3. 结算匹配当前牌的「下张牌/关键词附魔」；
        ///   4. 结算「每次出牌后」持续触发器。
        /// </summary>
        bool OnAfterCardAdjacent(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            if (_cardStack.Count == 0) return true;

            CardActionBase action = h.Instance as CardActionBase;
            ActiveCardFrame frame = PopMatchingFrame(action);
            if (frame == null) return true;

            try
            {
                // 1. 立即还原临时 CardConfig 与无视防御
                RestoreFrameTempState(frame);

                // 1.5 兜底：若纯状态/Buff 牌延迟到 OnCast 执行，但原版 FallbackCardAction 未触发 ModifyDef 哨兵，
                //     则在此补执行，避免效果在异常/无动画路径下丢失。
                if (frame.DeferredNonAttackPlan != null)
                {
                    ExecuteDeferredNonAttackPlan(frame, false);
                }

                // 2. 推进主攻后的剩余积木（含击伤条件、攻击后加 Buff/再动、以及第 2+ 段独立攻击）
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

                // 3. 结算匹配本张牌的「下张牌/关键词附魔」（对自制牌与原版牌均生效！）
                FireMatchingEnchants(frame);

                // 4. 结算「每次出牌后」持续触发器
                if (_activeTriggers.Count > 0 && frame.Src != null)
                {
                    FireTriggers(frame.Src, EffectCatalog.TrigAfterCard, true, frame.PlaySeq);
                }
            }
            catch (Exception ex)
            {
                RestoreFrameTempState(frame);
                if (_ctx != null) _ctx.Log.Error("自定义卡牌主攻后结算异常", ex);
            }
            return true;
        }

        bool OnTurnStartViaKeYin(HookContext h)
        {
            if (!ArenaDetector.IsInArena() || _activeTriggers.Count == 0) return true;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                FireTriggers(owner, EffectCatalog.TrigTurnStart, false, _playSeq);
            }
            return true;
        }

        void OnTurnEndedPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            RestoreAllTouchedConfigs();
            if (_activeTriggers.Count == 0) return;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner != null)
            {
                FireTriggers(owner, EffectCatalog.TrigTurnEnd, false, _playSeq);
            }
        }

        void OnAfterHpModifyPostfix(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return;
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return;
            int hpDelta = (int)h.Args[0];
            if (hpDelta >= 0) return; // 仅实际扣血（掉血）算受伤与击伤

            BattleCharacter victim = h.Instance as BattleCharacter;
            if (victim == null) return;

            // 更新当前正在执行卡牌的击伤标记
            for (int i = _cardStack.Count - 1; i >= 0; i--)
            {
                if (_cardStack[i].Dst == victim)
                {
                    _cardStack[i].WoundedEnemy = true;
                }
            }

            if (_activeTriggers.Count == 0) return;

            // 受伤方触发 on_hit
            FireTriggers(victim, EffectCatalog.TrigOnHit, false, _playSeq);

            // 攻击方触发 on_wound（每次击伤对手时）
            BattleCharacter attacker = ResolveOpponent(victim);
            if (attacker != null)
            {
                FireTriggers(attacker, EffectCatalog.TrigOnWound, false, _playSeq);
            }
        }

        // ── 持续属性/Buff 增益修改器（零冲突前置拦截正向增量） ─────────────

        bool OnModifyTiPoPrefix(HookContext h)
        {
            ApplyModifierDelta(h, 0, EffectCatalog.ModTiPo, 0);
            return true;
        }

        bool OnModifyBuffValuePrefix(HookContext h)
        {
            if (_inModifierApply || _activeModifiers.Count == 0 || !ArenaDetector.IsInArena()) return true;
            if (h.Args == null || h.Args.Length < 2 || !(h.Args[1] is int)) return true;
            int buffId = 0;
            if (h.Args[0] is BuffType) buffId = (int)(BuffType)h.Args[0];
            else if (h.Args[0] is int) buffId = (int)h.Args[0];
            // ModifyTiPo 内部会调 ModifyBuffValue(TiPo)，此处跳过 TiPo 避免双倍叠加
            if (buffId <= 0 || buffId == EffectCatalog.BuffTiPo) return true;
            ApplyModifierDelta(h, 1, EffectCatalog.ModBuff, buffId);
            return true;
        }

        bool OnModifyDefPrefix(HookContext h)
        {
            if (TryHandleFallbackCastSentinel(h))
            {
                return true;
            }
            ApplyModifierDelta(h, 0, EffectCatalog.ModDef, 0);
            return true;
        }

        bool TryHandleFallbackCastSentinel(HookContext h)
        {
            if (h.Args == null || h.Args.Length < 1 || !(h.Args[0] is int)) return false;
            int delta = (int)h.Args[0];
            if (delta != FallbackCastSentinel) return false;

            // 无论是否仍在练习场，哨兵值必须无条件清零，让原生 ModifyDef 在入口处直接 return（不改防、不弹字、不出盾牌特效）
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
                if (f.PendingFallbackCast && (owner == null || f.Src == owner))
                {
                    return f;
                }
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

                RegisterPlanTriggers(frame, plan);
                RegisterPlanModifiers(frame.Src, plan);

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
                    if (didAnyStep)
                    {
                        detail = animTag + "状态/功能生效";
                    }
                    else if (plan.Triggers.Count > 0 || plan.Modifiers.Count > 0)
                    {
                        detail = animTag + "持续/增益修改器生效";
                    }
                    else
                    {
                        detail = viaCastAnim ? "施法动画（未配置出牌积木）" : "未配置出牌积木";
                    }
                    _ctx.Log.Info("[自定义出牌] " + (cardName ?? "") + "(" + N(star) + "星" + fbNote + ") -> " + detail);
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("自定义非攻击卡牌结算异常", ex);
            }
        }

        bool OnModifyAnimaPrefix(HookContext h)
        {
            ApplyModifierDelta(h, 0, EffectCatalog.ModAnima, 0);
            return true;
        }

        bool OnModifyMaxHpPrefix(HookContext h)
        {
            ApplyModifierDelta(h, 0, EffectCatalog.ModMaxHp, 0);
            return true;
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

            if (extra > 0)
            {
                long sum = (long)delta + (long)extra;
                h.Args[deltaArgIdx] = sum > int.MaxValue ? int.MaxValue : (int)sum;
            }
        }

        // ── 攻击/附魔/触发器辅助方法 ──────────────────────────────────────

        void RegisterPlanTriggers(ActiveCardFrame frame, StarEffectPlan plan)
        {
            if (plan == null || plan.Triggers.Count == 0) return;
            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                TriggerHook th = plan.Triggers[i];
                if (th == null || th.Steps.Count == 0) continue;
                var active = new ActiveTrigger();
                active.Owner = frame.Src;
                active.Timing = th.Timing;
                active.MaxTriggers = th.MaxTriggers;
                active.TriggeredCount = 0;
                active.Steps = th.Steps;
                active.SourceCardItem = frame.CardItem;
                active.RegisteredOnPlaySeq = frame.PlaySeq;
                active.BaseCardId = frame.BaseCardId;
                _activeTriggers.Add(active);
            }
        }

        void RegisterPlanModifiers(BattleCharacter owner, StarEffectPlan plan)
        {
            if (owner == null || plan == null || plan.Modifiers.Count == 0) return;
            for (int i = 0; i < plan.Modifiers.Count; i++)
            {
                StatModifierHook m = plan.Modifiers[i];
                if (m == null || m.Bonus <= 0) continue;
                var active = new ActiveModifier();
                active.Owner = owner;
                active.TargetKind = m.TargetKind;
                active.BuffId = m.BuffId;
                active.Bonus = m.Bonus;
                active.MaxTriggers = m.MaxTriggers;
                active.TriggeredCount = 0;
                _activeModifiers.Add(active);
            }
        }

        void RegisterEnchant(BattleCharacter owner, string filterName, int charges, List<EffectStep> steps, int baseCardId)
        {
            if (owner == null || charges <= 0 || steps == null || steps.Count == 0) return;
            var enc = new ActiveEnchant();
            enc.Owner = owner;
            enc.FilterName = filterName ?? "";
            enc.RemainingCharges = charges;
            enc.Steps = steps;
            enc.RegisteredOnPlaySeq = _playSeq;
            enc.BaseCardId = baseCardId;
            _activeEnchants.Add(enc);
        }

        void FireMatchingEnchants(ActiveCardFrame frame)
        {
            if (frame == null || frame.Src == null || _activeEnchants.Count == 0) return;
            if (IsCharacterDead(frame.Src) || IsCharacterDead(frame.Dst)) return;
            if (_triggerDepth >= MaxTriggerRecursionDepth) return;

            string cardName = (frame.Action != null && frame.Action.cardConfig != null && frame.Action.cardConfig.name != null)
                ? frame.Action.cardConfig.name
                : "";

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
                    if (!string.IsNullOrEmpty(enc.FilterName)
                        && cardName.IndexOf(enc.FilterName, StringComparison.Ordinal) < 0)
                    {
                        continue;
                    }

                    enc.RemainingCharges--;
                    if (enc.RemainingCharges <= 0) _activeEnchants.RemoveAt(i);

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

        /// <summary>
        /// 同一张牌内第 2+ 段独立攻击、重复块内多段随机攻击、或持续/附魔触发器中的攻击结算：
        /// 按原版规则计算剑意/气势/加攻/减攻/虚弱/破绽/锋锐/无视防御，并通过公开方法 target.OnHit(DamageInfo) 结算，
        /// 自动走原生护体、防御、受击特效、击伤检测、练习场伤害统计与 64 位血量池（零反射）。
        /// </summary>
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

                long dmg = op.Value;

                // 加攻 / 减攻
                dmg += src.GetBuffValue(BuffType.JiaGong);
                dmg -= src.GetBuffValue(BuffType.JianGong);

                // 气势（支持双倍/多倍气势）
                int qiShi = src.GetBuffValue(BuffType.QiShi);
                if (qiShi > 0)
                {
                    int mult = op.QiShiMult < 1 ? 1 : op.QiShiMult;
                    dmg += (long)qiShi * (long)mult;
                }

                // 剑意（支持双倍/多倍剑意；无剑意流转时消耗剑意）
                int jianYi = src.GetBuffValue(BuffType.JianYi);
                if (jianYi > 0)
                {
                    int jMult = op.JianYiMult < 1 ? 1 : op.JianYiMult;
                    dmg += (long)jianYi * (long)jMult;
                    if (!hasJianYiLiuZhuan) src.RemoveBuff(BuffType.JianYi);
                }

                if (dmg < 1) dmg = 1;

                // 虚弱 (-40%，无视虚弱时跳过)
                if (src.HasBuff(BuffType.XuRuo) && !src.HasBuff(BuffType.WuShiXuRuo))
                {
                    dmg = (dmg * 60L) / 100L;
                    if (dmg < 1) dmg = 1;
                }

                // 破绽 (+40%)
                if (target.HasBuff(BuffType.PoZhan))
                {
                    dmg = (dmg * 140L) / 100L;
                }

                int finalDmg = dmg > int.MaxValue ? int.MaxValue : (int)dmg;
                bool ignoreDef = op.IgnoreDef;
                if (!ignoreDef && src.HasBuff(BuffType.WuShiFangYu))
                {
                    ignoreDef = true;
                    src.ModifyBuffValue(BuffType.WuShiFangYu, -1);
                }

                DamageInfo info = DamageInfo.Create(
                    src,
                    DamageType.Attack,
                    finalDmg,
                    false,
                    !ignoreDef,
                    fengRui,
                    "FX_DefaultdHit");
                target.OnHit(info);
            }
        }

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
