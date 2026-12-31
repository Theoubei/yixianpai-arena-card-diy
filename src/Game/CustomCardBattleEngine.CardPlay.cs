#if YX_GAME
using System;
using System.Collections.Generic;
using ArenaCardDiy.Core;
using Proto;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    public sealed partial class CustomCardBattleEngine
    {
        sealed partial class BattleEffectAdapter
        {
            public int SkipNextCard(bool enemy, int count)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null || count <= 0) return 0;
                int steps = count > 8 ? 8 : count;
                int lastStar = 0;
                string lastName = "";

                if (!enemy && _frame != null)
                {
                    // 自身出牌期间，当前牌已被 BattleExecuter 弹出，延后到 PushCard 后再跳过，保持牌序不被调换
                    CardItem nextItem = PeekNextActiveCard(c);
                    if (nextItem != null && nextItem.cardConfig != null)
                    {
                        lastStar = nextItem.cardConfig.rarity + 1;
                        if (lastStar < 1) lastStar = 1;
                        if (lastStar > 3) lastStar = 3;
                        lastName = nextItem.cardConfig.name ?? "";
                    }
                    _localSkippedCardName = lastName;
                    _frame.LastSkippedCardName = lastName;
                    _engine._pendingSkipSelfOwner = c;
                    _engine._pendingSkipSelfCount += steps;
                    return lastStar;
                }

                for (int i = 0; i < steps; i++)
                {
                    CardItem skipped = c.ShiftCard();
                    if (skipped != null)
                    {
                        if (skipped.cardConfig != null)
                        {
                            lastStar = skipped.cardConfig.rarity + 1;
                            if (lastStar < 1) lastStar = 1;
                            if (lastStar > 3) lastStar = 3;
                            lastName = skipped.cardConfig.name ?? "";
                        }
                        c.PushCard(skipped);
                    }
                }
                _localSkippedCardName = lastName;
                if (_frame != null) _frame.LastSkippedCardName = lastName;
                return lastStar;
            }

            static CardItem PeekNextActiveCard(BattleCharacter c)
            {
                if (c == null) return null;
                try
                {
                    CardItem head = c.GetCurrentCardInDeck();
                    if (head != null && !IsDeckItemSkipped(c, head)) return head;
                }
                catch (Exception) { }
                return null;
            }

            public void JumpToSlot(bool enemy, string mode, int slotOrCount, string filterName)
            {
                BattleCharacter c = Pick(enemy);
                if (c == null) return;

                if (mode == EffectCatalog.JumpNext)
                {
                    SkipNextCard(enemy, slotOrCount <= 0 ? 1 : slotOrCount);
                    return;
                }
                if (mode == EffectCatalog.JumpPrev)
                {
                    int n = slotOrCount <= 0 ? 1 : (slotOrCount > 8 ? 8 : slotOrCount);
                    if (!enemy && _cardItem != null)
                    {
                        c.ModifyBuffValue(BuffType.TiaoZhiShangZhang, n);
                    }
                    else
                    {
                        c.RightMoveCardItems(n, true);
                    }
                    return;
                }
                if (mode == EffectCatalog.JumpKeyword)
                {
                    if (string.IsNullOrEmpty(filterName)) return;
                    for (int step = 0; step < 8; step++)
                    {
                        CardItem head = c.GetCurrentCardInDeck();
                        if (head == null) break;
                        if (!IsDeckItemSkipped(c, head) && head.cardConfig != null && MatchesCardFilter(c, head.cardConfig, head, filterName))
                            break;
                        CardItem moved = c.ShiftCard();
                        if (moved != null) c.PushCard(moved);
                    }
                    return;
                }

                // JumpToSlot：跳至第 N 张牌（1-based -> 0-based gridPos）
                int targetGrid = (slotOrCount < 1 ? 1 : (slotOrCount > 8 ? 8 : slotOrCount)) - 1;
                if (!enemy && ResolveCurrentGridPos() == targetGrid)
                {
                    _engine._pendingJumpToSelf = c;
                    return;
                }

                for (int step = 0; step < 8; step++)
                {
                    CardItem head = c.GetCurrentCardInDeck();
                    if (head == null || ResolveGridPos(c, head, null) == targetGrid) break;
                    c.RightMoveCardItems(1, false);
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
                int curPos = !enemy ? ResolveCurrentGridPos() : 0;
                if (curPos < 0) curPos = 0;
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
                    a = curPos;
                    b = (curPos - 1 + n) % n;
                }
                else
                {
                    a = curPos;
                    b = (curPos + 1) % n;
                }

                if (a >= 0 && a < n && b >= 0 && b < n && a != b)
                {
                    SwapDeckGridCards(c, a, b);
                }
            }
        }

        // ── 出牌前后核心调度 ──────────────────────────────────────────────

        bool OnBeforeCardAdjacent(HookContext h)
        {
            if (!ArenaDetector.IsInArena()) return true;
            CardActionBase action = h.Instance as CardActionBase;
            if (action == null || h.Args == null || h.Args.Length < 1) return true;
            BattleCharacter src;
            BattleCharacter dst;
            CardItem ctxItem;
            BattleCardInfo ctxInfo;
            if (!TryReadExecutionContext(h.Args[0], out src, out dst, out ctxItem, out ctxInfo)) return true;

            // CheckCardCost 已在此前完成，立即还原可能免除过的 hpCost
            RestorePendingWaiveForAction(action);

            if (src == null || dst == null) return true;
            TrackBattleChar(src);
            TrackBattleChar(dst);

            _playSeq++;
            IncrementTurnPlayCount(src);
            var frame = new ActiveCardFrame();
            frame.Action = action;
            frame.ExecContext = h.Args[0];
            frame.CardInfo = ctxInfo;
            frame.Src = src;
            frame.Dst = dst;
            frame.CardItem = ctxItem ?? action.cardItem;
            frame.GridPos = ResolveGridPos(src, frame.CardItem, frame.CardInfo);
            frame.PlaySeq = _playSeq;
            if (_lastDepletedAnimaOwner == src)
            {
                frame.DepletedAnima = true;
                _lastDepletedAnimaOwner = null;
            }

            CardConfig cfg = action.cardConfig;
            if (cfg != null)
            {
                frame.BaseCardId = PlayableCard.IsCustomCardId(cfg.id)
                    ? PlayableCard.ExtractBaseId(cfg.id)
                    : CardFactory.GetBaseCardId(cfg.id);
            }

            _cardStack.Add(frame);

            // 触发「使用指定/任意牌时（出牌前）」持续/被动触发器（如「使用猫牌时，加10身法」）
            if (_activeTriggers.Count > 0 && cfg != null)
            {
                FireTriggers(frame.Src, EffectCatalog.TrigBeforeCard, true, frame.PlaySeq, cfg, frame.CardItem, frame.DepletedAnima);
                FireTriggers(frame.Dst, EffectCatalog.TrigEnemyBeforeCard, false, frame.PlaySeq, cfg, frame.CardItem, frame.DepletedAnima);
            }

            // 结算匹配本张牌的「出牌前附魔」（如崩拳·绕桩/崩拳·换步：先加气势/加攻，再进主攻！）
            FireMatchingEnchants(frame, true);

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
                if (r.RegisteredOnPlaySeq == frame.PlaySeq) continue;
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
                            int curJianYi = CharGetBuffValue(frame.Src, BuffType.JianYi);
                            if (curJianYi > 0)
                            {
                                long extra = (long)curJianYi * (long)(op.JianYiMult - 1);
                                long sum = (long)baseDmg + extra;
                                baseDmg = sum > int.MaxValue ? int.MaxValue : (int)sum;
                            }
                        }

                        if (op.QiShiMult > 1)
                        {
                            CharSetBuffValue(frame.Src, BuffType.QiShiBeiLv, op.QiShiMult);
                        }

                        if (op.IgnoreDef)
                        {
                            frame.SavedIgnoreDefStacks = CharGetBuffValue(frame.Src, BuffType.WuShiFangYu);
                            frame.PendingRestoreIgnoreDef = true;
                            if (frame.SavedIgnoreDefStacks < hits)
                            {
                                CharSetBuffValue(frame.Src, BuffType.WuShiFangYu, hits);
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

                // 结算匹配本张牌的「下张牌/关键词附魔（出牌后）」（支持崩拳·连顺延给下一张）
                FireMatchingEnchants(frame, false);

                CardConfig playedCfg = frame.Action != null ? frame.Action.cardConfig : null;

                // 记录本场已用过的卡牌及其是否攻击过（供「每用过1次“狂剑”」「去重灵剑」「未攻击五行/历史」查询）
                if (frame.Src != null && playedCfg != null)
                {
                    RecordPlayedCard(frame.Src, playedCfg, frame.DidAttack);
                }

                // 结算「每次出牌后 / 使用指定牌后」持续触发器（自身与对手）
                if (_activeTriggers.Count > 0 && frame.Src != null)
                {
                    FireTriggers(frame.Src, EffectCatalog.TrigAfterCard, true, frame.PlaySeq, playedCfg, frame.CardItem, frame.DepletedAnima);
                    if (frame.Dst != null)
                    {
                        FireTriggers(frame.Dst, EffectCatalog.TrigEnemyAfterCard, false, frame.PlaySeq, playedCfg, frame.CardItem, frame.DepletedAnima);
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
                SetDeckCardSkip(frame.Src, frame.CardInfo, frame.CardItem, false);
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
                SetDeckCardSkip(frame.Src, frame.CardInfo, frame.CardItem, true);
                frame.CardItem.SetGray(true);
            }
        }

        void OnPushCardPostfix(HookContext h)
        {
            if (_inDeferredSkip || !ArenaDetector.IsInArena()) return;
            BattleCharacter owner = h.Instance as BattleCharacter;
            if (owner == null) return;

            if (_pendingJumpToSelf != null && owner == _pendingJumpToSelf)
            {
                _pendingJumpToSelf = null;
                owner.RightMoveCardItems(1, false);
            }

            if (_pendingSkipSelfOwner != null && owner == _pendingSkipSelfOwner && _pendingSkipSelfCount > 0)
            {
                int steps = _pendingSkipSelfCount;
                _pendingSkipSelfOwner = null;
                _pendingSkipSelfCount = 0;
                _inDeferredSkip = true;
                try
                {
                    for (int i = 0; i < steps; i++)
                    {
                        CardItem skipped = owner.ShiftCard();
                        if (skipped != null) owner.PushCard(skipped);
                    }
                }
                finally
                {
                    _inDeferredSkip = false;
                }
            }
        }

        // ── 非攻击牌施法哨兵与延迟结算 ───────────────────────────────────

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

        // ── 附魔注册、牌名匹配与崩拳·连顺延传导 ───────────────────────────

        void RegisterEnchant(BattleCharacter owner, string filterName, int charges, bool passThroughLianBeng, bool beforeCard, List<EffectStep> steps, int baseCardId)
        {
            if (owner == null || charges <= 0 || steps == null || steps.Count == 0) return;
            var enc = new ActiveEnchant();
            enc.Owner = owner;
            enc.FilterName = filterName ?? "";
            enc.RemainingCharges = charges;
            enc.PassThroughLianBeng = passThroughLianBeng;
            enc.BeforeCard = beforeCard;
            enc.CardsSinceRegistered = 0;
            enc.Steps = steps;
            enc.RegisteredOnPlaySeq = _playSeq;
            enc.BaseCardId = baseCardId;
            _activeEnchants.Add(enc);
            RefreshStatusHud(owner);
        }

        void RegisterAttackEnchant(BattleCharacter owner, int charges, int bonusDamage, bool ignoreDef, int qiShiMult, int jianYiMult, string filterName, bool passThroughLianBeng, ValueExpr bonusExpr, List<EffectStep> onHitSteps, int baseCardId)
        {
            if (owner == null || charges <= 0) return;
            var enc = new ActiveAttackEnchant();
            enc.Owner = owner;
            enc.RemainingCharges = charges;
            enc.BonusDamage = bonusDamage;
            enc.IgnoreDef = ignoreDef;
            enc.QiShiMult = qiShiMult < 1 ? 1 : qiShiMult;
            enc.JianYiMult = jianYiMult < 1 ? 1 : jianYiMult;
            enc.FilterName = filterName ?? "";
            enc.PassThroughLianBeng = passThroughLianBeng;
            enc.BonusExpr = bonusExpr;
            enc.OnHitSteps = onHitSteps;
            enc.RegisteredOnPlaySeq = _playSeq;
            enc.BaseCardId = baseCardId;
            _activeAttackEnchants.Add(enc);
            RefreshStatusHud(owner);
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
            return MatchesCardFilter(owner, cfg, ci, filterName, false);
        }

        static bool MatchesCardFilter(BattleCharacter owner, CardConfig cfg, CardItem ci, string filterName, bool depletedAnima)
        {
            if (string.IsNullOrEmpty(filterName)) return true;
            if (filterName == "耗尽灵气" || filterName == "depleted_anima")
            {
                return depletedAnima;
            }
            if (cfg == null) return false;
            if (filterName == "耗生命" || filterName == "hp_cost")
            {
                return cfg.hpCost > 0;
            }
            string cardName = cfg.name ?? "";
            if (cardName.IndexOf(filterName, StringComparison.Ordinal) >= 0) return true;

            int nativeBase = CardFactory.GetBaseCardId(cfg.id);
            if (filterName == "普通攻击")
            {
                return nativeBase == 0 || nativeBase == 286;
            }
            if (filterName == "崩拳")
            {
                if (nativeBase == 10000080 || nativeBase == 10000087) return true;
                if (owner != null && (CharHasBuff(owner, BuffType.BengTianBu) || CharHasBuff(owner, BuffType.XiaZhangPaiSuanBengQuan)))
                    return true;
                return false;
            }
            if (filterName == "云剑")
            {
                return owner != null
                    && (CharHasBuff(owner, BuffType.XiaZhangPaiSuanZuoYunJian)
                        || CharHasBuff(owner, BuffType.SuoYouPaiShiZuoYunJian)
                        || CharHasBuff(owner, BuffType.WanNengJian));
            }
            if (filterName == "狂剑")
            {
                return owner != null
                    && (CharHasBuff(owner, BuffType.XiaZhangPaiSuanZuoKuangJian)
                        || CharHasBuff(owner, BuffType.WanNengJian));
            }
            if (filterName == "灵剑")
            {
                if (nativeBase == 213) return true;
                return owner != null && CharHasBuff(owner, BuffType.WanNengJian);
            }
            if (filterName == "剑阵")
            {
                if (owner != null && CharHasBuff(owner, (BuffType)582) && cardName.IndexOf("狂剑", StringComparison.Ordinal) >= 0)
                    return true;
                return false;
            }
            if (filterName == "后招")
            {
                return cfg.desc != null && cfg.desc.IndexOf("后招", StringComparison.Ordinal) >= 0;
            }
            return false;
        }

        void FireMatchingEnchants(ActiveCardFrame frame, bool beforeCardPhase)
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
                    if (enc.BeforeCard != beforeCardPhase) continue;
                    if (enc.RegisteredOnPlaySeq == frame.PlaySeq) continue;
                    if (enc.RemainingCharges <= 0)
                    {
                        _activeEnchants.RemoveAt(i);
                        continue;
                    }
                    if (!MatchesCardFilter(frame.Src, cfg, frame.CardItem, enc.FilterName, frame.DepletedAnima))
                    {
                        enc.CardsSinceRegistered++;
                        continue;
                    }

                    int gap = enc.CardsSinceRegistered;

                    // 崩拳·连顺延机制：当前牌为崩拳·连且开启顺延时，触发效果但不消耗附魔层数，且从连崩重新计间隔牌数！
                    if (enc.PassThroughLianBeng && isLianBeng)
                    {
                        enc.CardsSinceRegistered = 0;
                    }
                    else
                    {
                        enc.RemainingCharges--;
                        if (enc.RemainingCharges <= 0) _activeEnchants.RemoveAt(i);
                        RefreshStatusHud(frame.Src);
                    }

                    var adapter = new BattleEffectAdapter(this, frame.Src, frame.Dst, frame.Action, frame.CardItem, frame, enc.BaseCardId);
                    adapter.SeedEnchantGap(gap);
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
    }
}
#endif
