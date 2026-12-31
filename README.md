# 练习场自定义卡牌 (`com.cuanbei.arenacarddiy`)

在 **练习场 (`com.yx.arena`)** 与 **卡牌 DIY 编辑器 (`com.cuanbei.carddiy >= 0.5.1`)** 两个前置 Mod 下，为自定义卡牌提供**高自由度战斗效果编排、原生卡面/融合/梦境渲染、CardDiy 双向同步与练习场离线实战对局**能力。

> **安全边界**：`sandboxOnly: true`，仅在 `ArenaDetector.IsInArena()` 离线练习场激活时注入自定义牌，返回大厅或停用 Mod 时自动卸载并清理状态，绝不污染正常联机对局。

## 核心能力（v0.7.2）

- **前置生态无缝联动（不修改 `card-diy/` 与 `arena`）**：
  - 直接复用 `CardDiy.dll` 的 `DiyCard` v4 数据模型、`OffscreenCardStudio`（1:1 离屏 `CardItem` 渲染，含两卡融合斜切双立绘、`DreamCardUI` 梦境卡面、5 档品质流光与原版皮肤）、`CustomArtLoader`（共享 `CardDiy/Images/` 自定义 PNG 立绘）与 `StudioLauncher`。
  - 实时拉取 `card-diy` 卡库并支持双向 v4 JSON（单卡 / 卡包 / **本地 `.json` 文件选择** / 剪贴板）导入导出；支持**按 ID/卡名智能合并更新（去重并保留稳定 ID 与既有效果）**、本地完整文件持久化（`<CardDiy>/ArenaCardDiy/arena_playable_library.json` 原子写入与崩溃恢复，彻底突破 256KB 单键上限）、门派筛选、批量启停与批量删除。
  - 配套独立外部 **AI 效果转译工具**（`tools/ai-effect-translator.html` + `tools/AI_EFFECT_PROMPT.md`，零安装双击即用，不占 Mod zip 体积）：载入 `card-diy` 卡面 JSON → 一键复制 AI 提示词 → 粘贴 AI 输出简写 JSON → 校验并无损合并为双端兼容标准包。
- **1/2/3 星独立可视化积木效果编排（`effectVersion = 3`）**：
  - **基础与进阶动作**：多段 / 随机区间 / 无视防御攻击、本牌攻击修正/转化为减生命及上限（`card_atk_mod` / `lose_hp_max_hp`）、加防（自动写 `last_delta`）、增减灵气、回血、生命流失/造成伤害、增减生命上限、加减体魄、增减/加至 N 层 Buff（`raiseTo`，含原生 `焦土(801)`、`累计加生命(313)`、`本回合失防计数(806)`、`累计加身法(810)` 等）、**减伤次数盾（`damage_reduce`）**、**激活后格五行（`activate_next_wuxing`）**、属性视为 Buff（`stat_alias`）、耗灵改耗指定资源（`cost_sub`）、条件与上限再动、木刺 / 加攻转木刺、七星定魂停回合、转移 Buff、保序跳过下张牌（记录被跳过星级与卡名）/ 跳至第 N 格或关键词牌、逆序出牌与换位、清除/减半负面、激活星位、临时升级牌组卡牌、下张牌/下次攻击（支持关键词与动态公式）附带效果，以及甜咸粽子与马牌活动机制。
  - **动态数值、成长与四则公式引擎**：支持双项四则运算缩放、消耗指定资源/Buff 层数、卡牌自成长（`[成长]` / `growth`）、卡组关键词牌数（`deck_keyword_count`）、本场已打出关键词牌计数、单/全部负面计数加减乘除，以及内置四则公式求值器（`FormulaEvaluator`）。
  - **条件分支、限时/限次规则与局内统一状态浮标**：支持连云、后招、先机、先手、奇偶格、指定格位、轮次、相邻牌名/类别（含普通攻击/灵剑/剑阵/云剑/狂剑/星弈及刚跳过牌）、星位、单/多五行或激活、击伤、上次变动值、属性/Buff/负面阈值、**通用公式比较（`formula_cmp`）**、卦象概率检定与 `if / else` 嵌套；支持回合限时/限次触发规则（`on_def_loss` / `on_gain` 获得指定灵气或 Buff / 耗生命牌触发等），并通过统一风格 `CustomBattleStatusHud` 在局内实时展示。
- **练习场全闭环实战 & 零钩子冲突**：
  - 仅在练习场激活时向 `ConfigManager` 注入稳定 ID 段自定义牌（`77000001+`），离开回大厅自动卸载清理。
  - 支持我方/对手双端发牌、摆牌、合星、炼化、搜牌、双击图鉴升序预览、工作台保存后实时热刷新场上卡面与效果；声明 25 个钩子（零重叠）。

## 快捷键与端口

- **`F10`**：打开 / 唤醒「练习场自定义卡牌工作台」（独立桌面窗口）
- **`CTRL+ALT+5`**：在练习场内打开「自定义卡牌图鉴」（点牌即发）
- **本机服务端口**：`127.0.0.1:28511`（仅监听回环地址并校验随机会话令牌，避让 `card-diy` 的 `28491`）

## 目录结构

```text
arena-card-diy/
├── ArenaCardDiy.csproj              # net40 主工程（可选 YX_GAME 游戏引用 / 纯 Core 编译）
├── manifest.json                    # MOD 元数据、依赖与声明钩子
├── build.ps1                        # 一键打包脚本（嵌入前端 → 编译 → yx-patch check → 单测 → pack）
├── embed_studio.py                  # 内联 studio/ 资源并 Raw DEFLATE-9 压缩生成 WorkbenchHtmlAsset.cs
├── studio/                          # 工作台前端（index.html / studio.css / constants.js / blocks.js / app.js）
├── tools/                           # 外部零安装工具（ai-effect-translator.html 单页 AI 转译器 + AI_EFFECT_PROMPT.md）
├── packs/                           # 成品双端兼容自定义卡包（含立绘 Images/ 与标准 JSON）
├── src/
│   ├── ArenaCardDiyMod.cs           # Mod 入口、配置绑定、热键注册与练习场状态轮询
│   ├── Core/                        # 纯 Core 层（效果目录/Schema/公式引擎/求值/描述生成/双向 JSON/卡库）
│   └── Game/                        # 游戏集成层（注册表、视觉渲染、战斗引擎 partial、状态浮标、HTTP 桥接）
└── tests/                           # xUnit 单元测试工程（ArenaCardDiy.Tests.csproj）
```

## 一键构建、校验、测试与打包

在 `yixianpai-mod-sdk` 工作区根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\arena-card-diy\build.ps1 -Pack
```

脚本将依次完成：前端内联压缩 → Release 编译 → `yx-patch check` → `dotnet test` → `yx-patch pack`，产物输出至 `arena-card-diy/dist/com.cuanbei.arenacarddiy-0.7.2.zip`。
