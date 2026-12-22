# 练习场自定义卡牌 (`com.cuanbei.arenacarddiy`)

在 **练习场 (`com.yx.arena`)** 与 **卡牌 DIY 编辑器 (`com.cuanbei.carddiy >= 0.5.0`)** 两个前置 Mod 下，为自定义卡牌提供**高自由度战斗效果编排、原生卡面/融合/梦境渲染、CardDiy 双向同步与练习场离线实战对局**能力。

> **安全边界**：`sandboxOnly: true`，仅在 `ArenaDetector.IsInArena()` 离线练习场激活时注入自定义牌，返回大厅或停用 Mod 时自动卸载并清理状态，绝不污染正常联机对局。

## 核心能力（v0.4.0）

- **前置生态无缝联动（不修改 `card-diy/` 与 `arena`）**：
  - 直接复用 `CardDiy.dll` 的 `DiyCard` v4 数据模型、`OffscreenCardStudio`（1:1 离屏 `CardItem` 渲染，含两卡融合斜切双立绘、`DreamCardUI` 梦境卡面、5 档品质流光与原版皮肤）、`CustomArtLoader`（共享 `CardDiy/Images/` 自定义 PNG 立绘）与 `StudioLauncher`。
  - 实时拉取 `card-diy` 卡库并支持双向 v4 JSON（单卡 / 卡包 / 文件 / 剪贴板）导入导出；进入练习场自动预热立绘，配合非阻塞极速图鉴与精简工作台，支持批量删除与机制模板一键套用。
- **1/2/3 星独立可视化积木效果编排（`effectVersion = 3`）**：
  - **基础与进阶动作**：多段 / 随机区间 / 无视防御攻击、加防、增减灵气、回血、生命流失、增减生命上限、加减体魄、条件与上限再动（含返虚牌「龙」再动上限 +1）、木刺 / 加攻转木刺、七星定魂停回合（无法行动）、转移自身 Buff、跳过自身/敌方下张牌、跳至第 N 格 / 上下张 / 指定关键词牌（`jump_slot`）、逆序出牌与换位、施放全分类原版 Buff/Debuff（支持裸 Buff ID 输入与原生内伤双倍触发 `590`）、清除/减半负面、激活星位、临时升级牌组卡牌、下一次攻击附带效果，以及甜咸粽子与马牌活动机制。
  - **动态数值、成长与四则公式引擎**：支持双项四则运算缩放、消耗指定资源/Buff 层数、卡牌自成长（`[成长]` / `growth`）、本场已打出关键词牌计数（与原生狂剑计数互通）、单负面/全部负面计数加减乘除，以及内置四则公式求值器（`FormulaEvaluator`，支持 `+ - * / %`、括号、`min/max/abs/floor/ceil` 与任意 Buff ID）。
  - **条件分支与全场触发时机**：支持连云、后招、先机、先手、奇偶格、指定格位、轮次、相邻牌名、星位、五行激活、击伤、上次变动值、属性/Buff/负面阈值、卦象概率检定与 `if / else` 嵌套；支持「开局动画触发」「炼化灵植牌（按编辑方生效）」「牌组被动生效」「回合开始/结束」「受击/击伤时」「己方/敌方出牌前/后（含牌名/关键词过滤）」「使用特定牌期间属性/Buff 修改器」；支持条件免耗（灵气 / 生命 / 不消耗卡牌）、蓄灵（`chargeQi`）、耗尽（`[耗尽]`）、持续效果替换、虚弱/破绽独立倍率增减与「崩拳·连」顺延传导。
  - **描述自动生成**：支持按 1/2/3 星效果积木一键生成标准风格卡面描述（同步 CardDiy 官方配色与 `[耗尽]`/`[成长]` 等富文本规则），也可保留手动编辑描述。
- **练习场全闭环实战 & 零钩子冲突**：
  - 仅在练习场激活时向 `ConfigManager` 注入稳定 ID 段自定义牌（`77000001+`，1/2/3 星对应 `baseId` / `+10000` / `+20000`），离开回大厅自动卸载清理。
  - 支持我方/对手双端发牌、摆牌、合星（3 星防误合）、炼化、搜牌、双击图鉴按 1/2/3 级升序预览、原生战斗动作演出、伤害统计，以及工作台保存后实时热刷新场上卡面与效果；声明 24 个钩子，与 `com.yx.arena` 零钩子重叠。

## 快捷键与端口

- **`F10`**：打开 / 唤醒「练习场自定义卡牌工作台」（独立桌面窗口）
- **`CTRL+ALT+5`**：在练习场内打开「自定义卡牌图鉴」（点牌即发）
- **本机服务端口**：`127.0.0.1:28511`（仅监听回环地址并校验随机会话令牌，避让 `card-diy` 的 `28491`）

## 目录结构

```text
arena-card-diy/
├── ArenaCardDiy.csproj              # net40 主工程（可选 YX_GAME 游戏引用 / 纯 Core 编译）
├── manifest.json                    # MOD 元数据、依赖与 24 个声明钩子
├── build.ps1                        # 一键打包脚本（嵌入前端 → 编译 → yx-patch check → 单测 → pack）
├── embed_studio.py                  # 内联 studio/ 资源并 Raw DEFLATE-9 压缩生成 WorkbenchHtmlAsset.cs
├── studio/                          # 工作台前端（index.html / studio.css / constants.js / blocks.js / app.js）
├── src/
│   ├── ArenaCardDiyMod.cs           # Mod 入口、配置绑定、热键注册与练习场状态轮询
│   ├── Core/                        # 纯 Core 层（效果目录/Schema/公式引擎/求值/描述生成/双向 JSON/卡库）
│   └── Game/                        # 游戏集成层（注册表、视觉渲染、战斗引擎 partial、HTTP 桥接、悬浮栏）
└── tests/                           # xUnit 单元测试工程（ArenaCardDiy.Tests.csproj）
```

## 反射说明（YX015）

- `yx-patch check` 为 **0 error、0 条 `YX015` 警告**。
- `CustomCardBattleEngine` 不使用反射；仅 `CustomCardRegistry` 缓存 `ConfigManager` 静态牌表字段用于热注入/卸载，以及 `CustomCardVisualHooks` 缓存 `CardItem` 私有 UI 字段用于同步原生卡面、斜切融合与梦境卡面渲染。

## 一键构建、校验、测试与打包

在 `yixianpai-mod-sdk` 工作区根目录执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\arena-card-diy\build.ps1 -Pack
```

脚本将依次完成：前端内联压缩 → Release 编译 → `yx-patch check` → `dotnet test`（15 项单元测试）→ `yx-patch pack`，产物输出至 `arena-card-diy/dist/com.cuanbei.arenacarddiy-0.4.0.zip`，与 `com.yx.arena`、`com.cuanbei.carddiy` 一同导入「弈仙牌 MOD 管理器」（开启沙箱模式）即可使用。

> **独立构建提示**：若单独克隆本仓库（未放在 `yixianpai-mod-sdk` 根目录旁邻接 `../card-diy`），构建主工程时可通过 `-p:CardDiyDllPath=<路径>/CardDiy.dll` 指定前置 `CardDiy.dll`；运行单元测试工程时也需相应提供 `CardDiy` 的 `src/Core/*.cs` 路径。
