# SWG UI 资源审查报告

- 审查对象：`D:\Users\LTJ\Documents\deepseek-harness\软件设计\ui-libs\` 下五个仓库
- 审查方式：只读检查（目录结构、README、package.json、registry 数据、源码抽样、本地脚本试跑）
- 审查时间：2026-12-02
- 本阶段只做审查与规划，未修改任何仓库、未安装依赖、未开始 UI 开发、未确定技术路线

---

## 0. 结论摘要（先看这段）

1. **五个仓库不是同一类东西，不能并列比较。**

   | 仓库 | 本质 | 与框架的关系 |
   | --- | --- | --- |
   | ui-ux-pro-max-skill | 设计知识库（规范、配色、字体、UX 规则、分栈指南） | 框架无关，且**自带 WPF / WinUI / Avalonia / UWP 专用规范** |
   | react-bits | React 组件源码集（222 个，四种风味） | 只跑在 Web（DOM / Canvas / WebGL） |
   | magicui | React 组件源码集（79 个 UI + 177 示例） | 只跑在 Web（Tailwind + motion） |
   | motion | 动画引擎库（Framer Motion 的新名字，monorepo） | 只跑在 Web / React / Vue |
   | roughViz | 手绘风图表库（d3 + roughjs） | 只跑在 Web（SVG），可 UMD 全局引入 |

   也就是说：**四个实现类资源全部是 Web 技术栈，纯 WPF 里一行代码都用不上**（除非嵌 WebView2 或照着重写）。五个里只有一个（ui-ux-pro-max）在 WPF 路线下能"直接使用"。

2. **所以顺序不能反：技术路线决定这批资源能不能用，而不是为了用资源去改架构。** 这也是本次报告把路线比较放在资源结论之后的原因。

3. **推荐路线（不建议现在实施）：C# 宿主 + React/TypeScript + WebView2，全 Web 前端 + 薄 C# 服务层。**
   理由不是"资源多"，而是：SWG 的核心诉求是"商业软件质感 + Codex 不再凭空设计"，而这批资源的 90% 是 Web 实现；选 WPF 等于把 222+79 个组件降级成截图参考，投入产出比低。同时给 WPF 留了明确改判条件（见 §6.3）。

4. **roughViz 建议不进产品。** 它的手绘风格与"专业、精致、简洁"直接冲突，README 自己也写明它是用来表达"意图/概览"而不是精确数据的。

5. **两份体积异常都已定位，属正常现象，不需要清理**：react-bits 820M 里 339M 是 `.git`、444M 是 `public/` 演示素材（301M 视频/图片 + 102M `rbp` + 26M 本地 registry）；motion 542M 里 271M 是 `.yarn` 离线缓存、256M 是 `.git`。代码本体分别只有 38M 和 6.8M。

6. **环境实测**：本机有 .NET SDK 9.0.320 和 WebView2 Runtime 158.0.4370.45，**没有 node / npm**，有 `py` 3.14.6（`python` / `python3` 是 Microsoft Store 别名，会报错）。这意味着"先装 node 工具链"是 Web 路线的一项真实前置成本。

---

## 1. 核查环境与前提

| 项目 | 实测结果 | 命令/依据 |
| --- | --- | --- |
| 工作区 | `D:\Users\LTJ\Documents\deepseek-harness\软件设计` | `ls` |
| ui-libs 五个目录 | 均存在，与任务描述一致 | `du -sh */` |
| .NET SDK | 9.0.320（`C:\Program Files\dotnet\sdk`） | `dotnet --list-sdks` |
| WebView2 Runtime | 158.0.4370.45（已安装） | 注册表 `{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}` 的 `pv` |
| Node.js / npm | **不存在**（PATH 内无 `node`、`npm`、`pnpm`、`yarn`、`bun`；`C:\Program Files\nodejs` 不存在） | `which node npm` 等 |
| Python | `py` → 3.14.6 可用；`python` / `python3` → Store 别名占位，实际报"未安装" | `py --version` |
| SWG 既有代码 / 需求文档 | **本工作区未找到**（`find` 无 `.csproj` / `.sln` / `*SWG*` 命中） | `find` |
| 既有参考资料 | `Copilot界面中文对照.png`（2704×1337，GitHub Copilot 桌面版截图 + 中文批注） | 已读 |

> 说明：因为没找到既有的 SWG 需求文档或代码库，本报告对"产品已确认需求"不做任何推断，只以任务书里给出的 UI 目标为基准。这一点列入 §10 的待确认项。

---

## 2. 五个仓库详细审查

### 2.1 ui-ux-pro-max-skill

**基本信息**

| 项 | 值 |
| --- | --- |
| 版本 | 2.15.0（`skill.json`） |
| 许可 | MIT |
| 作者 | NextLevelBuilder |
| 最后提交 | 2026-12-02（`fix(search): validate incompatible CLI option combinations (#628)`） |
| 体积 | 31M（`.git` 7.0M、`cli` 5.2M、`src` 4.1M、`stack` 2.1M、`screenshots` 1.1M） |
| 运行要求 | Skill 本体只需 Python 3.x（`search.py` 纯标准库，无第三方依赖）；CLI 安装器需要 Node |

**它是什么（不要被名字误导）**

不是组件库，是**可检索的设计决策数据库 + 一套给 AI 用的规则文档**。核心在 `src/ui-ux-pro-max/`：

```text
src/ui-ux-pro-max/
├── data/
│   ├── styles.csv            90 行 / 89 条风格（80 可检索，51 active，29 补充，9 废弃）
│   ├── colors.csv            195 行 / 194 套配色（含语义角色：primary/card/muted/border/ring…）
│   ├── products.csv          195 行 / 194 个产品类型画像
│   ├── ui-reasoning.csv      195 行 / 194 条推理档案（风格↔产品↔配色↔字体的决策链）
│   ├── typography.csv        75 行 / 74 组字体配对
│   ├── ux-guidelines.csv     142 行 / 141 条 UX 规则（含 Do / Don't / 代码示例 / 严重度）
│   ├── charts.csv            26 行 / 25 种图表建议
│   ├── icons.csv             106 行 / 105 个精选图标
│   ├── motion.csv            21 行 / 20 个 GSAP 动效预设
│   ├── google-fonts.csv      1935 行（字体元数据）
│   └── stacks/               23 个技术栈的专项规范
├── scripts/                  search.py / design_system.py / reasoning_contract.py / validate_data.py
└── templates/
```

**关键发现：它有针对桌面原生的规范。** `data/stacks/` 里 23 个栈，除 Web 栈外还有：

```text
wpf.csv (57 行)   winui.csv (60 行)   avalonia.csv   uwp.csv   javafx.csv   pyside6-qss.csv
```

抽样 `wpf.csv` 的条目是真规范，不是占位符，例如：

- 「Use XAML for declarative UI」：XAML 写结构，别在 code-behind 建控件树（Low）
- 「Set x:Class on root element」（High）
- 「Implement INotifyPropertyChanged」：给出了 `if (_name != value) { ... OnPropertyChanged(); }` 的正确/错误对照（High）
- 「Use ObservableCollection for lists」（High）
- 「Prefer attached properties for layout」：反对用 Margin 硬顶（Medium）

每条都带 `Docs URL` 和 `Verified At`（2026-08-13），可直接作为 Codex 的 WPF 硬约束。

**能不能跑（已实测）**

```bash
# 本机必须用 py，不能用 python/python3
py src/ui-ux-pro-max/scripts/search.py "desktop dashboard dark professional" --domain style -n 3
py src/ui-ux-pro-max/scripts/search.py "dark slate blue accent developer tool desktop" --domain color -n 2
```

两条都成功返回结构化结果（见 §11）。可用 domain：`product / style / color / typography / ux / chart / landing`，另有 `--stack <name>`。

**与 SWG 的匹配度实测**

- 风格库里有 **`data-dense-dashboard`**，给出的变量几乎就是 SWG 需要的：
  `--grid-gap: 8px; --card-padding: 12px; --font-size-small: 12px; --table-row-height: 36px; --sidebar-width: 240px; --header-height: 56px`，并明确"最小内边距 8–12px、12 列网格、表头 sticky、hover 行高亮"。
- 配色库里 **`Developer Tool / IDE`** 这套与"深蓝灰底 + 蓝强调"高度同源：
  `background #0F172A`、`card #1B2336`、`muted #272F42`、`border #475569`、`foreground #F8FAFC`、`muted-foreground #94A3B8`。**但它的 accent 是绿色 `#22C55E`，SWG 要换成蓝色**（建议 `#3B82F6` / `#2563EB` 一档，对比度需按 4.5:1 校验）。
- 局限：`products.csv` 的 194 条里**没有"模组管理器 / 游戏工具 / 启动器"类目**。查询 `desktop mod manager utility app` 与 `game launcher` 都是 0 命中（脚本明确返回"no match，别当空值处理"）。所以 SWG 的产品画像要自建，不能直接抄。

**对 SWG 的实际价值：高（唯一的"规范来源"）。**
**Codex 能否直接用：能。** 三条路径：①把 `.claude/skills/ui-ux-pro-max/SKILL.md` 与 `references/quick-reference.md`、`references/pro-rules.md` 作为规则注入；②让 Codex 用 `py .../search.py` 按需检索；③直接把 `wpf.csv` / `react.csv` / `shadcn.csv` 转成项目内的约束条目。

---

### 2.2 react-bits

**基本信息**

| 项 | 值 |
| --- | --- |
| 许可 | **MIT + Commons Clause v1.0**（关键差异，见下） |
| 规模 | 222 个组件源码（`src/content` 下 `.jsx` 计数） |
| 最后提交 | 2026-12-01 |
| 体积 | 820M（`.git` 339M、`public` 444M、`src` 38M） |
| 依赖面 | 很宽：React 19、Tailwind 4、GSAP、motion、three、@react-three/*、ogl、matter-js、vgpu、face-api.js、mathjs… |

**分类与数量（实测目录计数，与 README 表格一致）**

| 分类 | 目录 | 数量 | 对 SWG 的可用性 |
| --- | --- | ---: | --- |
| Text Animations | `src/content/TextAnimations` | 33 | 低：多为标题级花哨文字（Glitch/Scramble/ASCII） |
| Animations | `src/content/Animations` | 39 | 低–中：多为鼠标跟随、粒子、扭曲；少量（FadeContent、StarBorder、GlareHover）可用 |
| Components | `src/content/Components` | 48 | 中：Stepper、Dock、LineSidebar、ChromаGrid、Counter、TiltedCard 有参考价值 |
| Micro | `src/content/Micro` | 35 | **高**：按钮、开关、滑块、状态标记、Toast、SwipeRow 这类正是桌面软件要的细节 |
| Backgrounds | `src/content/Backgrounds` | 63 | 极低：全屏粒子/Shader/Aurora，与"不要霓虹光效、不要装饰动画"直接冲突 |

**依赖普查（对 222 个 `.jsx` 做 import 统计）**

```text
react 222 | @hugeicons 54 | gsap 30（18 个文件实引） | motion 28 | ogl 10
three 8 | react-dom 5 | vgpu 2 | matter-js 2 | @react-three 2 | @gsap 2 | @use-gesture 1
```

含义：**约 1/4 的组件会拖进 GSAP 或 three.js 级依赖**，桌面软件不该背这个包。取件时必须按组件逐个看 `dependencies`，只挑 `motion`/纯 CSS 的那批。

**四种风味**

`src/` 下同时存在 `ts-default`（TS + 纯 CSS，用 CSS 变量）、`ts-tailwind`、`css`、`tailwind`，`src/content/<Category>/<Name>/` 里是各变体源码。**做自有设计系统时优先取 `ts-default` 风味**——它不绑 Tailwind 的原子类，改 token 更干净。

**离线取件可行（重要）**

`public/r/` 下有 **1291 个 registry JSON**（形如 `ASCIIText-TS-CSS.json`），是 jsrepo/shadcn 的产物格式，`public/llms.txt`（104K）是专门写给 AI 的索引，里面明确说明"每个组件 4 个变体、依赖因组件而异、用前先装依赖"。**所以即使不联网、不装 node，Codex 也能直接从本地 JSON 里取出组件源码和依赖清单。**（`public/rbp` 102M 未逐项核对用途，见 §10。）

**许可要点（必须记录）**

`LICENSE.md` 原文：_"You may use this Software, including for any commercial purpose, **so long as you do not sell, sublicense, or redistribute the components themselves** — whether alone, in a bundle, or as a ported version."_

对 SWG 的含义：**把组件嵌进 SWG 里卖没问题**；把组件单独打包成组件库再分发/售卖不行；把 react-bits 的 tools/sounds 做成托管服务也不行。保留版权声明即可。

**对 SWG 的实际价值：中。** 价值集中在 Micro（35 个）与少数 Components，Backgrounds 整类不取。
**Codex 能否直接用：能（取件式）。** 但必须先立"白名单 + 依赖红线"，否则它会顺手把 three.js 拖进来。

---

### 2.3 magicui

**基本信息**

| 项 | 值 |
| --- | --- |
| 许可 | MIT |
| 规模 | `registry-ui.ts` **79 个 UI 组件**；`registry-examples.ts` 177 个示例；`registry/magicui/` 81 个 `.tsx`（含 1 个 type-test） |
| 最后提交 | 2026-12-02（`fix(registry): respect reduced motion in WordRotate, SpinningText and SparklesText`） |
| 体积 | 29M（`.git` 11M、`apps/www/public` 10M） |
| 栈 | Next 16 + React 19 + Tailwind 4.3 + `motion@12` + Radix + `cn`(clsx+tailwind-merge) |

**依赖真相**：81 个组件里 **38 个引 motion，其中 35 个是 `motion/react`**；也就是说 magicui ≈ "Tailwind + motion + Radix 的动效组件层"。它不提供表格、表单、树、虚拟列表这类"应用型"组件。

**定位偏差（这是它最大的问题）**：README 自述是 _"Beautifully designed landing page components"_、LLM 索引第一句是 _"landing page components"_。目录里大量 `bento-grid / marquee / meteors / globe / particles / retro-grid / warp-background / iphone / android`——**是营销落地页的语言，不是桌面工具的语言**。

真正能进 SWG 的是少数：`number-ticker`（数字滚动，用于统计与计数）、`animated-list`（事件流/日志流）、`blur-fade`（页签切换）、`border-beam` / `shine-border`（**极少量**用于"正在扫描"的状态提示）、`file-tree`（恢复中心的目录预览）、`code-comparison`（配置差异对比）、`scroll-progress`、`animated-circular-progress-bar`（扫描进度，需改造）。

**离线取件也可行**：`apps/www/public/r/` 有 **262 个 registry JSON**，单个 JSON 内直接内联了组件源码和 `dependencies`（例如 `number-ticker.json` 里 `"dependencies": ["motion"]` + 完整 tsx 源码）。另有 `public/llms.txt`、`llms-full.txt`、`mcp.json`，以及仓库内自带的 agent skill：`skills/magic-ui/SKILL.md`（含 `references/components.md`、`references/recipes.md`）——**这份 SKILL 可以直接给 Codex 读**，它甚至写了"一个视口内不要堆多个高动效"这类克制规则。

**对 SWG 的实际价值：中。** 作"动效与微交互取件库"，但必须做减法，默认只开 8–10 个。
**Codex 能否直接用：能（取件式 + 自带 SKILL）。**

---

### 2.4 motion

**基本信息**

| 项 | 值 |
| --- | --- |
| 许可 | MIT |
| 版本 | `motion` 14.14.0 / `framer-motion` 14.14.0 / `motion-dom` 14.14.0 / `motion-utils` 14.7.0 |
| 结构 | Yarn workspaces + Turborepo + Lerna monorepo |
| 最后提交 | 2026-11-26 |
| 体积 | 542M（`.yarn` 271M 离线缓存、`.git` 256M、`packages` 6.8M、`dev` 6.3M） |

**它是什么**：Framer Motion 改名后的本体。README 明确 _"Framer Motion is now Motion. Import from `motion/react` instead of `framer-motion`."_

`packages/` 五个包的分工（`CLAUDE.md` 有权威说明）：

```text
motion          对外门面包（npm i motion），re-export framer-motion，提供 motion/react、motion/mini
framer-motion   React 实现核心：组件、hooks、手势、布局动画
motion-dom      框架无关的 DOM 动画层：animate / scroll / gestures / effects
motion-utils    纯工具：easing、数学、错误处理（零依赖）
config          构建配置
```

**关键判断：SWG 不需要这个仓库的源码，只需要 npm 上的 `motion` 包。** 仓库的价值是"文档与实现参考"——想看某个 spring 参数怎么算、某个布局动画的 FLIP 实现、某个 `AnimatePresence` 边界情况，才翻源码。仓库里还有 `.claude/overviews/projection.md`、`.agents/skills/{fix,improve}`，是给 agent 用的实现说明。

**对 SWG 的实际价值：高（唯一动画运行时）。** 它能同时满足"过渡自然"和"可关掉 / 尊重 reduced-motion"两个硬要求。
**Codex 能否直接用：能，但用法是 `npm i motion` + 查文档，不是 copy 源码。**

---

### 2.5 roughViz

**基本信息**

| 项 | 值 |
| --- | --- |
| 版本 | 2.0.5 |
| 许可 | MIT |
| 最后提交 | **2023-11-23**（三年未动） |
| 体积 | 14M |
| 依赖 | `d3-array/axis/fetch/force/format/scale/scale-chromatic/selection/shape` + `roughjs` |
| 产物 | `dist/roughviz.umd.js`、`dist/roughviz.cjs.js`、`dist/roughviz.es.js`（已构建好，可直接 CDN/UMD 引） |

**能力**：README 列 7 类（Bar / BarH / Donut / Line / Pie / Scatter / StackedBar），`src/` 里还有 `Network.js`、`Force.js` 未进 README 表格，实际图表类 9 个 + `Chart.js` 基类。可 JSON/CSV 喂数据，可导出 PNG。

**它的自我定位（原文）**：_"Use these charts where the communication goal is to show intent or generality, and not absolute precision. Or just because they're fun and look weird."_ —— 即"故意画歪"的示意性图表。

**对 SWG 的实际价值：低。** 与"专业、精致、数据清晰突出"的验收目标冲突；手绘抖动的线条在密集仪表盘里会读成"渲染错误"。唯一可能的合法用途是"关于页 / 空状态插画"这种非数据场景，但那也不需要引 14M 的库。
**建议：保留在 ui-libs 里作为参考（它的 `fillStyle`/`roughness` 参数化思路可以借鉴到"空状态手绘插画"），不进入产品依赖。**
**Codex 能否直接用：技术上能（UMD 一行 script），但不应列入允许清单。**

---

## 3. 功能重复矩阵

两个组件库重叠明显，必须先定"谁优先"，否则 Codex 会两边都抄，视觉立刻散架。

| 能力 | react-bits | magicui | 取舍建议 |
| --- | --- | --- | --- |
| 数字滚动 | `CountUp` | `number-ticker` | **magicui**（spring 参数更细，依赖仅 motion） |
| 列表逐项入场 | `AnimatedList` | `animated-list` | **magicui**（带 delay 序列，语义就是"事件流"） |
| 淡入/模糊入场 | `FadeContent`、`BlurText` | `blur-fade` | **magicui**（`blur-fade` 更轻，无 GSAP） |
| 边框光效 | `StarBorder`、`ElectricBorder` | `border-beam`、`shine-border` | **magicui**，且只允许用于"运行中/扫描中"状态 |
| 发光按钮 | `SpecularButton` | `shiny-button`、`pulsating-button` | 都不默认用；主按钮用实色 + hover 亮度差 |
| 导航/Dock | `Dock`、`LineSidebar`、`PillNav` | `dock` | **react-bits `LineSidebar`** 作左侧导航参考（最接近桌面侧栏），不引 Dock |
| 文字拆分动画 | `SplitText`、`BlurText`、`TextType` | `text-reveal`、`word-rotate` | 产品内**一律不用**（页面标题不需要逐字动画） |
| 文件树 | — | `file-tree` | magicui 独有，恢复中心可直接用 |
| 差异对比 | — | `code-comparison` | magicui 独有，配置 diff / 日志对比可用 |
| 背景粒子/Shader | 63 个 | `particles`、`meteors`、`retro-grid` 等 | **全部不用** |

结论：**默认 magicui，react-bits 只在两处开口**——①Micro 类里的控件级交互（开关、滑块、SwipeRow、Toast）；②`LineSidebar` 这类布局型组件作参考。理由是 magicui 的依赖面窄（motion + Radix），代码更短，动效默认更克制。

---

## 4. 体积异常分析

任务要求"发现体积异常先分析原因，不要擅自删除"。已定位，**均为素材/缓存/历史，不是代码冗余**：

**react-bits 820M**

```text
.git               339M   提交历史（含大文件历史，未逐条审计）
public/assets      301M   组件演示用的视频/图片素材
public/rbp         102M   用途未逐项核对（疑似 Pro 预览素材）
src                 38M   222 个组件 × 4 变体 + 展示站源码
public/r            26M   1291 个 registry JSON（离线取件用，值得保留）
public/og           14M   Open Graph 图
```

**motion 542M**

```text
.yarn              271M   Yarn Berry 离线缓存（zero-install）
.git               256M   提交历史
packages           6.8M   真正的库代码
dev                6.3M   各框架 demo
plans              1.6M
```

**magicui 29M / ui-ux-pro-max 31M / roughViz 14M**：结构与体积相符，无异常（ui-ux-pro-max 的 `.git` 7M、`cli` 5.2M 都合理）。

**处理建议**：不清理、不移动。若将来要瘦身，正确做法是 `git clone --depth 1` 另存一份"轻量参照副本"，而不是在现仓库上删文件。

---

## 5. 两条 UI 技术路线比较

先给结论表，再分项说明。**带"经验值"的数字是行业区间，不是本机实测**（本机没有 SWG 工程可测）。

| 维度 | A. C# + WPF | B. C# 宿主 + React + WebView2 |
| --- | --- | --- |
| 五仓可用性 | 只有 ui-ux-pro-max 可用（规范 + `wpf.csv` 56 条） | 五仓里四个可用（react-bits / magicui / motion / roughViz），ui-ux-pro-max 换用 `react`/`shadcn` 栈规范 |
| 可直接使用的资源 | `wpf.csv` 56 条硬规则；其余仓库只能当"截图/参数参考" | 222 个组件 + 79 个组件 + motion 引擎 + 本地 registry JSON 全量可取件 |
| 只能参考的资源 | react-bits / magicui / motion / roughViz 的全部代码 | roughViz（不引）、react-bits 的 Backgrounds、magicui 的落地页组件 |
| 额外开发成本 | 控件库要自建：按钮/输入/下拉/表格/树/页签/Toast/模态/进度环，逐个写 Style + ControlTemplate；动效用 Storyboard 手写，做不出 spring 手感；深色主题要准备两套资源字典 | 前置成本：装 Node 工具链、搭 Vite、配 Tailwind/PostCSS、做 C#↔JS 桥、写打包脚本（前端产物 embed 进程序集或随包分发）；表格要引虚拟滚动 |
| 维护难度 | 单语言单进程，XAML 与 C# 一起改，调试直观；但样式改动成本高（改一个圆角要动模板），迭代慢 | 双语言双运行时，改 UI 只动前端、热更快；但跨语言调试（DevTools + VS 双开）、桥接契约要维护 |
| UI 实现效果 | 中上。做到"不像 2010 年 WinForms"没问题，做到"商业软件质感"要极强的手工打磨（阴影层次、1px 描边、亚像素对齐、字体 hinting、滚动条细节） | **上限最高**。圆角/阴影/毛玻璃/微交互/过渡都能做到像素级，且与 Copilot / VS Code / Discord 这类参考物同源 |
| Windows 原生集成 | **最顺**：文件关联、托盘、单实例、服务、UAC 提升、任务栏进度、JumpList、性能计数器、Shell 扩展、原生拖放、多显示器 DPI 全部一等公民 | 需桥接：文件拖放（`WebView2` 的 DragDrop 要拦 `CoreWebView2` 事件再转 JS）、右键菜单、剪贴板、文件对话框、托盘、单实例、UAC —— 都能做，但每一项都是"写一次桥 + 写一次 TS 类型" |
| 对 AI 编程的友好度 | 中。XAML 训练数据少、模板语法长，模型容易写出"能跑但难看"的模板，且错误定位靠试 | **高**。CSS/Tailwind/React 生态语料最多；react-bits/magicui 自带 `llms.txt` 与本地 registry JSON；motion 文档结构化；改样式是幂等的小 diff，适合 AI 迭代 |
| 内存（经验值） | 约 60–120MB（表格虚拟化后） | 约 150–280MB（Chromium 基线 + 渲染进程）；进程数 4–8 |
| 冷启动（经验值） | 约 0.3–0.8s | 约 0.8–1.8s（可用前端预渲染 + 容器预热压到 1s 内） |
| 安装包（经验值） | framework-dependent 约 5–10MB；self-contained 约 70–90MB | 前端产物 2–5MB；框架依赖发布约 10–15MB；WebView2 用系统 Runtime（0MB）或固定版本（+130MB） |
| 对"高信息密度表格"的支持 | **强**：DataGrid 虚拟化成熟，列固定/排序/分组/行详情都现成 | 需自建：TanStack Table + 虚拟行 + 自定义列宽拖拽 + 右键菜单；做得好也很强，但是纯手写工作量 |
| 风险点 | 视觉永远差一口气，最后大概率还是"AI 设计的界面不好看"这个原始问题 | 体积/内存偏大；桥接层是最容易出 bug 的地方；Win10 早期版本可能缺 WebView2（需检测 + 引导） |

### 5.1 分项说明（关键差异）

**① "能否使用这五个仓库"是伪问题，真问题是"你要不要用 Web 渲染"。**
react-bits / magicui / motion 三个加起来 300+ 组件，全部是 DOM/SVG/Canvas。WPF 里唯一的"使用"方式是照着截图重画 XAML——那就等于没用。

**② WPF 路线的真实成本不在"写界面"，在"补细节"。**
WPF 默认控件的视觉语言停在 Fluent/Aero 之间：圆角要自己裁、阴影要 `DropShadowEffect`（性能差）或九宫格图片、滚动条要重写模板、焦点框要压掉系统默认、深色主题要为每个控件准备两套资源字典。这些都是"看起来应该很简单"但实际很耗时的活。相比之下，CSS 里 `border-radius: 8px; box-shadow: 0 1px 2px rgba(0,0,0,.4)` 一行就是成品。

**③ WebView2 路线的真实成本在"桥"，不在"界面"。**
必须一开始就定死契约，否则后期到处打补丁。建议的桥接清单（后续实施阶段使用，本次不实施）：

```text
JS → C#（webMessage）：chooseFolder / chooseFiles / revealInExplorer / readPakHeader /
                       startScan / cancelScan / applyPlan / exportLog / getAppInfo
C# → JS（PostWebMessageAsJson 事件流）：scan.progress / scan.log / scan.done /
                       task.progress / toast / theme.changed / update.available
约定：全部走 JSON 信封 { id, type, payload }，C# 侧统一 try/catch 回 { id, error }；
      大列表分页拉取（cursor + pageSize），不一次性灌 JSON。
```

**④ 一个必须避免的坑：混合架构。** "主界面 WPF、部分页面嵌 WebView2"会同时拿到两套问题（两套样式体系、两份组件、两处滚动条、两种字体渲染、两种右键菜单），且视觉一致性永远调不齐。**要么全 WPF，要么全 Web 前端 + 薄 C# 宿主**，不要中间态。

**⑤ 与参考物的距离。**
工作区里的 `Copilot界面中文对照.png` 是很合适的对标物：极窄左栏、无边框深色标题栏、居中单输入区、卡片式建议项、底部头像+设置。这类界面用 Web 技术复刻是"照着抄作业"，用 WPF 复刻是"重新发明"。

---

## 6. 推荐路线与理由（不实施）

### 6.1 推荐：B —— C# 宿主 + React + TypeScript + WebView2

```text
SWG.App            .NET 9 / WPF 或 WinUI3 壳（仅窗口、托盘、单实例、消息泵、WebView2 容器）
SWG.Core           扫描/保护/恢复/工坊逻辑、文件系统、SQLite、日志
SWG.Bridge         CoreWebView2 桥：命令路由、事件流、权限校验、序列化
SWG.UI             Vite + React 19 + TS + Tailwind（tokens 由设计系统生成）
```

**理由（按权重排序）**

1. **它直接解决"AI 设计的界面不好看"这个原始问题。** 视觉上限最高，且改动是 CSS 级小 diff，AI 可以高频迭代到满意为止；WPF 的模板语法让 AI 每次改动都像重写。
2. **资源利用率。** 同样的五个仓库，B 路线能把 222+79 个组件、motion 引擎、两份本地 registry 全部变成可用原料；A 路线只剩一份 CSV。
3. **目标形态本身就是 Web 式布局。** "左侧导航 + 右侧内容 + 高密度表格 + 卡片式总览"是 Web 后台的强项，WPF 反而要绕。
4. **对 Codex 友好度是硬指标。** 任务书明确要求"让 Codex 不再凭空设计"。B 路线能给出：token 文件 + 组件白名单 + `llms.txt` + 本地 registry JSON + lint 规则，全是机器可读的约束；WPF 只能给 XAML 规范文本。

### 6.2 代价要提前认账

- 必须装 Node 工具链（本机目前没有）。
- 内存基线翻倍，安装包 +3–5MB（不含 Runtime）。
- 桥接层要写、要测、要有契约文档，否则会变成 bug 温床。
- 表格必须自己做虚拟化，不能"先渲染 3000 行再说"。

### 6.3 什么情况下应改判为 WPF（写清楚，避免以后拍脑袋）

满足任意两条即建议回到 A：

1. 实测内存必须 < 120MB（例如面向低配用户/多开场景）。
2. 需要支持没有 WebView2 的目标环境（Win7 / LTSC 精简版 / 离线内网），且不能接受固定版本 Runtime 的 +130MB。
3. 主界面 80% 以上是"表格 + 表单 + 系统对话框"，几乎没有视觉表达需求。
4. 需要深度 Shell 集成（右键菜单扩展、预览窗格、拖放到资源管理器）成为核心卖点。
5. 团队/工具链无法接受双语言维护。

**当前任务书描述的目标（现代化、商业质感、深色主题、8 个页面、动画适量）指向的是 B。**

---

## 7. 推荐 UI 设计工具链（职责划分）

| 角色 | 采用 | 具体用法 | 明确不用的部分 |
| --- | --- | --- | --- |
| 设计规范与 UX 决策 | **ui-ux-pro-max** | 唯一"规则来源"。用 `py search.py` 检索；`styles.csv` 取 `data-dense-dashboard`；`colors.csv` 取 `Developer Tool/IDE` 并改 accent 为蓝；`ux-guidelines.csv` 作验收清单；`react`/`shadcn` 栈规则作实现约束 | `landing.csv`（营销页结构与 SWG 无关）、`products.csv` 里无模组管理器类目，不硬套 |
| 组件与交互取件 | **react-bits** | 白名单：Micro 全类（35）+ `Components/{Stepper,LineSidebar,ChromаGrid,Counter,Dock(仅参考),TiltedCard}`；取 `ts-default`（纯 CSS 变体） | `Backgrounds` 全类、`TextAnimations` 全类、任何引 three/ogl/gsap 的组件（30 个 gsap + 18 个 three 系） |
| 动效组件取件 | **magicui** | 白名单：`number-ticker`、`animated-list`、`blur-fade`、`border-beam`、`shine-border`、`file-tree`、`code-comparison`、`animated-circular-progress-bar`、`scroll-progress`、`animated-theme-toggler` | bento/marquee/meteors/globe/particles/retro-grid/warp-background/iphone/android 等落地页组件 |
| 动画引擎 | **motion** | `npm i motion`，只用 `motion/react` 的 `motion.div`、`AnimatePresence`、`layout`、`useSpring`；统一时长 token（见 §8 的 `motion.md`） | 不引 GSAP（另一套心智 + 体积）；不用 ScrollTrigger 类滚动叙事 |
| 图表 | **不用 roughViz** | 统计页用 ECharts（或 Recharts）。roughViz 仅作"空状态手绘插画"的参数参考 | roughViz 全部运行时 |

### 7.1 依赖红线（写进 Codex 约束）

```text
允许：react, react-dom, motion, clsx, tailwind-merge, lucide-react,
      @tanstack/react-table, @tanstack/react-virtual, echarts, zod
禁止：three, @react-three/*, ogl, gsap, matter-js, vgpu, face-api.js, mathjs,
      rough-viz, canvas-confetti, lenis, react-tweet
单次新增依赖必须写明：用途 / 体积(gzip) / 是否可用现有依赖替代
```

---

## 8. SWG 专用 UI 设计规范（建议目录结构）

建议位置：`D:\Users\LTJ\Documents\deepseek-harness\软件设计\swg-design-system\`

```text
swg-design-system/
├── README.md                      总览：体系地图、阅读顺序、变更流程
├── 00-foundation/
│   ├── 01-design-principles.md    设计原则（克制、密度、层级、可信）
│   ├── 02-color-system.md         色彩体系 + 深/浅两套 token 表 + 对比度校验记录
│   ├── 03-typography.md           字体族/字号阶梯/行高/字重/中英混排/数字等宽
│   ├── 04-spacing-grid.md         4px 基准间距、8px 网格、圆角阶梯、层级阴影
│   ├── 05-iconography.md          图标库选择（lucide）、尺寸、描边、语义映射
│   └── 06-elevation-borders.md    表面层级（bg/surface/raised/overlay）与 1px 描边规则
├── 10-components/
│   ├── 01-component-inventory.md  组件清单（自研/取件/禁用 三张表）+ 依赖红线
│   ├── 02-buttons-inputs.md       按钮/输入/选择/开关/滑块的规格与状态矩阵
│   ├── 03-data-table.md           表格规格（行高 36/紧凑 32、列宽策略、排序/筛选/多选/右键）
│   ├── 04-navigation.md           左侧栏（240px/折叠 64px）、面包屑、页签、命令面板
│   ├── 05-feedback.md             进度/骨架/空状态/错误/Toast/确认对话框
│   └── 06-overlays.md             模态/抽屉/悬浮卡的尺寸、遮罩、焦点陷阱、Esc 行为
├── 20-motion/
│   ├── 01-motion-principles.md    动效只服务"因果/空间/状态"，禁止装饰性动画
│   ├── 02-motion-tokens.md        时长（80/120/180/240ms）、缓动（standard/enter/exit）、spring 参数
│   ├── 03-interaction-patterns.md 页面切换、列表增删、扫描进度、Toast、展开收起
│   └── 04-reduced-motion.md       prefers-reduced-motion 降级规则（哪些必须关）
├── 30-layout/
│   ├── 01-app-shell.md            标题栏（自定义/系统）、侧栏、内容区、状态栏、最小窗口尺寸
│   ├── 02-page-templates.md       8 个页面的栅格模板（总览/模组/扫描/保护/恢复/统计/设置/日志）
│   ├── 03-density-rules.md        信息密度档位（舒适/标准/紧凑）与切换规则
│   └── 04-responsive-min.md       窗口 1024×680 到 2560×1440 的断点行为（桌面优先，非移动优先）
├── 40-quality/
│   ├── 01-acceptance-checklist.md 视觉验收清单（逐条可勾，含"不合格示例"描述）
│   ├── 02-accessibility.md        对比度、键盘、焦点可见、屏幕阅读器、IME 输入
│   ├── 03-performance-budget.md   首屏 <1.2s、切页 <120ms、表格 5000 行滚动 ≥55fps
│   └── 04-review-process.md       截图对比流程、评审角色、打回标准
├── 50-ai/
│   ├── 01-codex-ui-contract.md    Codex 开工前必读：允许/禁止、文件边界、提交前自检
│   ├── 02-prompt-recipes.md       8 类常见任务的提示模板（新页面/改密度/加状态/接桥…）
│   └── 03-forbidden-patterns.md   反面清单（渐变滥用、霓虹、居中大标题、卡片堆叠、圆角不一致…）
└── tokens/
    ├── tokens.dark.json           深色（默认）
    ├── tokens.light.json          浅色
    └── tokens.css                 由 JSON 生成的 CSS 变量（供 Tailwind/原生共用）
```

### 8.1 建议的 token 起点（来自 §2.1 实测配色，accent 改为蓝，待校验对比度）

```json
{
  "color": {
    "bg":            "#0B1220",
    "surface":       "#111A2B",
    "surfaceRaised": "#1B2336",
    "overlay":       "#0F172A",
    "border":        "#2A3548",
    "borderStrong":  "#475569",
    "fg":            "#F8FAFC",
    "fgMuted":       "#94A3B8",
    "fgSubtle":      "#64748B",
    "accent":        "#3B82F6",
    "accentHover":   "#60A5FA",
    "accentFg":      "#0B1220",
    "success":       "#22C55E",
    "warning":       "#F59E0B",
    "danger":        "#EF4444"
  },
  "radius": { "sm": 4, "md": 6, "lg": 10, "xl": 14 },
  "space":  { "1": 4, "2": 8, "3": 12, "4": 16, "5": 20, "6": 24, "8": 32 },
  "font":   { "ui": "Inter var / 系统中文", "mono": "JetBrains Mono", "size": { "xs": 11, "sm": 12, "md": 13, "lg": 15, "xl": 18 } },
  "motion": { "fast": 80, "base": 120, "slow": 180, "page": 240 }
}
```

注意：`md` 字号 13 / 行高 1.45 是"桌面高密度"档，不是 Web 的 16px 正文。这一点必须在 `03-typography.md` 里写死，否则 Codex 会按网页习惯给你 16px。

---

## 9. 后续设计与开发流程（建议分阶段，带闸门）

| 阶段 | 内容 | 产出 | 通过标准（闸门） |
| --- | --- | --- | --- |
| P0 决策 | 确认技术路线（A/B）、确认 8 个页面的功能清单与信息架构 | 一页决策记录 | 你签字确认路线 |
| P1 设计系统 | 落地 §8 的 `00-foundation` + `tokens`（两套主题、对比度实测） | tokens.json / tokens.css / 色板与字体规范 | 深色对比度全部 ≥4.5:1（大字 ≥3:1） |
| P2 静态原型 | 用真 token 做 3 个关键页的**静态高保真**：总览、模组管理、扫描中心（可只在浏览器里看） | 可运行静态页 + 截图 | 你先看截图确认"这就是我要的质感"，再往下 |
| P3 组件库 | 12 个基础控件 + 数据表格（TanStack Table + 虚拟行） | 组件页（Storybook 式单页罗列所有状态） | 每个控件有 default/hover/active/focus/disabled/loading 六态 |
| P4 页面骨架 | 8 个页面接入真实布局与假数据，桥接层只做 mock | 可点击走通的整应用（假数据） | 每个页面有 空/加载/错误/满数据 四态 |
| P5 接真 | 桥接 C# 服务，接扫描/保护/恢复的真实流程 | 可跑通的构建 | 连续操作 30 分钟无卡顿、无内存增长 |
| P6 动效与打磨 | 只做 §8 `20-motion` 里列出的 6 类动效 | 动效清单逐条打勾 | 关掉动效后功能完全可用 |
| P7 验收 | 按 `40-quality/01-acceptance-checklist.md` 逐条过 + 截图对比 | 验收记录 | 全部通过才进入发布流程 |
| P8 Codex 接入 | 把 `50-ai/` 三份文档 + tokens + 依赖红线做成项目内 AGENTS/规则文件 | 规则文件 | 新会话里 Codex 能不问就产出合规页面 |

**每个阶段结束停下来给你确认，不自动往下走。** 尤其 P2 的静态原型：如果质感不对，P3 之后全是沉没成本。

### 9.1 关于 Codex 的约束要点（P8 会展开）

- 给 Codex 的不是"设计理念"，而是**可判定的规则**：允许的 token、允许的组件白名单、允许的依赖、禁止的模式、文件边界。
- 每次任务要求它先输出"将使用哪些 token / 哪些组件"，再写代码。
- 提交前自检脚本：扫描硬编码色值（`#[0-9a-f]{3,8}`）、扫描禁止依赖、扫描 `px` 字面量以外的间距、检查 `prefers-reduced-motion` 覆盖。

---

## 10. 未能确认 / 未验证的事项（明确列出，不猜测）

1. **五个仓库均未运行构建或 dev server**：本机没有 node/npm，且任务禁止擅自安装依赖。因此所有"能跑"的判断基于 `package.json`、产物目录（`dist/`、`public/r/`）的存在，以及脚本的本地试跑（仅 ui-ux-pro-max 的 `search.py` 实际执行通过）。
2. **shadcn / jsrepo / MCP 的在线取件未验证**：只确认了本地 registry JSON 存在且内容完整（magicui 262 个、react-bits 1291 个），没有联网测试 `npx shadcn add`。
3. **magicui 在 Tailwind 4.3 下的实际渲染未验证**：其组件依赖 `cn()`、CSS 变量主题与 `tw-animate-css`，未确认在非 Next 的 Vite 环境中是否零改动可用（预期需小幅适配）。
4. **`react-bits/public/rbp`（102M）的用途未逐项核对**：目录未展开，内容性质（疑似 Pro 预览素材）属推断。
5. **既有 SWG 需求文档 / 代码库未在工作区找到**：`find` 无命中。若存在但放在别处，本报告的产品相关判断需重新对齐。
6. **性能数字（内存、启动、包体）为行业经验区间，非本机实测**：本机没有 SWG 工程可测。若需要硬数据，P2 阶段应做一个"空壳 WebView2 + 一个 3000 行表格"的基准测试。
7. **`ui-ux-pro-max` 的 194 套配色未全量比对**：只抽检到 `Developer Tool / IDE` 这一套高度接近需求，**未确认是否存在更贴合"深蓝灰 + 蓝强调"的现成配色**。建议 P1 阶段做一次全量检索再定稿。
8. **五仓的 `.git` 历史未审计**：体积归因只统计到目录层级，没有逐条看历史里的对象构成。
9. **`roughViz` 的 `Network`/`Force` 两个类未读源码**：只确认文件存在（未出现在 README 表格中）。
10. **本机 WebView2 Runtime 158.0.4370.45 的兼容性未验证**：只确认版本号，未测试 `CoreWebView2` 的 API 可用面。

---

## 11. 附：本次实测证据摘录

**目录体积**

```text
29M  magicui/            542M motion/            820M react-bits/
14M  roughViz/           31M  ui-ux-pro-max-skill/
```

**motion 分层**

```text
271M .yarn    256M .git    6.8M packages    6.3M dev    1.6M plans
```

**react-bits 分层**

```text
339M .git   444M public（assets 301M, rbp 102M, r 26M, og 14M）   38M src
```

**react-bits 组件计数**

```text
Animations 39 | Backgrounds 67 | Components 48 | Micro 35 | TextAnimations 33  → 222
```

**react-bits import 普查**

```text
react 222 | @hugeicons 54 | gsap 30 | motion 28 | ogl 10 | three 8 | vgpu 2 | matter-js 2
```

**magicui**

```text
registry-ui.ts: 79 个组件 | registry-examples.ts: 177 个示例 | public/r/*.json: 262 个
81 个 tsx 中 38 个引 motion，35 个用 motion/react
```

**ui-ux-pro-max 数据规模**

```text
styles 89 | colors 194 | products 194 | typography 74 | ux-guidelines 141
charts 25 | icons 105 | motion 20 | stacks 23（含 wpf 56 条 / winui 59 条）
```

**ui-ux-pro-max 试跑（成功）**

```bash
$ py src/ui-ux-pro-max/scripts/search.py "desktop dashboard dark professional" --domain style -n 3
→ data-dense-dashboard: --grid-gap: 8px; --card-padding: 12px; --font-size-small: 12px;
  --table-row-height: 36px; --sidebar-width: 240px; --header-height: 56px

$ py src/ui-ux-pro-max/scripts/search.py "dark slate blue accent developer tool desktop" --domain color -n 2
→ Developer Tool / IDE: bg #0F172A | card #1B2336 | muted #272F42 | border #475569
  | fg #F8FAFC | muted-fg #94A3B8 | accent #22C55E（需改蓝）

$ py src/ui-ux-pro-max/scripts/search.py "desktop mod manager utility app" --domain product -n 2
→ 0 results（明确提示 no database match，不当作空值）
```

**环境**

```text
dotnet 9.0.320 | WebView2 Runtime 158.0.4370.45 | py 3.14.6
node/npm/pnpm/yarn/bun: 不存在
```

---

## 12. 一句话总结

这五个仓库里，**一个是脑子（ui-ux-pro-max），三个是手（react-bits / magicui / motion），一个是花边（roughViz）**；手只能长在 Web 上。所以真正要你拍板的不是"用不用这些资源"，而是"SWG 要不要接受 Web 渲染这套代价换视觉效果"。我的建议是接受，但先把 P2 的三张静态原型做出来给你看——**质感对不对，看一眼就知道，不用写一行 C#。**
