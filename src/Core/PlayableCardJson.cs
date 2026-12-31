using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CardDiy.Core;

namespace ArenaCardDiy.Core
{
    public sealed class PlayableJsonImportResult
    {
        public bool Ok;
        public string Error;
        public readonly List<PlayableCard> Cards = new List<PlayableCard>();

        public static PlayableJsonImportResult Fail(string error)
        {
            var r = new PlayableJsonImportResult();
            r.Ok = false;
            r.Error = error;
            return r;
        }
    }

    /// <summary>
    /// 与前置 CardDiy v4 JSON 完全双向兼容的编解码器（v3 向下兼容 v1/v2）：
    ///   - 导出时在顶层输出全部 CardDiy v4 字段 + 扩展字段（runtimeBaseId / enabledInArena / sourceCardDiyId / gameplayEffects），
    ///     CardDiy 导入时自动忽略扩展字段，零破坏；
    ///   - 导入时兼容单卡对象、{"cards":[...]} 卡包与裸数组 [...]，兼容 effectVersion v1/v2/v3 与纯 CardDiy JSON。
    /// </summary>
    public static class PlayableCardJson
    {
        public static string SerializeCard(PlayableCard card, bool pretty)
        {
            if (card == null) return "{}";
            card.Normalize();
            var sb = new StringBuilder(1024);
            WritePlayableCard(sb, card, pretty, 0);
            return sb.ToString();
        }

        public static string SerializePack(IList<PlayableCard> cards, bool pretty)
        {
            var sb = new StringBuilder(1024);
            sb.Append("{");
            if (pretty) sb.Append("\n  ");
            sb.Append("\"schemaVersion\":");
            if (pretty) sb.Append(" ");
            sb.Append(DiyCard.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",");
            if (pretty) sb.Append("\n  ");
            sb.Append("\"arenaCardDiyVersion\":");
            if (pretty) sb.Append(" ");
            sb.Append(CardGameplayEffects.CurrentEffectVersion.ToString(CultureInfo.InvariantCulture));
            sb.Append(",");
            if (pretty) sb.Append("\n  ");
            sb.Append("\"cards\":");
            if (pretty) sb.Append(" ");
            sb.Append("[");
            if (cards != null && cards.Count > 0)
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) sb.Append("\n    ");
                    WritePlayableCard(sb, cards[i], pretty, pretty ? 4 : 0);
                }
                if (pretty) sb.Append("\n  ");
            }
            sb.Append("]");
            if (pretty) sb.Append("\n");
            sb.Append("}");
            return sb.ToString();
        }

        public static PlayableJsonImportResult Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
                return PlayableJsonImportResult.Fail("JSON 内容为空");

            string trimmed = json.Trim();
            string toParse = trimmed.StartsWith("[", StringComparison.Ordinal)
                ? ("{\"cards\":" + trimmed + "}")
                : trimmed;

            Dictionary<string, object> rootObj;
            string parseErr;
            if (!DiyCardJson.TryParseJsonObject(toParse, out rootObj, out parseErr))
                return PlayableJsonImportResult.Fail("JSON 语法错误：" + parseErr);

            var res = new PlayableJsonImportResult();
            object cardsVal;
            if (rootObj.TryGetValue("cards", out cardsVal))
            {
                var arr = cardsVal as List<object>;
                if (arr == null) return PlayableJsonImportResult.Fail("字段 cards 必须是数组");
                for (int i = 0; i < arr.Count; i++)
                {
                    var itemObj = arr[i] as Dictionary<string, object>;
                    if (itemObj == null)
                        return PlayableJsonImportResult.Fail("cards 第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 项不是对象");
                    res.Cards.Add(ReadPlayableCard(itemObj));
                }
                if (res.Cards.Count == 0) return PlayableJsonImportResult.Fail("cards 数组为空");
                res.Ok = true;
                return res;
            }

            res.Cards.Add(ReadPlayableCard(rootObj));
            res.Ok = true;
            return res;
        }

        public static PlayableCard ReadPlayableCard(Dictionary<string, object> obj)
        {
            var card = new PlayableCard();
            card.Visual = DiyCardJson.ReadCardFromObject(obj);
            card.RuntimeBaseId = GetInt(obj, "runtimeBaseId", 0);
            card.EnabledInArena = GetBool(obj, "enabledInArena", true);
            card.SourceCardDiyId = GetString(obj, "sourceCardDiyId", "");

            object effObj;
            if (obj.TryGetValue("gameplayEffects", out effObj) && effObj is Dictionary<string, object>)
            {
                card.Effects = ReadGameplayEffects((Dictionary<string, object>)effObj);
            }
            else
            {
                card.Effects = new CardGameplayEffects();
                card.Effects.AutoGenerateDesc = false;
            }

            card.Normalize();
            return card;
        }

        public static CardGameplayEffects ReadGameplayEffects(Dictionary<string, object> obj)
        {
            var g = new CardGameplayEffects();
            g.EffectVersion = GetInt(obj, "effectVersion", CardGameplayEffects.CurrentEffectVersion);
            g.AutoGenerateDesc = GetBool(obj, "autoGenerateDesc", false);
            g.NativeSubcategoryOverride = GetInt(obj, "nativeSubcategoryOverride", EffectCatalog.SubcatFollowVisual);

            object lv1Obj;
            if (obj.TryGetValue("lv1", out lv1Obj) && lv1Obj is Dictionary<string, object>)
                g.Lv1 = ReadStarPlan((Dictionary<string, object>)lv1Obj);
            object lv2Obj;
            if (obj.TryGetValue("lv2", out lv2Obj) && lv2Obj is Dictionary<string, object>)
                g.Lv2 = ReadStarPlan((Dictionary<string, object>)lv2Obj);
            object lv3Obj;
            if (obj.TryGetValue("lv3", out lv3Obj) && lv3Obj is Dictionary<string, object>)
                g.Lv3 = ReadStarPlan((Dictionary<string, object>)lv3Obj);

            g.Normalize();
            return g;
        }

        static StarEffectPlan ReadStarPlan(Dictionary<string, object> obj)
        {
            var plan = new StarEffectPlan();
            plan.ChargeQi = GetInt(obj, "chargeQi", 0);
            plan.ExhaustUses = GetInt(obj, "exhaustUses", 0);
            plan.IsLianBengPassThrough = GetBool(obj, "isLianBengPassThrough", false);
            plan.IsPassiveCard = GetBool(obj, "isPassiveCard", false);

            object onPlayObj;
            if (obj.TryGetValue("onPlay", out onPlayObj) && onPlayObj is List<object>)
                ReadStepList((List<object>)onPlayObj, plan.OnPlay, 0);

            object onOpenObj;
            if (obj.TryGetValue("onOpening", out onOpenObj) && onOpenObj is List<object>)
                ReadStepList((List<object>)onOpenObj, plan.OnOpening, 0);

            object onRefineObj;
            if (obj.TryGetValue("onRefine", out onRefineObj) && onRefineObj is List<object>)
                ReadStepList((List<object>)onRefineObj, plan.OnRefine, 0);

            object cwObj;
            if (obj.TryGetValue("costWaives", out cwObj) && cwObj is List<object>)
            {
                var arr = (List<object>)cwObj;
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) plan.CostWaives.Add(ReadCostWaive(d));
                }
            }

            object trigObj;
            if (obj.TryGetValue("triggers", out trigObj) && trigObj is List<object>)
            {
                var arr = (List<object>)trigObj;
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) plan.Triggers.Add(ReadTrigger(d));
                }
            }

            object modObj;
            if (obj.TryGetValue("modifiers", out modObj) && modObj is List<object>)
            {
                var arr = (List<object>)modObj;
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) plan.Modifiers.Add(ReadModifier(d));
                }
            }

            object repObj;
            if (obj.TryGetValue("replaces", out repObj) && repObj is List<object>)
            {
                var arr = (List<object>)repObj;
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) plan.Replaces.Add(ReadReplace(d));
                }
            }

            object potObj;
            if (obj.TryGetValue("potencies", out potObj) && potObj is List<object>)
            {
                var arr = (List<object>)potObj;
                for (int i = 0; i < arr.Count; i++)
                {
                    var d = arr[i] as Dictionary<string, object>;
                    if (d != null) plan.Potencies.Add(ReadPotency(d));
                }
            }

            return plan;
        }

        static CostWaiveRule ReadCostWaive(Dictionary<string, object> obj)
        {
            var r = new CostWaiveRule();
            r.WaiveTarget = GetString(obj, "waiveTarget", EffectCatalog.WaiveAnima);
            object condObj;
            if (obj.TryGetValue("condition", out condObj) && condObj is Dictionary<string, object>)
                r.Condition = ReadCondition((Dictionary<string, object>)condObj);
            object redObj;
            if (obj.TryGetValue("reduceAmount", out redObj))
            {
                if (redObj is Dictionary<string, object>)
                    r.ReduceAmount = ReadValueExpr((Dictionary<string, object>)redObj);
                else
                {
                    int rv = GetInt(obj, "reduceAmount", 0);
                    if (rv > 0) r.ReduceAmount = ValueExpr.Fixed(rv);
                }
            }
            return r;
        }

        static TriggerHook ReadTrigger(Dictionary<string, object> obj)
        {
            var h = new TriggerHook();
            h.Timing = GetString(obj, "timing", EffectCatalog.TrigTurnStart);
            h.FilterName = GetString(obj, "filterName", "");
            h.MaxTriggers = GetInt(obj, "maxTriggers", 0);
            h.DurationTurns = GetInt(obj, "durationTurns", 0);
            h.Threshold = GetInt(obj, "threshold", 1);
            h.SharedKey = GetString(obj, "sharedKey", "");
            h.PassiveInDeck = GetBool(obj, "passiveInDeck", false);
            object stepsObj;
            if (obj.TryGetValue("steps", out stepsObj) && stepsObj is List<object>)
                ReadStepList((List<object>)stepsObj, h.Steps, 0);
            return h;
        }

        static StatModifierHook ReadModifier(Dictionary<string, object> obj)
        {
            var m = new StatModifierHook();
            m.TargetKind = GetString(obj, "targetKind", EffectCatalog.ModTiPo);
            m.BuffId = GetInt(obj, "buffId", EffectCatalog.BuffQiShi);
            m.FilterName = GetString(obj, "filterName", "");
            m.Bonus = GetInt(obj, "bonus", 1);
            m.MaxTriggers = GetInt(obj, "maxTriggers", 0);
            m.PassiveInDeck = GetBool(obj, "passiveInDeck", false);
            return m;
        }

        static EffectReplaceRule ReadReplace(Dictionary<string, object> obj)
        {
            var r = new EffectReplaceRule();
            r.SourceKind = GetString(obj, "sourceKind", EffectCatalog.RepBuff);
            r.SourceBuffId = GetInt(obj, "sourceBuffId", EffectCatalog.BuffJiaGong);
            r.FilterName = GetString(obj, "filterName", "");
            r.Mode = GetString(obj, "mode", EffectCatalog.RepModeReplace);
            r.MaxTriggers = GetInt(obj, "maxTriggers", 0);
            r.PassiveInDeck = GetBool(obj, "passiveInDeck", false);
            object stepsObj;
            if (obj.TryGetValue("steps", out stepsObj) && stepsObj is List<object>)
                ReadStepList((List<object>)stepsObj, r.Steps, 0);
            return r;
        }

        static DebuffPotencyRule ReadPotency(Dictionary<string, object> obj)
        {
            var r = new DebuffPotencyRule();
            r.Target = GetString(obj, "target", EffectCatalog.TargetEnemy);
            r.DebuffKind = GetString(obj, "debuffKind", EffectCatalog.PotencyPoZhan);
            r.DeltaPct = GetInt(obj, "deltaPct", 20);
            r.PassiveInDeck = GetBool(obj, "passiveInDeck", false);
            return r;
        }

        static void ReadStepList(List<object> arr, List<EffectStep> target, int depth)
        {
            if (arr == null || depth > EffectStep.MaxNestingDepth) return;
            for (int i = 0; i < arr.Count; i++)
            {
                var d = arr[i] as Dictionary<string, object>;
                if (d != null) target.Add(ReadStep(d, depth));
            }
        }

        static EffectStep ReadStep(Dictionary<string, object> obj, int depth)
        {
            var s = new EffectStep();
            s.Kind = GetString(obj, "kind", EffectCatalog.ActAttack);
            s.Target = GetString(obj, "target", EffectCatalog.TargetEnemy);
            s.Count = GetInt(obj, "count", 1);
            s.RandomMax = GetInt(obj, "randomMax", 0);
            s.IgnoreDef = GetBool(obj, "ignoreDef", false);
            s.QiShiMult = GetInt(obj, "qiShiMult", 1);
            s.JianYiMult = GetInt(obj, "jianYiMult", 1);
            s.BuffId = GetInt(obj, "buffId", EffectCatalog.BuffJianYi);
            s.SpendResource = GetString(obj, "spendResource", EffectCatalog.ResBuff);
            s.SpendMode = GetString(obj, "spendMode", EffectCatalog.SpendExact);
            s.FilterName = GetString(obj, "filterName", "");
            s.PassThroughLianBeng = GetBool(obj, "passThroughLianBeng", true);
            s.BeforeCard = GetBool(obj, "beforeCard", false);
            s.NoOverflowDef = GetBool(obj, "noOverflowDef", false);
            s.SharedKey = GetString(obj, "sharedKey", "");
            s.TransferMode = GetString(obj, "transferMode", EffectCatalog.TransferSpecific);
            s.PotencyTarget = GetString(obj, "potencyTarget", EffectCatalog.PotencyXuRuo);
            s.Scope = GetString(obj, "scope", EffectCatalog.ScopeBattle);
            s.SwapMode = GetString(obj, "swapMode", EffectCatalog.SwapNext);
            s.JumpMode = GetString(obj, "jumpMode", EffectCatalog.JumpToSlot);
            s.GridA = GetInt(obj, "gridA", 1);
            s.GridB = GetInt(obj, "gridB", 2);
            s.RaiseTo = GetBool(obj, "raiseTo", false);
            s.DurationTurns = GetInt(obj, "durationTurns", 0);
            s.MaxTriggers = GetInt(obj, "maxTriggers", 0);
            s.Timing = GetString(obj, "timing", EffectCatalog.TrigOnDefLoss);
            s.UseWaiveCondition = GetBool(obj, "useWaiveCondition", false);

            object amtObj;
            if (obj.TryGetValue("amount", out amtObj))
            {
                if (amtObj is Dictionary<string, object>)
                    s.Amount = ReadValueExpr((Dictionary<string, object>)amtObj);
                else
                    s.Amount = ValueExpr.Fixed(GetInt(obj, "amount", 0));
            }
            else
            {
                s.Amount = ValueExpr.Fixed(0);
            }

            object countExprObj;
            if (obj.TryGetValue("countExpr", out countExprObj) && countExprObj is Dictionary<string, object>)
                s.CountExpr = ReadValueExpr((Dictionary<string, object>)countExprObj);

            object rMaxExprObj;
            if (obj.TryGetValue("randomMaxExpr", out rMaxExprObj) && rMaxExprObj is Dictionary<string, object>)
                s.RandomMaxExpr = ReadValueExpr((Dictionary<string, object>)rMaxExprObj);

            object condObj;
            if (obj.TryGetValue("condition", out condObj) && condObj is Dictionary<string, object>)
                s.Condition = ReadCondition((Dictionary<string, object>)condObj);

            if (depth < EffectStep.MaxNestingDepth)
            {
                object thenObj;
                if (obj.TryGetValue("thenSteps", out thenObj) && thenObj is List<object>)
                    ReadStepList((List<object>)thenObj, s.ThenSteps, depth + 1);
                object elseObj;
                if (obj.TryGetValue("elseSteps", out elseObj) && elseObj is List<object>)
                    ReadStepList((List<object>)elseObj, s.ElseSteps, depth + 1);
            }

            return s;
        }

        static ValueExpr ReadValueExpr(Dictionary<string, object> obj)
        {
            var e = new ValueExpr();
            e.Base = GetInt(obj, "base", 0);
            e.ScaleOp = GetString(obj, "scaleOp", EffectCatalog.ArithAdd);
            e.ScaleSource = GetString(obj, "scaleSource", EffectCatalog.ScaleNone);
            e.ScaleBuffId = GetInt(obj, "scaleBuffId", EffectCatalog.BuffJianYi);
            e.ScaleFilter = GetString(obj, "scaleFilter", "");
            e.ScaleNumerator = GetInt(obj, "scaleNumerator", 1);
            e.ScaleDenominator = GetInt(obj, "scaleDenominator", 1);
            e.ScaleCap = GetInt(obj, "scaleCap", 0);
            e.ConsumeSource = GetBool(obj, "consumeSource", false);

            e.ScaleOp2 = GetString(obj, "scaleOp2", EffectCatalog.ArithAdd);
            e.ScaleSource2 = GetString(obj, "scaleSource2", EffectCatalog.ScaleNone);
            e.ScaleBuffId2 = GetInt(obj, "scaleBuffId2", EffectCatalog.BuffNeiShang);
            e.ScaleFilter2 = GetString(obj, "scaleFilter2", "");
            e.ScaleNumerator2 = GetInt(obj, "scaleNumerator2", 1);
            e.ScaleDenominator2 = GetInt(obj, "scaleDenominator2", 1);
            e.Formula = GetString(obj, "formula", "");
            return e;
        }

        static ConditionSpec ReadCondition(Dictionary<string, object> obj)
        {
            var c = new ConditionSpec();
            c.Kind = GetString(obj, "kind", EffectCatalog.CondAlways);
            c.Op = GetString(obj, "op", EffectCatalog.OpGe);
            c.Stat = GetString(obj, "stat", EffectCatalog.StatHp);
            c.BuffId = GetInt(obj, "buffId", EffectCatalog.BuffJianYi);
            c.Threshold = GetInt(obj, "threshold", 1);
            c.TextArg = GetString(obj, "textArg", "");
            c.Negate = GetBool(obj, "negate", false);
            return c;
        }

        // ── 序列化 ─────────────────────────────────────────────────────────

        static void WritePlayableCard(StringBuilder sb, PlayableCard card, bool pretty, int indent)
        {
            card.Normalize();
            DiyCard c = card.Visual;
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;

            WriteIntField(sb, "schemaVersion", DiyCard.CurrentSchemaVersion, pretty, inner, ref first);
            WriteStringField(sb, "id", c.Id, pretty, inner, ref first);
            WriteStringField(sb, "name", c.Name, pretty, inner, ref first);
            WriteStringField(sb, "cardKind", DiyEnumNames.CardKindKey(c.CardKind), pretty, inner, ref first);
            WriteStringField(sb, "realm", DiyEnumNames.RealmKey(c.Realm), pretty, inner, ref first);
            WriteIntField(sb, "starLevel", c.StarLevel, pretty, inner, ref first);
            WriteStringField(sb, "sect", DiyEnumNames.SectKey(c.Sect), pretty, inner, ref first);
            WriteStringField(sb, "career", DiyEnumNames.CareerKey(c.Career), pretty, inner, ref first);
            WriteStringField(sb, "cardType", DiyEnumNames.CardTypeKey(c.CardType), pretty, inner, ref first);
            WriteStringField(sb, "subcategory", DiyEnumNames.SubcategoryKey(c.Subcategory), pretty, inner, ref first);
            WriteIntField(sb, "animaCost", c.AnimaCost, pretty, inner, ref first);
            WriteIntField(sb, "animaCostLv2", c.AnimaCostLv2, pretty, inner, ref first);
            WriteIntField(sb, "animaCostLv3", c.AnimaCostLv3, pretty, inner, ref first);
            WriteIntField(sb, "hpCost", c.HpCost, pretty, inner, ref first);
            WriteIntField(sb, "hpCostLv2", c.HpCostLv2, pretty, inner, ref first);
            WriteIntField(sb, "hpCostLv3", c.HpCostLv3, pretty, inner, ref first);
            WriteBoolField(sb, "actionAgain", c.ActionAgain, pretty, inner, ref first);
            WriteBoolField(sb, "autoColorNumbers", c.AutoColorNumbers, pretty, inner, ref first);
            WriteStringField(sb, "skinQuality", DiyEnumNames.SkinQualityKey(c.SkinQuality), pretty, inner, ref first);
            WriteIntField(sb, "skinFlashTheme", c.SkinFlashTheme, pretty, inner, ref first);
            WriteIntField(sb, "artCardId", c.ArtCardId, pretty, inner, ref first);
            WriteIntField(sb, "artSkinId", c.ArtSkinId, pretty, inner, ref first);
            WriteStringField(sb, "artImagePath", c.ArtImagePath, pretty, inner, ref first);
            WriteFloatField(sb, "artScale", c.ArtScale, pretty, inner, ref first);
            WriteFloatField(sb, "artOffsetX", c.ArtOffsetX, pretty, inner, ref first);
            WriteFloatField(sb, "artOffsetY", c.ArtOffsetY, pretty, inner, ref first);
            if (c.ArtFlipX) WriteBoolField(sb, "artFlipX", true, pretty, inner, ref first);
            if (c.ArtFlipY) WriteBoolField(sb, "artFlipY", true, pretty, inner, ref first);
            if (c.ArtRotation != 0f) WriteFloatField(sb, "artRotation", c.ArtRotation, pretty, inner, ref first);
            if (c.FusionEnabled || c.ArtBCardId > 0 || !string.IsNullOrEmpty(c.ArtBImagePath))
            {
                WriteBoolField(sb, "fusionEnabled", c.FusionEnabled, pretty, inner, ref first);
                WriteFloatField(sb, "fusionSplitAngle", c.FusionSplitAngle, pretty, inner, ref first);
                WriteFloatField(sb, "fusionSplitOffset", c.FusionSplitOffset, pretty, inner, ref first);
                WriteIntField(sb, "artBCardId", c.ArtBCardId, pretty, inner, ref first);
                WriteIntField(sb, "artBSkinId", c.ArtBSkinId, pretty, inner, ref first);
                WriteStringField(sb, "artBImagePath", c.ArtBImagePath, pretty, inner, ref first);
                WriteFloatField(sb, "artBScale", c.ArtBScale, pretty, inner, ref first);
                WriteFloatField(sb, "artBOffsetX", c.ArtBOffsetX, pretty, inner, ref first);
                WriteFloatField(sb, "artBOffsetY", c.ArtBOffsetY, pretty, inner, ref first);
                if (c.ArtBFlipX) WriteBoolField(sb, "artBFlipX", true, pretty, inner, ref first);
                if (c.ArtBFlipY) WriteBoolField(sb, "artBFlipY", true, pretty, inner, ref first);
                if (c.ArtBRotation != 0f) WriteFloatField(sb, "artBRotation", c.ArtBRotation, pretty, inner, ref first);
            }
            WriteStringField(sb, "descLv1", c.DescLv1, pretty, inner, ref first);
            WriteStringField(sb, "descLv2", c.DescLv2, pretty, inner, ref first);
            WriteStringField(sb, "descLv3", c.DescLv3, pretty, inner, ref first);
            WriteStringField(sb, "author", c.Author, pretty, inner, ref first);
            WriteStringField(sb, "notes", c.Notes, pretty, inner, ref first);

            WriteIntField(sb, "runtimeBaseId", card.RuntimeBaseId, pretty, inner, ref first);
            WriteBoolField(sb, "enabledInArena", card.EnabledInArena, pretty, inner, ref first);
            WriteStringField(sb, "sourceCardDiyId", card.SourceCardDiyId, pretty, inner, ref first);
            WriteFieldPrefix(sb, "gameplayEffects", pretty, inner, ref first);
            WriteGameplayEffects(sb, card.Effects, pretty, inner);

            if (pretty)
            {
                sb.Append("\n");
                AppendSpaces(sb, indent);
            }
            sb.Append("}");
        }

        static void WriteGameplayEffects(StringBuilder sb, CardGameplayEffects g, bool pretty, int indent)
        {
            if (g == null) g = new CardGameplayEffects();
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;
            WriteIntField(sb, "effectVersion", CardGameplayEffects.CurrentEffectVersion, pretty, inner, ref first);
            WriteBoolField(sb, "autoGenerateDesc", g.AutoGenerateDesc, pretty, inner, ref first);
            if (g.NativeSubcategoryOverride > 0)
            {
                WriteIntField(sb, "nativeSubcategoryOverride", g.NativeSubcategoryOverride, pretty, inner, ref first);
            }

            WriteFieldPrefix(sb, "lv1", pretty, inner, ref first);
            WriteStarPlan(sb, g.Lv1, pretty, inner);
            WriteFieldPrefix(sb, "lv2", pretty, inner, ref first);
            WriteStarPlan(sb, g.Lv2, pretty, inner);
            WriteFieldPrefix(sb, "lv3", pretty, inner, ref first);
            WriteStarPlan(sb, g.Lv3, pretty, inner);

            if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            sb.Append("}");
        }

        static void WriteStarPlan(StringBuilder sb, StarEffectPlan plan, bool pretty, int indent)
        {
            if (plan == null) plan = new StarEffectPlan();
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;

            if (plan.ChargeQi > 0) WriteIntField(sb, "chargeQi", plan.ChargeQi, pretty, inner, ref first);
            if (plan.ExhaustUses > 0) WriteIntField(sb, "exhaustUses", plan.ExhaustUses, pretty, inner, ref first);
            if (plan.IsLianBengPassThrough) WriteBoolField(sb, "isLianBengPassThrough", true, pretty, inner, ref first);
            if (plan.IsPassiveCard) WriteBoolField(sb, "isPassiveCard", true, pretty, inner, ref first);

            WriteFieldPrefix(sb, "onPlay", pretty, inner, ref first);
            WriteStepList(sb, plan.OnPlay, pretty, inner);

            if (plan.OnOpening.Count > 0)
            {
                WriteFieldPrefix(sb, "onOpening", pretty, inner, ref first);
                WriteStepList(sb, plan.OnOpening, pretty, inner);
            }
            if (plan.OnRefine.Count > 0)
            {
                WriteFieldPrefix(sb, "onRefine", pretty, inner, ref first);
                WriteStepList(sb, plan.OnRefine, pretty, inner);
            }
            if (plan.CostWaives.Count > 0)
            {
                WriteFieldPrefix(sb, "costWaives", pretty, inner, ref first);
                sb.Append("[");
                for (int i = 0; i < plan.CostWaives.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner + 2); }
                    WriteCostWaive(sb, plan.CostWaives[i], pretty, inner + 2);
                }
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner); }
                sb.Append("]");
            }

            WriteFieldPrefix(sb, "triggers", pretty, inner, ref first);
            sb.Append("[");
            for (int i = 0; i < plan.Triggers.Count; i++)
            {
                if (i > 0) sb.Append(",");
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner + 2); }
                WriteTrigger(sb, plan.Triggers[i], pretty, inner + 2);
            }
            if (pretty && plan.Triggers.Count > 0) { sb.Append("\n"); AppendSpaces(sb, inner); }
            sb.Append("]");

            if (plan.Modifiers.Count > 0)
            {
                WriteFieldPrefix(sb, "modifiers", pretty, inner, ref first);
                sb.Append("[");
                for (int i = 0; i < plan.Modifiers.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner + 2); }
                    WriteModifier(sb, plan.Modifiers[i], pretty, inner + 2);
                }
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner); }
                sb.Append("]");
            }

            if (plan.Replaces.Count > 0)
            {
                WriteFieldPrefix(sb, "replaces", pretty, inner, ref first);
                sb.Append("[");
                for (int i = 0; i < plan.Replaces.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner + 2); }
                    WriteReplace(sb, plan.Replaces[i], pretty, inner + 2);
                }
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner); }
                sb.Append("]");
            }

            if (plan.Potencies.Count > 0)
            {
                WriteFieldPrefix(sb, "potencies", pretty, inner, ref first);
                sb.Append("[");
                for (int i = 0; i < plan.Potencies.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner + 2); }
                    WritePotency(sb, plan.Potencies[i], pretty, inner + 2);
                }
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, inner); }
                sb.Append("]");
            }

            if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            sb.Append("}");
        }

        static void WriteCostWaive(StringBuilder sb, CostWaiveRule r, bool pretty, int indent)
        {
            sb.Append("{");
            bool first = true;
            WriteStringField(sb, "waiveTarget", r.WaiveTarget, false, indent, ref first);
            WriteFieldPrefix(sb, "condition", false, indent, ref first);
            WriteCondition(sb, r.Condition, false, indent);
            if (r.ReduceAmount != null && (r.ReduceAmount.HasScaling || r.ReduceAmount.Base > 0))
            {
                WriteFieldPrefix(sb, "reduceAmount", false, indent, ref first);
                WriteValueExpr(sb, r.ReduceAmount, false, indent);
            }
            sb.Append("}");
        }

        static void WriteTrigger(StringBuilder sb, TriggerHook hook, bool pretty, int indent)
        {
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;
            WriteStringField(sb, "timing", hook.Timing, pretty, inner, ref first);
            if (!string.IsNullOrEmpty(hook.FilterName))
                WriteStringField(sb, "filterName", hook.FilterName, pretty, inner, ref first);
            WriteIntField(sb, "maxTriggers", hook.MaxTriggers, pretty, inner, ref first);
            if (hook.DurationTurns > 0) WriteIntField(sb, "durationTurns", hook.DurationTurns, pretty, inner, ref first);
            if (hook.Threshold > 1) WriteIntField(sb, "threshold", hook.Threshold, pretty, inner, ref first);
            if (!string.IsNullOrEmpty(hook.SharedKey))
                WriteStringField(sb, "sharedKey", hook.SharedKey, pretty, inner, ref first);
            if (hook.PassiveInDeck) WriteBoolField(sb, "passiveInDeck", true, pretty, inner, ref first);
            WriteFieldPrefix(sb, "steps", pretty, inner, ref first);
            WriteStepList(sb, hook.Steps, pretty, inner);
            if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            sb.Append("}");
        }

        static void WriteModifier(StringBuilder sb, StatModifierHook mod, bool pretty, int indent)
        {
            sb.Append("{");
            bool first = true;
            WriteStringField(sb, "targetKind", mod.TargetKind, false, indent, ref first);
            if (mod.TargetKind == EffectCatalog.ModBuff)
                WriteIntField(sb, "buffId", mod.BuffId, false, indent, ref first);
            if (!string.IsNullOrEmpty(mod.FilterName))
                WriteStringField(sb, "filterName", mod.FilterName, false, indent, ref first);
            WriteIntField(sb, "bonus", mod.Bonus, false, indent, ref first);
            if (mod.MaxTriggers > 0) WriteIntField(sb, "maxTriggers", mod.MaxTriggers, false, indent, ref first);
            if (mod.PassiveInDeck) WriteBoolField(sb, "passiveInDeck", true, false, indent, ref first);
            sb.Append("}");
        }

        static void WriteReplace(StringBuilder sb, EffectReplaceRule r, bool pretty, int indent)
        {
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;
            WriteStringField(sb, "sourceKind", r.SourceKind, pretty, inner, ref first);
            if (r.SourceKind == EffectCatalog.RepBuff)
                WriteIntField(sb, "sourceBuffId", r.SourceBuffId, pretty, inner, ref first);
            if (r.SourceKind == EffectCatalog.RepPlayCard && !string.IsNullOrEmpty(r.FilterName))
                WriteStringField(sb, "filterName", r.FilterName, pretty, inner, ref first);
            WriteStringField(sb, "mode", r.Mode, pretty, inner, ref first);
            if (r.MaxTriggers > 0) WriteIntField(sb, "maxTriggers", r.MaxTriggers, pretty, inner, ref first);
            if (r.PassiveInDeck) WriteBoolField(sb, "passiveInDeck", true, pretty, inner, ref first);
            WriteFieldPrefix(sb, "steps", pretty, inner, ref first);
            WriteStepList(sb, r.Steps, pretty, inner);
            if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            sb.Append("}");
        }

        static void WritePotency(StringBuilder sb, DebuffPotencyRule r, bool pretty, int indent)
        {
            sb.Append("{");
            bool first = true;
            WriteStringField(sb, "target", r.Target, false, indent, ref first);
            WriteStringField(sb, "debuffKind", r.DebuffKind, false, indent, ref first);
            WriteIntField(sb, "deltaPct", r.DeltaPct, false, indent, ref first);
            if (r.PassiveInDeck) WriteBoolField(sb, "passiveInDeck", true, false, indent, ref first);
            sb.Append("}");
        }

        static void WriteStepList(StringBuilder sb, List<EffectStep> steps, bool pretty, int indent)
        {
            sb.Append("[");
            if (steps != null && steps.Count > 0)
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent + 2); }
                    WriteStep(sb, steps[i], pretty, indent + 2);
                }
                if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            }
            sb.Append("]");
        }

        static void WriteStep(StringBuilder sb, EffectStep s, bool pretty, int indent)
        {
            sb.Append("{");
            int inner = indent + 2;
            bool first = true;
            WriteStringField(sb, "kind", s.Kind, pretty, inner, ref first);

            if (s.Kind == EffectCatalog.ActIf)
            {
                WriteFieldPrefix(sb, "condition", pretty, inner, ref first);
                WriteCondition(sb, s.Condition, pretty, inner);
                WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                WriteStepList(sb, s.ThenSteps, pretty, inner);
                if (s.ElseSteps.Count > 0)
                {
                    WriteFieldPrefix(sb, "elseSteps", pretty, inner, ref first);
                    WriteStepList(sb, s.ElseSteps, pretty, inner);
                }
            }
            else if (s.Kind == EffectCatalog.ActRepeat)
            {
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                WriteStepList(sb, s.ThenSteps, pretty, inner);
            }
            else if (s.Kind == EffectCatalog.ActSpend)
            {
                WriteStringField(sb, "spendResource", s.SpendResource, pretty, inner, ref first);
                WriteStringField(sb, "spendMode", s.SpendMode, pretty, inner, ref first);
                if (s.SpendResource == EffectCatalog.ResBuff)
                    WriteIntField(sb, "buffId", s.BuffId, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.UseWaiveCondition)
                {
                    WriteBoolField(sb, "useWaiveCondition", true, pretty, inner, ref first);
                    WriteFieldPrefix(sb, "condition", pretty, inner, ref first);
                    WriteCondition(sb, s.Condition, pretty, inner);
                }
                WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                WriteStepList(sb, s.ThenSteps, pretty, inner);
                if (s.ElseSteps.Count > 0)
                {
                    WriteFieldPrefix(sb, "elseSteps", pretty, inner, ref first);
                    WriteStepList(sb, s.ElseSteps, pretty, inner);
                }
            }
            else if (s.Kind == EffectCatalog.ActEnchantNext)
            {
                if (!string.IsNullOrEmpty(s.FilterName))
                    WriteStringField(sb, "filterName", s.FilterName, pretty, inner, ref first);
                if (s.Count != 1)
                    WriteIntField(sb, "count", s.Count, pretty, inner, ref first);
                if (!s.PassThroughLianBeng)
                    WriteBoolField(sb, "passThroughLianBeng", false, pretty, inner, ref first);
                if (s.BeforeCard)
                    WriteBoolField(sb, "beforeCard", true, pretty, inner, ref first);
                WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                WriteStepList(sb, s.ThenSteps, pretty, inner);
            }
            else if (s.Kind == EffectCatalog.ActEnchantNextAttack)
            {
                if (!string.IsNullOrEmpty(s.FilterName)) WriteStringField(sb, "filterName", s.FilterName, pretty, inner, ref first);
                if (s.Count != 1) WriteIntField(sb, "count", s.Count, pretty, inner, ref first);
                if (!s.PassThroughLianBeng) WriteBoolField(sb, "passThroughLianBeng", false, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.IgnoreDef) WriteBoolField(sb, "ignoreDef", true, pretty, inner, ref first);
                if (s.QiShiMult > 1) WriteIntField(sb, "qiShiMult", s.QiShiMult, pretty, inner, ref first);
                if (s.JianYiMult > 1) WriteIntField(sb, "jianYiMult", s.JianYiMult, pretty, inner, ref first);
                if (s.ThenSteps.Count > 0)
                {
                    WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                    WriteStepList(sb, s.ThenSteps, pretty, inner);
                }
            }
            else if (s.Kind == EffectCatalog.ActCardAtkMod)
            {
                WriteStringField(sb, "scope", s.Scope, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.Scope == EffectCatalog.AtkModConvertHpMax)
                    WriteIntField(sb, "count", s.Count, pretty, inner, ref first);
            }
            else if (s.Kind == EffectCatalog.ActStatAlias)
            {
                WriteStringField(sb, "target", s.Target, pretty, inner, ref first);
                WriteStringField(sb, "spendResource", s.SpendResource, pretty, inner, ref first);
                WriteIntField(sb, "buffId", s.BuffId, pretty, inner, ref first);
                if (s.DurationTurns > 0) WriteIntField(sb, "durationTurns", s.DurationTurns, pretty, inner, ref first);
            }
            else if (s.Kind == EffectCatalog.ActCostSub)
            {
                if (!string.IsNullOrEmpty(s.FilterName))
                    WriteStringField(sb, "filterName", s.FilterName, pretty, inner, ref first);
                WriteStringField(sb, "spendResource", s.SpendResource, pretty, inner, ref first);
                if (s.SpendResource == EffectCatalog.ResBuff)
                    WriteIntField(sb, "buffId", s.BuffId, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.DurationTurns > 0) WriteIntField(sb, "durationTurns", s.DurationTurns, pretty, inner, ref first);
            }
            else if (s.Kind == EffectCatalog.ActAddTrigger)
            {
                WriteStringField(sb, "timing", s.Timing, pretty, inner, ref first);
                if (!string.IsNullOrEmpty(s.FilterName))
                    WriteStringField(sb, "filterName", s.FilterName, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.DurationTurns > 0) WriteIntField(sb, "durationTurns", s.DurationTurns, pretty, inner, ref first);
                if (s.MaxTriggers > 0) WriteIntField(sb, "maxTriggers", s.MaxTriggers, pretty, inner, ref first);
                if (!string.IsNullOrEmpty(s.SharedKey))
                    WriteStringField(sb, "sharedKey", s.SharedKey, pretty, inner, ref first);
                WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                WriteStepList(sb, s.ThenSteps, pretty, inner);
            }
            else if (s.Kind == EffectCatalog.ActDamageReduce)
            {
                WriteStringField(sb, "target", s.Target, pretty, inner, ref first);
                if (s.Count != 1) WriteIntField(sb, "count", s.Count, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.DurationTurns > 0) WriteIntField(sb, "durationTurns", s.DurationTurns, pretty, inner, ref first);
            }
            else if (s.Kind == EffectCatalog.ActActivateNextWuXing || s.Kind == EffectCatalog.ActActivateUnattackedWuXing)
            {
                WriteStringField(sb, "target", s.Target, pretty, inner, ref first);
            }
            else
            {
                WriteStringField(sb, "target", s.Target, pretty, inner, ref first);
                WriteFieldPrefix(sb, "amount", pretty, inner, ref first);
                WriteValueExpr(sb, s.Amount, pretty, inner);
                if (s.Kind == EffectCatalog.ActAttack)
                {
                    if (s.Count != 1) WriteIntField(sb, "count", s.Count, pretty, inner, ref first);
                    if (s.CountExpr != null && s.CountExpr.HasScaling)
                    {
                        WriteFieldPrefix(sb, "countExpr", pretty, inner, ref first);
                        WriteValueExpr(sb, s.CountExpr, pretty, inner);
                    }
                    if (s.RandomMax > 0) WriteIntField(sb, "randomMax", s.RandomMax, pretty, inner, ref first);
                    if (s.RandomMaxExpr != null && (s.RandomMaxExpr.HasScaling || s.RandomMaxExpr.Base > 0))
                    {
                        WriteFieldPrefix(sb, "randomMaxExpr", pretty, inner, ref first);
                        WriteValueExpr(sb, s.RandomMaxExpr, pretty, inner);
                    }
                    if (s.IgnoreDef) WriteBoolField(sb, "ignoreDef", true, pretty, inner, ref first);
                    if (s.QiShiMult > 1) WriteIntField(sb, "qiShiMult", s.QiShiMult, pretty, inner, ref first);
                    if (s.JianYiMult > 1) WriteIntField(sb, "jianYiMult", s.JianYiMult, pretty, inner, ref first);
                }
                else if (s.Kind == EffectCatalog.ActDef || s.Kind == EffectCatalog.ActBuff)
                {
                    if (s.RandomMax > 0) WriteIntField(sb, "randomMax", s.RandomMax, pretty, inner, ref first);
                    if (s.RandomMaxExpr != null && (s.RandomMaxExpr.HasScaling || s.RandomMaxExpr.Base > 0))
                    {
                        WriteFieldPrefix(sb, "randomMaxExpr", pretty, inner, ref first);
                        WriteValueExpr(sb, s.RandomMaxExpr, pretty, inner);
                    }
                }
                if (s.Kind == EffectCatalog.ActBuff || s.Kind == EffectCatalog.ActRemoveBuff
                    || (s.Kind == EffectCatalog.ActTransferBuff && s.TransferMode == EffectCatalog.TransferSpecific))
                {
                    WriteIntField(sb, "buffId", s.BuffId, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActBuff && s.RaiseTo)
                {
                    WriteBoolField(sb, "raiseTo", true, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActBuff && s.NoOverflowDef)
                {
                    WriteBoolField(sb, "noOverflowDef", true, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActAddXingWei && s.Scope != "self")
                {
                    WriteStringField(sb, "scope", s.Scope, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActDirectDamage && s.Scope == EffectCatalog.DmgModeHitDef)
                {
                    WriteStringField(sb, "scope", s.Scope, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActTransferBuff)
                {
                    WriteStringField(sb, "transferMode", s.TransferMode, pretty, inner, ref first);
                }
                else if (s.Kind == EffectCatalog.ActDebuffPotency)
                {
                    WriteStringField(sb, "potencyTarget", s.PotencyTarget, pretty, inner, ref first);
                }
                else if (s.Kind == EffectCatalog.ActActionAgainCap)
                {
                    if (s.Scope != EffectCatalog.ScopeBattle)
                        WriteStringField(sb, "scope", s.Scope, pretty, inner, ref first);
                }
                else if (s.Kind == EffectCatalog.ActSwapCards)
                {
                    WriteStringField(sb, "swapMode", s.SwapMode, pretty, inner, ref first);
                    if (s.SwapMode == EffectCatalog.SwapCustom)
                    {
                        WriteIntField(sb, "gridA", s.GridA, pretty, inner, ref first);
                        WriteIntField(sb, "gridB", s.GridB, pretty, inner, ref first);
                    }
                }
                else if (s.Kind == EffectCatalog.ActJumpSlot)
                {
                    WriteStringField(sb, "jumpMode", s.JumpMode, pretty, inner, ref first);
                    if (s.JumpMode == EffectCatalog.JumpKeyword && !string.IsNullOrEmpty(s.FilterName))
                        WriteStringField(sb, "filterName", s.FilterName, pretty, inner, ref first);
                }
                if (s.Kind == EffectCatalog.ActHalveDebuffs && s.ThenSteps.Count > 0)
                {
                    WriteFieldPrefix(sb, "thenSteps", pretty, inner, ref first);
                    WriteStepList(sb, s.ThenSteps, pretty, inner);
                }
            }

            if (pretty) { sb.Append("\n"); AppendSpaces(sb, indent); }
            sb.Append("}");
        }

        static void WriteValueExpr(StringBuilder sb, ValueExpr e, bool pretty, int indent)
        {
            if (e == null) e = ValueExpr.Fixed(0);
            sb.Append("{");
            bool first = true;
            WriteIntField(sb, "base", e.Base, false, indent, ref first);
            if (e.ScaleSource != EffectCatalog.ScaleNone)
            {
                if (e.ScaleOp != EffectCatalog.ArithAdd)
                    WriteStringField(sb, "scaleOp", e.ScaleOp, false, indent, ref first);
                WriteStringField(sb, "scaleSource", e.ScaleSource, false, indent, ref first);
                if (e.ScaleSource == EffectCatalog.ScaleSelfBuff || e.ScaleSource == EffectCatalog.ScaleEnemyBuff)
                    WriteIntField(sb, "scaleBuffId", e.ScaleBuffId, false, indent, ref first);
                if ((e.ScaleSource == EffectCatalog.ScaleKeywordPlayed
                        || e.ScaleSource == EffectCatalog.ScaleUniqueKeywordPlayed
                        || e.ScaleSource == EffectCatalog.ScaleDeckKeyword)
                    && !string.IsNullOrEmpty(e.ScaleFilter))
                    WriteStringField(sb, "scaleFilter", e.ScaleFilter, false, indent, ref first);
                if (e.ScaleNumerator != 1) WriteIntField(sb, "scaleNumerator", e.ScaleNumerator, false, indent, ref first);
                if (e.ScaleDenominator != 1) WriteIntField(sb, "scaleDenominator", e.ScaleDenominator, false, indent, ref first);
                if (e.ScaleCap > 0) WriteIntField(sb, "scaleCap", e.ScaleCap, false, indent, ref first);
                if (e.ConsumeSource) WriteBoolField(sb, "consumeSource", true, false, indent, ref first);
            }
            if (e.ScaleSource2 != EffectCatalog.ScaleNone)
            {
                WriteStringField(sb, "scaleOp2", e.ScaleOp2, false, indent, ref first);
                WriteStringField(sb, "scaleSource2", e.ScaleSource2, false, indent, ref first);
                if (e.ScaleSource2 == EffectCatalog.ScaleSelfBuff || e.ScaleSource2 == EffectCatalog.ScaleEnemyBuff)
                    WriteIntField(sb, "scaleBuffId2", e.ScaleBuffId2, false, indent, ref first);
                if ((e.ScaleSource2 == EffectCatalog.ScaleKeywordPlayed
                        || e.ScaleSource2 == EffectCatalog.ScaleUniqueKeywordPlayed
                        || e.ScaleSource2 == EffectCatalog.ScaleDeckKeyword)
                    && !string.IsNullOrEmpty(e.ScaleFilter2))
                    WriteStringField(sb, "scaleFilter2", e.ScaleFilter2, false, indent, ref first);
                if (e.ScaleNumerator2 != 1) WriteIntField(sb, "scaleNumerator2", e.ScaleNumerator2, false, indent, ref first);
                if (e.ScaleDenominator2 != 1) WriteIntField(sb, "scaleDenominator2", e.ScaleDenominator2, false, indent, ref first);
            }
            if (!string.IsNullOrEmpty(e.Formula))
            {
                WriteStringField(sb, "formula", e.Formula, false, indent, ref first);
                if (e.ScaleCap > 0 && e.ScaleSource == EffectCatalog.ScaleNone)
                    WriteIntField(sb, "scaleCap", e.ScaleCap, false, indent, ref first);
            }
            sb.Append("}");
        }

        static void WriteCondition(StringBuilder sb, ConditionSpec c, bool pretty, int indent)
        {
            if (c == null) c = new ConditionSpec();
            sb.Append("{");
            bool first = true;
            WriteStringField(sb, "kind", c.Kind, false, indent, ref first);
            if (c.Kind == EffectCatalog.CondSelfBuffCmp || c.Kind == EffectCatalog.CondEnemyBuffCmp
                || c.Kind == EffectCatalog.CondWuXingActive)
            {
                WriteIntField(sb, "buffId", c.BuffId, false, indent, ref first);
            }
            if (c.Kind == EffectCatalog.CondSelfStatCmp || c.Kind == EffectCatalog.CondEnemyStatCmp
                || c.Kind == EffectCatalog.CondNeighborName)
            {
                WriteStringField(sb, "stat", c.Stat, false, indent, ref first);
            }
            if (c.Kind == EffectCatalog.CondNeighborName || c.Kind == EffectCatalog.CondFormulaCmp
                || (c.Kind == EffectCatalog.CondWuXingActive && !string.IsNullOrEmpty(c.TextArg)))
            {
                WriteStringField(sb, "textArg", c.TextArg ?? "", false, indent, ref first);
            }
            if (c.Kind == EffectCatalog.CondSelfBuffCmp || c.Kind == EffectCatalog.CondEnemyBuffCmp
                || c.Kind == EffectCatalog.CondSelfStatCmp || c.Kind == EffectCatalog.CondEnemyStatCmp
                || c.Kind == EffectCatalog.CondLastDeltaCmp
                || c.Kind == EffectCatalog.CondSlotIndexCmp || c.Kind == EffectCatalog.CondTurnCmp
                || c.Kind == EffectCatalog.CondFormulaCmp)
            {
                WriteStringField(sb, "op", c.Op, false, indent, ref first);
                WriteIntField(sb, "threshold", c.Threshold, false, indent, ref first);
            }
            else if (c.Kind == EffectCatalog.CondGuaChance)
            {
                WriteIntField(sb, "threshold", c.Threshold, false, indent, ref first);
            }
            if (c.Negate) WriteBoolField(sb, "negate", true, false, indent, ref first);
            sb.Append("}");
        }

        // ── 基础 JSON 读写辅助 ───────────────────────────────────────────

        static void WriteFieldPrefix(StringBuilder sb, string key, bool pretty, int indent, ref bool first)
        {
            if (!first) sb.Append(",");
            first = false;
            if (pretty)
            {
                sb.Append("\n");
                AppendSpaces(sb, indent);
            }
            sb.Append(DiyCardJson.EscapeString(key));
            sb.Append(pretty ? ": " : ":");
        }

        static void WriteStringField(StringBuilder sb, string key, string value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            sb.Append(DiyCardJson.EscapeString(value ?? ""));
        }

        static void WriteIntField(StringBuilder sb, string key, int value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            sb.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        static void WriteFloatField(StringBuilder sb, string key, float value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            if (float.IsNaN(value) || float.IsInfinity(value)) value = 0f;
            sb.Append(value.ToString("0.###", CultureInfo.InvariantCulture));
        }

        static void WriteBoolField(StringBuilder sb, string key, bool value, bool pretty, int indent, ref bool first)
        {
            WriteFieldPrefix(sb, key, pretty, indent, ref first);
            sb.Append(value ? "true" : "false");
        }

        static void AppendSpaces(StringBuilder sb, int count)
        {
            for (int i = 0; i < count; i++) sb.Append(' ');
        }

        static string GetString(Dictionary<string, object> obj, string key, string fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            var s = v as string;
            return s != null ? s : fallback;
        }

        static int GetInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            var s = v as string;
            if (s != null)
            {
                int parsed;
                if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                    return parsed;
            }
            return fallback;
        }

        static bool GetBool(Dictionary<string, object> obj, string key, bool fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            return fallback;
        }
    }
}
