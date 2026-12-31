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
    public sealed partial class CustomCardBattleEngine
    {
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
                TrackBattleChar(_firstMover);
            }
            if (h.Args != null && h.Args.Length >= 2)
            {
                TrackBattleChar(h.Args[1] as BattleCharacter);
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
            TrackBattleChar(owner);
            BattleCharacter opponent = ResolveOpponent(owner);
            TrackBattleChar(opponent);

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
                        RegisterPlanReplaces(owner, plan, baseId, 0, false);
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
                AddActiveReplace(owner, r, baseId, 0);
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

            // 仅当此牌明确配置了 [炼化] 积木或牌型本身为「炼化(灵植)」时才记录开局炼化生效，
            // 避免普通/持续牌在备战期被玩家手动炼化删牌时误触发持续规则！
            bool hasRefineEffect = plan.OnRefine.Count > 0
                || card.Visual.CardType == CardDiy.Core.DiyCardType.Refine;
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
            if (action == null || action.cardConfig == null || h.Args == null || h.Args.Length < 1) return true;
            BattleCharacter src;
            BattleCharacter dst;
            CardItem ctxItem;
            BattleCardInfo ctxInfo;
            if (!TryReadExecutionContext(h.Args[0], out src, out dst, out ctxItem, out ctxInfo)) return true;
            CardConfig cfg = action.cardConfig;

            if (src == null || dst == null) return true;
            TrackBattleChar(src);
            TrackBattleChar(dst);

            _checkAnimaBeforeOwner = src;
            _checkAnimaBeforeVal = src.battleTempData != null ? src.battleTempData.anima : 0;

            bool isCustom = PlayableCard.IsCustomCardId(cfg.id);
            if (!isCustom && _activeCostSubs.Count == 0) return true;

            bool waiveAnima = false;
            bool waiveHp = false;
            int reduceAnima = 0;
            int reduceHp = 0;
            if (isCustom)
            {
                PlayableCard card = _registry.FindByRuntimeCardId(cfg.id);
                if (card != null)
                {
                    int star = PlayableCard.ExtractStar(cfg.id);
                    int rStar;
                    StarEffectPlan plan = card.Effects.ResolvePlanForStar(star, out rStar);
                    if (plan != null && plan.CostWaives.Count > 0)
                    {
                        int baseId = PlayableCard.ExtractBaseId(cfg.id);
                        CardItem ci = ctxItem ?? action.cardItem;
                        var adapter = new BattleEffectAdapter(this, src, dst, action, ci, null, ctxInfo, h.Args[0], baseId);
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
                            bool hasPartial = rule.ReduceAmount != null
                                && (rule.ReduceAmount.HasScaling || rule.ReduceAmount.Base > 0);
                            if (hasPartial)
                            {
                                int red = EffectEvaluator.EvaluateValue(rule.ReduceAmount, adapter, null);
                                if (red > 0)
                                {
                                    if (rule.WaiveTarget == EffectCatalog.WaiveAnima || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                                        reduceAnima += red;
                                    if (rule.WaiveTarget == EffectCatalog.WaiveHp || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                                        reduceHp += red;
                                }
                            }
                            else
                            {
                                if (rule.WaiveTarget == EffectCatalog.WaiveAnima || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                                    waiveAnima = true;
                                if (rule.WaiveTarget == EffectCatalog.WaiveHp || rule.WaiveTarget == EffectCatalog.WaiveAllCosts)
                                    waiveHp = true;
                            }
                        }
                    }
                }
            }

            // 耗灵气改为消耗指定资源/Buff（同时覆盖官方与自定义卡牌，如「“木灵”牌耗灵气时改为消耗1层加攻」）
            ActiveCostSub matchedSub = null;
            if (!waiveAnima && cfg.anima < 0 && _activeCostSubs.Count > 0)
            {
                for (int i = 0; i < _activeCostSubs.Count; i++)
                {
                    ActiveCostSub sub = _activeCostSubs[i];
                    if (sub.Owner != src) continue;
                    if (!MatchesCardFilter(src, cfg, action.cardItem, sub.FilterName)) continue;
                    if (!HasSubResource(src, sub.Resource, sub.BuffId, sub.CostAmount)) continue;
                    matchedSub = sub;
                    waiveAnima = true;
                    break;
                }
            }

            if (!waiveAnima && !waiveHp && reduceAnima <= 0 && reduceHp <= 0) return true;

            var pw = new PendingCostWaive();
            pw.Action = action;
            pw.Config = cfg;
            if ((waiveAnima || reduceAnima > 0) && cfg.anima < 0)
            {
                pw.TouchedAnima = true;
                pw.SavedAnima = cfg.anima;
                if (waiveAnima)
                {
                    cfg.anima = 0;
                }
                else
                {
                    int nextAnima = cfg.anima + reduceAnima;
                    cfg.anima = nextAnima > 0 ? 0 : nextAnima;
                }
                if (matchedSub != null)
                {
                    pw.SubSrc = src;
                    pw.SubResource = matchedSub.Resource;
                    pw.SubBuffId = matchedSub.BuffId;
                    pw.SubAmount = matchedSub.CostAmount;
                }
            }
            if ((waiveHp || reduceHp > 0) && cfg.hpCost > 0)
            {
                pw.TouchedHpCost = true;
                pw.SavedHpCost = cfg.hpCost;
                if (waiveHp)
                {
                    cfg.hpCost = 0;
                }
                else
                {
                    int nextHp = cfg.hpCost - reduceHp;
                    cfg.hpCost = nextHp < 0 ? 0 : nextHp;
                }
            }
            if (pw.TouchedAnima || pw.TouchedHpCost)
            {
                _pendingWaives.Add(pw);
            }
            return true;
        }

        void OnCheckAnimaPostfix(HookContext h)
        {
            CardActionBase action = h.Instance as CardActionBase;
            bool animaPassed = false;
            if (h.Result is CardActionExecuteResult)
            {
                animaPassed = (CardActionExecuteResult)h.Result == CardActionExecuteResult.Succeed;
            }
            else if (h.Result is int)
            {
                animaPassed = (int)h.Result == (int)CardActionExecuteResult.Succeed;
            }
            else if (h.Result != null)
            {
                string rs = h.Result.ToString();
                animaPassed = rs == "Succeed" || rs == "1";
            }

            if (animaPassed && _checkAnimaBeforeOwner != null && _checkAnimaBeforeVal > 0
                && _checkAnimaBeforeOwner.battleTempData != null
                && _checkAnimaBeforeOwner.battleTempData.anima == 0)
            {
                _lastDepletedAnimaOwner = _checkAnimaBeforeOwner;
            }
            _checkAnimaBeforeOwner = null;
            _checkAnimaBeforeVal = 0;

            if (_pendingWaives.Count == 0) return;

            for (int i = _pendingWaives.Count - 1; i >= 0; i--)
            {
                PendingCostWaive pw = _pendingWaives[i];
                if (pw.Action != action) continue;
                if (pw.TouchedAnima && pw.Config != null)
                {
                    pw.Config.anima = pw.SavedAnima;
                    pw.TouchedAnima = false;
                }
                if (animaPassed && pw.SubSrc != null && pw.SubAmount > 0)
                {
                    DeductSubResource(pw.SubSrc, pw.SubResource, pw.SubBuffId, pw.SubAmount);
                    pw.SubSrc = null;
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

        static bool HasSubResource(BattleCharacter c, string resource, int buffId, int need)
        {
            if (c == null || need <= 0) return false;
            if (resource == EffectCatalog.ResHp) return c.battleTempData != null && c.battleTempData.hp > need;
            if (resource == EffectCatalog.ResDef) return c.battleTempData != null && c.battleTempData.def >= need;
            if (resource == EffectCatalog.ResTiPo) return CharGetBuffValue(c, BuffType.TiPo) >= need;
            if (resource == EffectCatalog.ResAnima) return c.battleTempData != null && c.battleTempData.anima >= need;
            return buffId > 0 && CharGetBuffValue(c, (BuffType)buffId) >= need;
        }

        static void DeductSubResource(BattleCharacter c, string resource, int buffId, int amount)
        {
            if (c == null || amount <= 0) return;
            if (resource == EffectCatalog.ResHp) c.ModifyHp(-amount, 0f, false, 0, true);
            else if (resource == EffectCatalog.ResDef) c.ModifyDef(-amount, true, "FX_Def");
            else if (resource == EffectCatalog.ResTiPo) c.ModifyTiPo(-amount);
            else if (resource == EffectCatalog.ResAnima) c.ModifyAnima(-amount, true);
            else if (buffId > 0) c.ModifyBuffValue((BuffType)buffId, -amount);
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
    }
}
#endif
