# SWG WPF 技术验证报告

> 验证对象：SWG（Steam Workshop Guardian）UI 技术路线「C# + .NET + WPF + MVVM」
> 验证方式：搭建可运行原型（3 个真实页面 + 全量主题 + 5000 条模拟数据），实测而非推断
> 验证日期：2026-12-02
> 结论：**推荐采用 C# + WPF + MVVM**，附 6 项待办风险（见 §8）

---

## 1. 验证环境（实机）

| 项 | 实测值 |
| --- | --- |
| 操作系统 | Windows 11 家庭版 中文版，Build 26300 |
| 架构 | x64 |
| GPU | NVIDIA GeForce RTX 4060 Laptop + AMD Radeon 780M（双 GPU，另装 ToDesk 虚拟显示器） |
| .NET SDK | **10.0.404**（另存 9.0.320 用于对照） |
| 桌面运行时 | Microsoft.WindowsDesktop.App **10.0.15**（同时存在 9.0.22 / 8.0.28 / 7.0.20） |
| 目标框架 | **`net10.0-windows`**，`UseWPF=true`（先以 net9 验证，复核后统一切到 net10） |
| 运行时内存基线 | 空窗口 WPF 进程约 110–130MB（本机实测，含 JIT 预热后） |
| Node.js / npm | **未安装**（影响 §7 的 Web 栈资源使用方式，不影响 WPF） |

> 注：本文档初稿基于 .NET 9 编写；负责人决定采用 .NET 10 LTS 后，SDK 10.0.404 已安装并完成重定向复核（见 §2.9），全篇数值以 net10 为准。

---

## 2. 验证项逐条结论

### 2.1 .NET 与 WPF 兼容性 —— 通过

- `dotnet new wpf` 直接可用；`dotnet build`（net10.0-windows）首次 3.29s、增量 1.4–1.6s，0 警告 0 错误。
- `dotnet new wpf -f net9.0` 同样可用（早期验证），但**项目已统一为 net10.0，不再使用 net9.0**（决策 A-002）。
- WPF 在 .NET 10 上正常（.NET 10 为当前 LTS，支持至 2028-11-14）；SDK 10.0.404 + WindowsDesktop 10.0.15 已实机装好并通过重定向复核。
- 自绘窗口、自定义 `ControlTemplate`、`DataGrid`、`DrawingContext` 绘制火花线（Sparkline）全部正常，无平台级限制。

### 2.2 控件库适用性 / 许可 / 维护 —— 通过（但本原型刻意不依赖）

- 探针工程实测：`dotnet add package WPF-UI` 成功拉取 **WPF-UI 4.3.0**（MIT，2026 年仍在持续发版），NuGet 网络正常。
- 备选：MaterialDesignInXaml v5.4.0（MIT，2026-10-20 发布）、HandyControl 3.7.0（MIT，2026-09-07）。
- **本原型的决定：不引入任何第三方 UI 库**，全部自建 Token + 模板。理由与收益（实测）：
  1. 视觉完全可控，避免"一眼认出是某个库的主题"，这是"商业软件质感"的主要来源；
  2. 许可与体积零风险（成品不含第三方 UI 程序集）；
  3. 深/浅主题切换只改 2 个资源字典，不需要理解第三方库的主题体系；
  4. 代价：约 12 个控件模板、~1100 行 XAML，一次性成本可控（本次在 1 个工作日内完成）。
- 结论：**控件库不必需**。若后续要加速（例如需要 Ribbon、富文本编辑器、属性网格），可局部引入 WPF-UI 的单个控件，但不得混用其主题。

### 2.3 DataGrid 性能与虚拟化 —— 通过（关键项）

5000 条数据、11 列、双行单元格模板，实测：

| 指标 | 实测 | 目标 | 判定 |
| --- | --- | --- | --- |
| 数据构建（5000 条） | 20.4 ms | — | 良好 |
| 视图模型构造（含 CollectionView） | 19.0 ms | — | 良好 |
| 窗口首帧（含主题解析） | 263.1 ms | < 400 ms | 通过 |
| 模组页首帧 | 278.9 ms | < 400 ms | 通过 |
| 已生成行容器（共 5000 行） | **19** | 远小于总数 | 虚拟化生效 |
| 滚动 2.5s 帧数 / 帧率 | 231–260 帧 / **82.4–90.7 fps**（3 次采样） | ≥ 55 fps | 通过 |
| 滚动中已生成容器 | 21 | 稳定 | 无泄漏 |
| 状态筛选 Refresh（5 次均值 / 最大） | 1.5 ms / 2.7 ms | < 50 ms | 通过 |
| 搜索过滤 Refresh（5 次均值） | 3.6 ms | < 80 ms | 通过 |

关键配置（缺一不可）：

```xml
<DataGrid EnableRowVirtualization="True"
          EnableColumnVirtualization="False"
          VirtualizingPanel.VirtualizationMode="Recycling"
          VirtualizingPanel.ScrollUnit="Pixel"
          ScrollViewer.CanContentScroll="True"
          RowHeight="36" ColumnHeaderHeight="34" AlternationCount="2" />
```

注意：`ScrollUnit=Pixel` 与 `CanContentScroll=True` 必须同时给，否则出现"按行跳"的滚动体验；`Recycling` 必须开，否则滚动 5000 行会持续 new 容器导致 GC 抖动。

### 2.4 深色 / 浅色主题实现 —— 通过（有 1 项性能待优化）

- 方案：两套 `ResourceDictionary`（`Tokens.Dark.xaml` / `Tokens.Light.xaml`），键名完全一致，切换时替换 `Application.Resources.MergedDictionaries[0]`；控件一律 `DynamicResource`。
- 实测切换耗时 **97.3–102.3 ms**（10 次均值，3 次采样，含一次完整布局与渲染）。目标 < 50ms，**未达标**——用户点击切换时会掉 6 帧左右，肉眼可感知但不刺眼。
- 根因：替换字典导致整棵可视化树重新解析 `DynamicResource`（5000 行表格虽只实现 21 行，但样式重算仍遍历全部 `ItemContainerGenerator` 索引）。
- 优化路径（P1，非阻塞）：把 `Tokens.*.xaml` 的 brush 改为可变的 `SolidColorBrush`，切换时只改 `Color` 属性（不换字典），预计降到 10–20ms。本次未做，因为会引入"brush 被冻结/被共享"的新风险，需单独验证。

### 2.5 Windows 10 / 11 兼容性 —— 部分验证

- Windows 11 Build 26300：全部通过（截图见 `screenshots/`）。
- Windows 10 22H2：**未实机验证**（本机无 Win10）。已知差异点需在 Win10 上确认：
  1. 窗口圆角（`DWMWA_WINDOW_CORNER_PREFERENCE` 仅 Win11 生效）→ Win10 为直角，可接受；
  2. `Segoe UI Variable` 字体仅 Win11 自带 → Win10 回退 `Segoe UI`，字宽略变，需检查表格列宽；
  3. `Segoe Fluent Icons` Win11 才有 → Win10 回退 `Segoe MDL2 Assets`，已按 MDL2 子集选码点（§7 图标表），但仍需实机确认；
  4. DWM 深色标题栏属性（20）在 Win10 1809+ 可用，但自绘标题栏已绕过该依赖。
- 判定：**列为交付前必做项**，不构成技术不可行。

### 2.6 DPI 缩放与窗口尺寸 —— 通过

- `app.manifest` 已声明 `PerMonitorV2` + `longPathAware`。
- 实测 150%（窗口 1440×900 → 渲染 2160×1350）：文字、1px 边框、图标、表格分隔线均清晰，无模糊、无双线、无错位（`screenshots/dpi150/` 16 张）。
- 全部布局用 `Grid` + `*`/`Auto`；配合 `UseLayoutRounding` 与 `SnapsToDevicePixels`。
- 100% 与 200% 未单独截图（同一渲染管线，风险低，但验收时需补）。
- 最小窗口 1120×680 与折叠导航：**未实现**（原型固定默认尺寸），列为 P1。

### 2.7 UI 动画与性能 —— 通过（克制方案）

- 已落地：三档时长 Token（80/120/180ms）+ `CubicEase(EaseOut)`；页面切换 `Opacity 0.35→1 / 120ms`；进度条值动画；状态点（"进行中"）唯一循环动画。
- 明确不做：列表 stagger 入场、卡片上浮、图标旋转、粒子背景、渐变标题——与"不做网页后台模板"的定位一致，也避免 `DropShadowEffect` 的软件渲染掉帧。
- 性能注意：`DropShadowEffect` 在 1080p 全屏动画下可掉 20+ fps，本原型仅在弹层静态使用；页面动画只用 `Opacity` 与 `RenderTransform`。

### 2.8 Codex 辅助开发与调试可行性 —— 通过（有明确的使用方式）

- 可运行验证闭环已建立：
  - `dotnet build`（1.3s 增量）→ 立即可测；
  - `--capture <dir> --scale <n>` 离线渲染全部页面 × 深/浅主题为 PNG，无需人工点击；
  - `--bench <file>` 输出 12 项性能指标到 stdout 与文件。
- 这意味着 AI 可以"写代码 → 编译 → 自动截图 → 自己看图 → 改"闭环，**不需要人类当截图工具**。本次 3 个页面 + 全量主题 + 17 处视觉缺陷修复都是在这个闭环里完成的（见 §4）。
- 约束：XAML 的 `DynamicResource` 拼错不会编译报错，只会静默回退到默认样式。必须靠截图目检 + 建议在 CI 加"资源键存在性检查"。
- 另一个真实约束：`TwoWay` 默认绑定（如 `ProgressBar.Value`）绑到只读属性会**运行时抛异常**，编译期无感知。原型踩过一次（见 §4）。

---

### 2.9 .NET 9 → .NET 10 重定向复核 —— 通过

- 安装：`winget install Microsoft.DotNet.SDK.10 --source winget`（`msstore` 源不可用，报 `12029`），装得 SDK **10.0.404**、运行时 **10.0.15**。
- 改动：`Swg.Desktop.csproj` 的 `TargetFramework` 由 `net9.0-windows` 改为 `net10.0-windows`，**其余代码零改动**，`dotnet build` 0 警告 0 错误。
- 复核方式：同一台机器、同一份原型，重跑截图与性能采样，与 net9 结果对照（`reference/ui-baseline/bench/bench-net10.txt`）。

| 指标 | net9 | net10 | 结论 |
| --- | --- | --- | --- |
| 模组页首帧 | 272–279 ms | **263.1 ms** | 略快 |
| 已实现行容器 | 19–21 | 19 | 一致 |
| 状态筛选（5000 行） | 1.0–1.5 ms | **0.5 / 1.1 ms** | 更快 |
| 关键词搜索 | 2.5–3.6 ms | **2.6 ms** | 持平 |
| 滚动帧率 | 82.4–90.7 fps | **90.2 fps**（255 帧 / 2.5s） | 提升 |
| 换肤 | 94.2–102.3 ms | **94.2 ms** | 持平 |
| 内存（WS / private / managed） | 166–177 / 145–155 / 17.2–17.5 MB | **164.9 / 153.6 / 17.2 MB** | 持平 |

- 结论：迁移成本≈改一行 TFM，收益是支持期从"已结束"变成"到 2028-11"，性能持平或略优。**建议后续全部新项目直接 net10.0。**

---

## 3. 与原定 WebView2 路线的对照（结论性判断）

| 维度 | C# + WPF（本次实测） | C# + React + WebView2（评估） |
| --- | --- | --- |
| 视觉上限 | 克制、精确、桌面原生感；阴影/模糊/CSS 级微动效弱 | 上限最高，magicui/motion 级动效可直接用 |
| 5000 行表格 | 90.7 fps，筛选 1.5ms，无第三方依赖 | 需 TanStack Table + 虚拟化，工程复杂度更高，长列表滚动在 WebView2 内约 55–60fps |
| 内存 | 原型 168MB（含 5000 条数据 + 4 页） | 预估 220–320MB（Chromium 多进程） |
| 启动 | 263ms 首帧 | 预估 0.8–1.5s（需等 WebView 初始化 + JS 包） |
| 分发体积 | 单 exe，framework-dependent 约 3–6MB | 前端产物 + WebView2 Runtime 依赖（Win11 自带，Win10 需装） |
| 原生集成 | 直接 P/Invoke、Shell、文件句柄、Volume Shadow Copy | 全部经 postMessage/自定义协议桥接，每条都写两层 |
| AI 迭代 | 编译 + 截图闭环，改动是 XAML 局部 diff | HMR 更快，但构建链（node/pnpm）需先装 |
| 资源适配 | 五仓中 4 个是 Web 组件，**一行都用不上**，只能当设计参考 | 五仓 90% 可直接用 |
| 维护 | 单一语言栈 | 双语言 + 双构建链 + IPC 契约维护 |

**判断依据变了**：上一轮推荐 WebView2 的前提是"要 magicui 级质感"。本次原型证明：**在"深蓝灰 + 蓝强调 + 高密度表格 + 克制动画"的目标形态下，WPF 自建 Token 能做出接近 Copilot 桌面版的观感**，而这类观感恰恰是 WebView2 的过度设计区。同时 SWG 的业务重心是文件系统、哈希、快照、卷影复制——这些在 WPF 里是零成本，在 WebView2 里每一条都要写桥接。

---

## 4. 问题与修复记录（真实踩坑）

| # | 现象 | 根因 | 修法 |
| --- | --- | --- | --- |
| 1 | 启动即崩：`InvalidOperationException: 无法对只读属性 Progress 进行 TwoWay 绑定` | `ProgressBar.Value` 默认 `TwoWay`，绑定到 VM 的只读属性 | `Value="{Binding Progress, Mode=OneWay}"` |
| 2 | 状态胶囊（StatusPill）全部不上色，只有灰底灰字 | `ControlTemplate.Triggers` 里 `DataTrigger` 绑 `TemplatedParent.Kind` 未触发 | 改为 `Style.Triggers` + `RelativeSource=Self`，模板只留 `TemplateBinding` |
| 3 | KPI 卡右上角出现豆腐块 | `E7B8` / `E7F1` 在 Segoe Fluent Icons 中不存在 | 删除装饰性 glyph；导航图标换 `E8B7` |
| 4 | 表格"大小"列右对齐无效 | `DataGridTemplateColumn` 内 `HorizontalAlignment=Right` 被 cell 拉伸覆盖 | 改 `HorizontalAlignment=Stretch` + `TextAlignment=Right` |
| 5 | "待验证"状态无色 | 业务状态映射到未定义的 Kind（`neutral`） | 统一映射到 `info` |
| 6 | 表头排序箭头与列宽拖拽 Thumb 冲突 | 自定义 `GridColumnHeader` 模板层级错误 | 箭头放 `Grid.Column=2`，Thumb 独立列 |

**给后续开发的硬提醒**：
- 任何 `RangeBase`（ProgressBar/Slider/ScrollBar）、`ToggleButton.IsChecked`、`TextBox.Text` 绑定只读属性都必须显式 `Mode=OneWay`。
- 自定义控件的主题化一律用 `Style.Triggers`，不要用 `ControlTemplate.Triggers` 去改宿主属性。
- 图标码点必须先跑一次截图确认，不能凭记忆写。

---

## 5. 原型成果

| 交付 | 位置 |
| --- | --- |
| 可运行原型（3 页真实交互 + 5 页占位） | `swg-wpf-verify/src/Swg.Desktop/` |
| 主题与控件样式（~1100 行 XAML） | `Themes/Tokens.Dark.xaml`、`Tokens.Light.xaml`、`Typography.xaml`、`Controls.Core.xaml`、`Controls.Layout.xaml`、`Controls.Data.xaml` |
| 深/浅截图（8 页 × 2 主题，2880×1800） | `swg-wpf-verify/screenshots/` |
| 150% DPI 截图（8 页 × 2 主题，2160×1350） | `swg-wpf-verify/screenshots/dpi150/` |
| 性能采样原始输出 | `swg-wpf-verify/bench/bench-raw.txt` |

三页均已实现真实交互（非静态图）：导航切换、主题切换、5000 行排序/筛选/搜索/多副本展开、扫描启停与进度推进、异常与活动列表联动。

---

## 6. 五个 UI 资源仓库在 WPF 下的复评

| 仓库 | 许可 | 在 WPF 下的价值 | 使用方式 |
| --- | --- | --- | --- |
| ui-ux-pro-max-skill | MIT | **高**：唯一带 `stacks/wpf.csv`（56 条 WPF 实践）与 80 条设计风格、194 配色、141 条 UX 规则的设计知识库 | 设计阶段查表；`search.py` 可离线用 `py` 跑；不进产品 |
| react-bits | MIT + Commons Clause | **低–中**：222 个 React 组件，纯 Web；只有 Micro 类（Stepper/LineSidebar）与少量交互思路可借鉴 | 只看交互意图，重画为 WPF 控件 |
| magicui | MIT | **低**：landing page 组件（粒子/流星/地球），与"专业工具"定位冲突 | 只有 number-ticker / animated-list / blur-fade 的动效节奏可参考 |
| motion | MIT | **中**：动画时长/缓动/编排的方法论可迁移（已落到本规范 §10） | 参考 API 设计，不引入库 |
| roughViz | MIT | **无**：手绘粗糙风格，三年未更新 | 不使用 |

**结论**：五仓对 WPF 方案的直接代码价值接近 0，设计参考价值集中在 ui-ux-pro-max 与 motion 的方法论。真正落地的是本规范 + 自建主题（这也说明"自建 Token"路线是对的）。

---

## 7. 为什么这次没用上 Node 生态

本机**没有 Node.js/npm/pnpm**。走 WebView2 路线需要先装 Node + pnpm 并引入 ~200 个 npm 包；走 WPF 路线只需要 `dotnet` 一个工具链。这不是决定因素，但确实降低了当前路线的环境门槛与维护面。

---

## 8. 风险与待办（交付前必须处理）

| # | 项 | 影响 | 处理建议 |
| --- | --- | --- | --- |
| 1 | Windows 10 22H2 未实机验证 | 字体/图标/圆角回退差异 | 交付前在 Win10 跑一次全页截图 |
| 2 | 主题切换 97–102ms（目标 <50ms） | 切换掉 6 帧 | 改可变 brush 方案，需单独验证冻结问题 |
| 3 | ~~.NET 9 已停止支持~~ → 已解决 | 长期安全更新 | 已升级 `net10.0-windows`（SDK 10.0.404 实机验证，见 §2.9） |
| 4 | 最小窗口 1120×680 与导航折叠未实现 | 小屏/分屏体验 | P1 补，规范 §11.2 已定交互 |
| 5 | 图表组件未封装 | 统计分析页依赖 | P2 决定用 LiveCharts2 还是自绘（当前 Sparkline 为自绘，效果够用） |
| 6 | 无 UI 自动化测试 | 回归靠人工看图 | 建议把 `--capture` 接入 CI 做像素/结构回归 |
| 7 | 未做高对比度主题 | 无障碍 | 规范附录 B 已列 |

---

## 9. 最终技术路线建议

**采用：C# / .NET（建议 net10.0-windows）+ WPF + MVVM + 自建设计系统**

分层建议：

```
Swg.App            （WPF 宿主：窗口、导航、主题、对话框）
Swg.Presentation   （ViewModel、命令、状态机；无 WPF 引用）
Swg.Domain         （模组、基线、差异、策略；纯 C#）
Swg.Infrastructure （文件系统、哈希、快照、卷影、Steam 库发现、SQLite）
Swg.Tests          （Domain/Infra 单测；UI 用 --capture 做回归）
```

- **不引入第三方 UI 库**（理由见 §2.2）；需要 Ribbon/属性网格等重型控件时再局部评估。
- **图表**：优先自绘（Sparkline 已验证），复杂图表再评估 LiveCharts2。
- **禁止**：主界面 WPF + 某几页 WebView2 的混合态（双主题体系、双桥接、双调试链，维护成本翻倍）。
- 保留 `swg-wpf-verify/` 作为设计系统的活文档：规范条款变更时同步改主题文件并重跑截图，截图即回归基线。

---

## 10. 复现命令

```bash
cd D:/Users/LTJ/Documents/deepseek-harness/软件设计/swg-wpf-verify/src/Swg.Desktop

dotnet build                                  # 编译
dotnet run -- --capture ../../screenshots --scale 2        # 全页截图（100% 逻辑尺寸，2x 像素）
dotnet run -- --capture ../../screenshots/dpi150 --scale 1.5   # 150% DPI 截图
dotnet run -- --bench ../../bench/bench-raw.txt            # 性能采样
dotnet run                                                # 正常启动（交互模式）
```
