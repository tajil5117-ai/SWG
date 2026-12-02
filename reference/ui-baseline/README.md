# SWG WPF 原型 —— 运行说明

本目录是 SWG 的 **UI 技术验证原型**，不是产品代码。目的是证明「C# + WPF + MVVM + 自建设计系统」能做出商业级桌面观感，并沉淀一套可复用的 Token/控件样式与自动化验证管线。

## 1. 环境要求

| 项 | 版本 |
| --- | --- |
| Windows | 10 1809+ / 11（本机验证：Win11 Build 26300） |
| .NET SDK | 10.0.400+（本机 10.0.404） |
| 目标框架 | `net10.0-windows`（`UseWPF=true`） |
| 第三方 NuGet 依赖 | **无**。原型不引用任何 UI 库、不走网络 |
| Node.js | 不需要 |

## 2. 目录结构

```
swg-wpf-verify/
├── src/Swg.Desktop/
│   ├── App.xaml(.cs)              应用入口；--capture / --bench 两个离线模式
│   ├── Views/                     MainWindow + OverviewView / ModsView / ScanView / PlaceholderView
│   ├── ViewModels/                ShellViewModel / OverviewViewModel / ModsViewModel / ScanViewModel
│   ├── Models/                    ModEntry / ModCopy / ScanIssue / ActivityItem
│   ├── Services/                  MockData（确定性 5000 条）/ ThemeService（换肤）
│   ├── Controls/                  StatusPill / Sparkline / 转换器
│   ├── Infrastructure/            ObservableObject / RelayCommand / ObservableRangeCollection
│   ├── Interop/Dwm.cs             DWM 圆角 + 深色标题栏
│   ├── Diagnostics/               CaptureRunner（截图）/ BenchRunner（性能采样）
│   └── Themes/                    Tokens.Dark / Tokens.Light / Typography / Controls.*.xaml
├── screenshots/                   8 页 × 深/浅，1440×900 @2x（2880×1800）
├── screenshots/dpi150/            同上，150% 缩放（2160×1350）
├── bench/bench-raw.txt            性能采样原始输出
└── probes/Swg.WpfUiProbe/         第三方控件库可行性探针（WPF-UI 4.3.0，仅证明可安装）
```

## 3. 运行

```bash
cd src/Swg.Desktop

dotnet build                                                     # 编译（增量约 1.5s）
dotnet run                                                       # 交互模式：导航 / 换肤 / 筛选 / 扫描
dotnet run -- --capture ../../screenshots --scale 2              # 全页截图，2x 像素
dotnet run -- --capture ../../screenshots/dpi150 --scale 1.5     # 150% DPI 截图
dotnet run -- --bench ../../bench/bench-raw.txt                  # 性能采样（stdout + 文件）
```

`--scale` 是渲染倍率（对应 100%/150%/200% 缩放），窗口逻辑尺寸固定 1440×900。

## 4. 交互速查（交互模式）

| 操作 | 位置 |
| --- | --- |
| 切换页面 | 左侧导航（总览 / 模组管理 / 扫描中心 为真实页面，其余 5 页为占位） |
| 切换深/浅主题 | 标题栏右侧「深色主题」开关，即时生效 |
| 拖动/最大化/关闭窗口 | 自绘标题栏（双击最大化） |
| 表格排序 | 点表头（名称 / 游戏 / 作者 / 大小 / 更新时间 / 副本 / 状态 / 异常） |
| 表格筛选 | 状态 chips（全部/已保护/待验证/被改动/缺失/冲突）、搜索框（名称/作者/WorkshopID/游戏）、「仅多副本」 |
| 多副本展开 | 点「3 份副本」行左端展开箭头 → 行内显示副本明细 |
| 扫描 | 扫描中心「开始扫描」→ 进度推进、阶段切换、异常陆续注入、完成后出横幅；可暂停/重置 |

## 5. 截图与性能管线（给 AI/CI 用）

- 截图模式不弹窗、不抢焦点（窗口定位在屏幕外 −4000,−4000，`ShowActivated=false`），适合无人值守。
- 每次页面切换后**必须等待动画结束**（120ms 淡入），`CaptureRunner` 已内置 `Sleep(200)`；否则会拍到半透明帧（本原型踩过一次）。
- 性能采样输出 12 项指标（数据构建、首帧、虚拟化容器数、筛选/搜索耗时、滚动帧率、换肤耗时、内存），格式 `key=value`，便于 CI 解析与趋势对比。

## 6. 与其他文档的关系

| 文档 | 位置 | 作用 |
| --- | --- | --- |
| UI 设计规范 | `../../docs/03-设计/UI设计规范.md` | 视觉与交互的唯一依据（14 章 + 验收标准） |
| WPF 技术验证报告 | `../../docs/04-验证/WPF技术验证报告.md` | 8 项验证结论、实测数据、风险与路线建议 |
| 测试报告 | `./测试报告.md` | 本原型的用例、结果、缺陷与未测项 |
| UI 资源审查报告 | `../../docs/03-设计/SWG_UI资源审查报告.md` | 五个外部 UI 仓库的审查（上一阶段） |
| UI 组件规范 | `../../docs/03-设计/UI组件规范.md` | 组件契约、样式管理、复用规则 |
| 技术架构 / 技术决策记录 | `../../docs/02-架构/` | 分层、SQLite、文件与 Steam 集成、ADR |

## 7. 已知限制

- 占位页（保护/恢复/统计/日志/设置）只有页头与说明卡，未做内容。
- 最小窗口 1120×680 与导航折叠未实现（窗口有 MinWidth/MinHeight，但折叠逻辑待做）。
- 换肤耗时约 100ms（目标 <50ms），见验证报告 §2.4。
- 未做 Windows 10 实机验证。
- 所有数据均为 `MockData` 确定性生成，不读 Steam、不碰真实模组文件。
