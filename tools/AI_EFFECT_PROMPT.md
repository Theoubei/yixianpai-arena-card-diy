# 弈仙牌 DIY · AI 自动生成卡牌效果指南（v0.7.0）

> 面向玩家的标准 3 步工作流：**「CardDiy 做卡面 → AI 生成轻量效果 → 转译合并导入练习场直接打」**，全程离线、零命令行、不修改 Mod zip 体积，且输出文件同时兼容 `com.cuanbei.carddiy`（卡面编辑器）与 `com.cuanbei.arenacarddiy`（练习场实战工作台）。

## 极简 3 步使用流程

1. **在 `card-diy` 中做好卡面并导出 JSON**：
   - 配好卡名、境界、门派、费用、立绘/融合与 1/2/3 级描述，导出 `.json` 文件（此时仅有卡面、不含战斗效果）。
2. **双击打开本目录的 `ai-effect-translator.html`**：
   - 第 1 步：拖入刚导出的卡面 `.json`；
   - 第 2 步：点击 **「📋 生成并复制完整提示词给 AI」**，直接粘贴发给任意 AI（Gemini / ChatGPT / DeepSeek / Claude）；
   - 第 3 步：把 AI 的回复整段粘贴进下方输入框，点击 **「⚡ 转译并无损合并」**，确认校验 0 错误后点击 **「💾 下载双端兼容标准 JSON」**。
3. **一次性导入练习场实机演示**：
   - 进入游戏按 **`F10`** 打开练习场自定义卡牌工作台 → 点右上角 **「JSON」** → 点 **「📂 选择本地 .json 文件」** 选中刚下载的文件；
   - 导入方式保持默认的 **「智能合并更新（按 ID/卡名去重）」** → 点「导入此 JSON」即全套生效，进入练习场按 **`CTRL+ALT+5`** 打开自定义图鉴即可点牌开打！

---

## AI 简写效果语法速查（可直接复制给 AI）

AI **不需要重写任何卡面字段**（如立绘路径、缩放坐标、融合斜切角度），只需按如下轻量格式输出 `cards` 数组，转译器会自动校验并编译为标准 `ArenaCardDiy v3` 积木并无损合并回原卡面：

```json
{
  "cards": [
    {
      "id": "原卡id",
      "name": "原卡名",
      "lv1": { "onPlay": [ ...步骤... ], "triggers": [ ...可选持续触发器... ] },
      "lv2": { "onPlay": [ ... ], "triggers": [] },
      "lv3": { "onPlay": [ ... ], "triggers": [] }
    }
  ]
}
```

### 1. 常用动作步骤

| 简写写法 | 含义 | 说明 |
|---|---|---|
| `{"atk": 6, "hits": 2, "max": 10, "ignoreDef": false}` | 攻击 | `atk` 支持数字、公式字符串或标准 `ValueExpr`；`hits` 为段数，`max` 为随机上限 |
| `{"def": 8}` / `{"anima": 2}` / `{"heal": 6}` | 加防 / 灵气 / 回血 | 默认目标自身，加 `"to":"enemy"` 可指定敌方；加防自动把实际增防写入 `last_delta` |
| `{"hpMax": 12}` / `{"maxHp": 6}` / `{"loseHpMax": 5}` | 生命及上限+X / 仅上限 / 减生命及上限 | `hpMax` 自动展开为 `max_hp` + `heal` |
| `{"dmg": "self_anima * 2"}` / `{"loseHp": "last_delta"}` | 造成伤害（可防挡） / 失去生命（无视防） | |
| `{"tipo": 2}` / `{"maxTipo": 2}` / `{"growth": 3}` | 体魄 / 体魄上限 / 本牌成长 | |
| `{"buff": "焦土", "n": 2, "to": "self", "raiseTo": false}` | 增减/加至 Buff 或负面 | **直接写中文 Buff 名**自动转原生数字 ID；支持 `"max"`/`"maxExpr"` 动态随机上限与 `"noOverflowDef":true`（气势溢出不转防，溢出量写 `last_delta`） |
| `{"again": true}` | 再次行动 | 若卡面已勾无条件 `actionAgain:true` 可省略 |
| `{"reduceDmg": 5, "hits": 2}` | 减伤次数盾 | 下 N 次受到的攻击或伤害减 X（最低为 1） |
| `{"activateNextWuXing": true}` / `{"activateUnattackedWuXing": true}` | 激活后1格/未攻击牌五行 | `activateUnattackedWuXing` 每种限 1 次，本次激活种数写 `last_delta` |
| `{"addXingWei": "self"\|"next"\|"prev"}` / `{"reverseOrder": true}` | 加星位 / 反转出牌顺序 | `next` 自动遵循反转方向 |
| `{"skipCard": 1, "to": "self"}` | 跳过下 N 张牌 | 自动记录 `last_delta=被跳过牌星级`，配合 `"跳过:星弈"` 条件使用 |
| `{"cardAtkMod": "last_delta * 4"}` | 本牌攻击修正 | **必须写在 `{"atk": ...}` 之前** |
| `{"if": "条件", "then": [...], "else": [...]}` | 条件分支 | 支持嵌套 |
| `{"spend": "水势", "n": "ceil(self_shuishi/2)", "mode": "upto", "then": [...]}` | 消耗资源分支 | `mode="upto"` 且 `n=0` 表示消耗全部；实际消耗量写入 `last_delta` |
| `{"enchantNext": "崩拳", "hits": 1, "beforeCard": true, "then": [...]}` | 下张牌附魔 | 默认自动顺延「崩拳·连」；`beforeCard:true` 在出牌前结算，支持 `enchant_gap` 间隔牌数 |
| `{"enchantNextAtk": {"base":0,"scaleSource":"self_anima","scaleNumerator":2,"scaleCap":8}, "filter": "崩拳"}` | 下次攻击附带 | 填 `filter` 时限定匹配关键词牌的首次攻击并支持动态求值 |
| `{"addTrigger": "turn_start_after_def"\|"turn_end"\|"on_def_loss"\|"on_gain"\|"enemy_on_gain"\|"before_attacked"\|"after_card"\|"enemy_after_card", "filter": "灵气\|星力"\|"耗尽灵气", "max": 1, "sharedKey": "key", "then": [...]}` | 挂起限时/限次触发器 | 支持 `turn_start_after_def`（防减半后）、`enemy_on_gain`（敌方加灵/Buff）、`before_attacked`（被攻前先反击）、`sharedKey` 同回合共享防重 |

### 2. 简写条件字符串

- 状态类：`"连云"` / `"先机"` / `"先手"` / `"后招"` / `"星位"` / `"奇数格"` / `"偶数格"` / `"击伤"`
- 五行类（支持单五行或多五行或）：`"金灵"` / `"木灵"` / `"水灵"` / `"火灵"` / `"土灵"` / `"火灵|土灵"` / `"金灵|水灵"`
- 牌名/相邻/跳过类：`"相邻:剑阵"` / `"相邻:普通攻击"` / `"上一格:崩拳"` / `"下一格:云剑"` / `"跳过:星弈"`
- 概率类（吃卦象）：`"10%"` / `"!10%"`（加 `!` 取反）
- 数值/公式比较：`"last_delta == 3"` / `"公式:self_xingli * 4 >= enemy_hp"` / `"公式:self_hp <= enemy_hp"` / `"公式:self_tipo >= self_tipo_max"`

### 3. 常用中文 Buff 速查（转译器内置 100+ 原生 Buff 自动映射）

- **正面**：`剑意(6)`、`加攻(2)`、`卦象(1)`、`星力(3)`、`护体(5)`、`临时护体(745)`、`锋锐(8)`、`铁骨(9)`、`水势(10)`、`身法(15)`、`气势(16)`、`云海(624)`、`木刺(645)`、`碎防(340)`、`焦土(801)`、`下回合加防(7)`、`下次加灵气多加(543)`、`下次加攻多加(545)`、`下次加剑意多加(547)`、`下张牌算作狂剑(331)`
- **负面**：`内伤(100)`、`虚弱(101)`、`破绽(102)`、`减攻(103)`、`困缚(104)`、`外伤(105)`、`无法行动(321)`、`内伤多触发(590)`
- **原生计数**：`连云计数(304)`、`累计加生命(313)`、`本回合失防计数(806)`、`累计加身法(810)`、`激活水灵(239)`
