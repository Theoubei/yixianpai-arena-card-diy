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
    }
}
#endif
