# SWG UI 组件规范

> 版本：**v1.2**（2026-12-02）｜上一版：v1.1（v1.2 仅同步 §7.1 主状态禁令）
> 状态：**待评审**
> 配套：《UI 设计规范 **v2.0**》（管"长什么样"）、《技术架构 v1.1》（管"放哪一层"）
> 视觉基准：`SWG/reference/ui-baseline/`（原型代码即本规范的参考实现，落地时以 Tokens/Style 文件为准复制）

---

> 上游：《UI设计规范 v2.0》是 Token 与视觉规则的唯一来源；本文只定义**组件契约与实现方式**，不重复给数值。
> 出现与设计规范不一致时，以设计规范为准并回改本文。

## v1.1 变更摘要

| 变更 | 依据 | 涉及 |
| --- | --- | --- |
| StatusPill 改为「维度 + 值 + 严重度」契约，每行 ≤3 个，严重度仅 5 档 | UI-05、UI-04 | §6.5 |
| 表格状态列由 1 列改为 文件/完整性/保护 三列；订阅与平台进辅助行 | UI-04 | §7.1 |
| 表头统一 11px / 600（原 11.5 / SemiBold） | UI-06 | §7.1 |
| 尺寸表改为引用设计规范 §6.2，删除 `Size.TopBarHeight=52`，标题栏 44、导航项 38 | UI-07、UI-08 | §9 |
| Card 默认无阴影、`Effect.Card` 停用 | UI-10 | §6.1 |
| 动效仅 80/120/180，删除 240；新增"尊重系统动画设置" | UI-09 | §4 |
| 新增无障碍与多副本展示条目 | 设计规范 §9、§15 | §7.1、§14 |
| 补齐 Modal/Toast/ContextMenu/Tabs 的契约占位 | 设计规范 §8.6 | §13 |

## 1. 组件体系分层

| 层 | 名称 | 内容 | 谁可以改 |
| --- | --- | --- | --- |
| L0 | **Token** | 颜色、字体、尺寸、圆角、动效时长（只有变量，无逻辑） | 仅设计负责人 |
| L1 | **Style / Template** | 控件的外观模板与触发器（Button、TextBox、DataGrid…） | 仅 UI 基础设施维护者 |
| L2 | **自建控件** | `StatusPill`、`Sparkline`、`EmptyState`、`SectionHeader`（有行为/绘制逻辑） | 同上 |
| L3 | **组合区块** | 页头、筛选栏、KPI 卡、状态横幅…（由 L0+L1+L2 拼装的 XAML 片段） | 页面开发者可组合，不可改内部样式 |
| L4 | **页面** | Overview / Mods / Scan / …（只做布局与绑定） | 页面开发者 |

**铁律**：越往下越自由，越往上越受限。L4 里出现任何 `<Setter>`、`Color=`、`FontSize=` 字面量即视为违规（例外：布局用的 `Width`/`Height`/`Margin`/`Grid.Row`）。

---

## 2. 命名与文件组织

### 2.1 文件

```
Themes/
├── Tokens.Dark.xaml        # 深色 token（必须与 Light 键名 100% 一致）
├── Tokens.Light.xaml
├── Typography.xaml         # 字体、字号、行高、尺寸、圆角、动效（与主题无关）
├── Controls.Core.xaml      # L1：Button / TextBlock / TextBox / ComboBox / CheckBox / Switch / ScrollBar / ProgressBar / ToolTip
├── Controls.Layout.xaml    # L1+L2：Card / Inset / Divider / Glyph / NavItem / Chip / StatusPill
└── Controls.Data.xaml      # L1：DataGrid 及其子部件
```

加载顺序（`App.xaml` 中 `MergedDictionaries`）：

```
Tokens.Dark（或 Light） → Typography → Controls.Core → Controls.Layout → Controls.Data
```

顺序不能乱：后面的文件会引用前面定义的 token（`StaticResource`）与基础样式（`BasedOn`）。

### 2.2 Key 命名

| 类别 | 规则 | 例 |
| --- | --- | --- |
| Color | `Color.<语义>.<角色>` | `Color.Bg.Surface`、`Color.Text.Secondary` |
| Brush | `Brush.<语义>.<角色>` | `Brush.Bg.Surface`、`Brush.Accent.Default` |
| 字号 | `FontSize.<角色>` | `FontSize.Body`、`FontSize.Caption` |
| 尺寸 | `Size.<用途>` | `Size.NavWidth`、`Size.RowHeight`、`Size.ControlHeight` |
| 圆角 | `Radius.<档位>` | `Radius.Sm/Md/Lg/Xl/Pill` |
| 动效 | `Motion.<速度>` / `Easing.<曲线>` | `Motion.Fast`、`Easing.Standard` |
| 文本样式 | `Text.<角色>` | `Text.PageTitle`、`Text.Secondary` |
| 按钮变体 | `Button.<变体>` | `Button.Primary`、`Button.Ghost` |
| 其他控件 | `<控件>.<变体>` | `Card.Elevated`、`ScrollBarVertical` |

Key 一律 PascalCase + 点分层级；**禁止**出现 `Red`、`Big`、`MyStyle` 这类无语义命名。

### 2.3 主题键名强制一致

`Tokens.Dark.xaml` 与 `Tokens.Light.xaml` 必须逐键对应。新增一个 token = 两个文件同时加。CI 检查方式（P2 接入）：解析两份 XAML 的 key 集合，取差集必须为空。

---

## 3. Token 引用规则：`DynamicResource` 还是 `StaticResource`

| 场景 | 用哪个 | 理由 |
| --- | --- | --- |
| 颜色 / Brush（会随主题变） | **DynamicResource** | 换肤靠替换字典，必须动态解析 |
| 字体、字号、尺寸、圆角、动效时长 | StaticResource | 主题切换不变，静态解析更快 |
| 控件样式（`Style=`） | StaticResource | 同上 |
| 值转换器 | StaticResource | — |

**禁止**：在 L1/L2 的 `ControlTemplate` 里对 Brush 使用 `StaticResource`（换肤后不生效）；在 `Freezable`（如 `DrawingBrush`）内部对动态资源做缓存。

---

## 4. 状态矩阵（所有交互组件必须实现）

| 状态 | 视觉表达 | 实现方式 |
| --- | --- | --- |
| Normal | 基础外观 | 模板默认值 |
| Hover | 叠加 `Brush.Overlay.Hover`（深色 8.6% 白 / 浅色 5%） | 模板内独立 Border 叠层，改 `Opacity` 或 `Background` |
| Pressed | 叠加 `Brush.Overlay.Pressed`（深色 13%） | 同上 |
| Focus | 1px `Brush.Border.Focus` 外框 | `FocusVisualStyle` 自绘，不用系统虚线 |
| Disabled | 前景 `Brush.Text.Disabled`，背景不变，**不降透明度** | `IsEnabled=False` 触发器 |
| Selected | 背景 `Brush.Bg.Active`（列表）/ `Brush.Bg.NavSelected`（导航） | `IsSelected` / `SelectedItem` 触发器 |
| Danger | 前景/边框 `Brush.Danger.Default` | `Button.DangerSoft` 变体 |

**注意**：悬停/按下用"叠层"而不是"换基色"，这样同一套触发器在任何底色上都能工作（原型的 `ButtonBase` 就是这么做的）。

键盘可达：所有可交互元素 `Focusable=True` 且有可见 Focus 框；`Tab` 顺序符合阅读顺序。

---

## 5. L1 基础组件契约

### 5.1 Button

| 变体 | Key | 用途 | 规格 |
| --- | --- | --- | --- |
| 主操作 | `Button.Primary` | 页面唯一主按钮（立即扫描、保护所选） | Accent 底 + `Text.OnAccent`，每屏 ≤1 个 |
| 次操作 | `Button.Secondary`（隐式默认） | 常规操作（导出视图、取消） | `Bg.Surface` + `Border.Default` |
| 幽灵 | `Button.Ghost` | 低权重操作（查看全部） | 无边框，Hover 才出现底色 |
| 危险弱化 | `Button.DangerSoft` | 破坏性操作入口（未来删除/恢复） | `Danger.Subtle` 底 + `Danger.Default` 字，**仍需二次确认** |
| 图标 | `Button.Icon` | 标题栏、行内工具 | 32×32（标题栏 40×30），无文字 |

尺寸：`Size.ControlHeight`=32（默认）、`Size.ControlHeightSm`=28（工具栏/行内）；圆角 `Radius.Md`=6；内边距 `Padding.Control`。

### 5.2 TextBox

- 占位符用 `Tag` 传入（模板内 `TextBlock` 在 `Text=""` 时显示）。
- 高度 32；`Border.Default`，聚焦时 `Border.Focus` + 1px 外发光（不用阴影，用边框双色）。
- 清除按钮：仅搜索框启用（`Button.Icon` + `IconClearFilter` 语义）。

### 5.3 ComboBox

- 下拉面板 `Effect.Popup` 阴影（唯一允许阴影的场景之一，另一个是模态层）。
- `MaxDropDownHeight=320`；项高 30；选中项左侧显示 ✓ 字形。
- 禁止在下拉项里放复杂控件（只允许文字 + 可选图标）。

### 5.4 CheckBox / Switch

- CheckBox：16×16 自绘方框，`Radius.Sm`=4，选中为 Accent 底 + 白勾。
- Switch：38×20 胶囊，`Radius.Pill`；用于"即时生效的设置项"（如主题开关），不作为表单提交项。

### 5.5 ScrollBar

- 宽 10（细），Thumb `Radius.Pill`，颜色 `Brush.Scroll.Thumb`，Hover 变 `ThumbHover`。
- **不显示上下箭头**；轨道透明。
- 表格内滚动条常驻（避免出现/消失导致列宽跳动）。

### 5.6 ProgressBar

- 高 6，`Radius.Pill`，轨道 `Bg.Active`，指示条 `Accent.Default`。
- **必须**绑定 `Mode=OneWay`（`RangeBase.Value` 默认 TwoWay，绑只读属性会运行时崩溃——原型踩过，见《WPF技术验证报告》缺陷 D-02）。

### 5.7 ToolTip

- 背景 `Bg.SurfaceRaised` + `Border.Default` + `Radius.Md` + `Effect.Popup`；字号 `FontSize.Small`。
- 延迟 400ms；表格单元格溢出用 `ToolTip` 而非 `TextTrimming` 单独处理。

---

## 6. L2/L3 容器与结构组件

### 6.1 Card

| 变体 | 用途 | 规格 |
| --- | --- | --- |
| `Card`（默认） | 内容分区 | `Bg.Surface` + 1px `Border.Subtle` + `Radius.Lg`(10) + `Padding.Card`(16 或 20，待冻结)，**无阴影** |
| `Card.Danger` | 危险区（设置页） | `Danger.Subtle` 底 + 1px `Danger.Default` 边 |
| ~~`Card.Elevated`~~ | **v1.1 停用** | `Effect.Card` 不再使用（UI-10）。浮层（下拉/菜单/Toast/对话框）改用 `Effect.Popup`，由 Popup 模板内部使用 |

规则：卡片不嵌套卡片；一张卡片只表达一件事；卡片标题用 `Text.SectionTitle`。
**v1.1 补充**：普通页面卡片、Toast 一律不加阴影；需要层级区分时用背景差 + 1px 边框解决。

### 6.2 Inset / Divider / Glyph

- `Inset`：卡片内的次级区块（`Bg.SurfaceAlt` + `Radius.Md`），用于"代码块/路径展示/日志窗口"。
- `Divider`：1px `Border.Subtle` 横线；区块间距已经够时不要加。
- `Glyph`：图标文本样式，绑定 `Font.Icon`（Segoe Fluent Icons → MDL2 回退）；尺寸 `Size.IconSm`=14 / `Size.Icon`=16。

**图标码点纪律**：只用已验证存在的码点（E80F 首页、E8B7 文件夹、E721 搜索、E72E 锁、E777 恢复、E9D9 图表、E81C 日志、E713 设置、E7BA 警告、E8BB 关闭、E921 最小化、E922 最大化）。新增码点必须在 Win10+Win11 各截一张图确认，禁止凭记忆用码点（原型踩过 `E7B8`/`E7F1` 豆腐块）。

### 6.3 NavItem

- 高 36，左内边距 14，`Radius.Md`；选中：`Bg.NavSelected` + 左侧 3px Accent 竖条 + 文字 `Text.Primary`。
- 徽标：右对齐数字（`Danger.Default` 字，无底），0 时隐藏。
- 图标与文字间距 10。

### 6.4 Chip（筛选胶囊）

- 高 28，`Radius.Pill`，`Border.Default`；选中：`Accent.Subtle` 底 + `Accent.Default` 字 + `Accent.SubtleBorder` 边。
- 文案格式：`<状态> <计数>`（如 `已保护 4,045`），计数用 `Text.Tertiary`。
- 一屏最多 7 个；超出改为下拉筛选。

### 6.5 StatusPill（状态标签）— v1.1 新契约

**结构**：维度由所在列表达；pill 内只放**状态值**。颜色只表达**严重度**，不表达业务含义。

| 严重度 | 底色 | 文字 / 圆点 | 典型值 |
| --- | --- | --- | --- |
| `success` | `Success.Subtle` | `Success.Default`（浅色用 `Success.PillText`） | 完整、已校验、仅独立备份 |
| `warning` | `Warning.Subtle` | `Warning.Default`（浅色用 `Warning.PillText`） | 部分、被改动、未保护、疑似下架 |
| `danger` | `Danger.Subtle` | `Danger.Default`（浅色用 `Danger.PillText`） | 缺失、冲突、失败、已下架 |
| `info` | `Accent.Subtle` | `Accent.PillText`（浅色用 `Accent.Default`） | 硬链接（保护手段说明） |
| `neutral` | `Bg.Active` | `Text.Secondary` | 待验证、未知、未跟踪 |

**规格**：高 22，`Radius.Pill`，左圆点 5px + 文字 11px/600 + 内距 `8,2,8,3`。

**约束**

1. 一个表格行最多 3 个（对应三个状态列），同一列不得出现两个。
2. 不得把业务状态硬编码成颜色类别；新增状态必须先归入上表 5 档之一（映射表见设计规范 §9.2）。
3. pill 不可点击；需要操作时用行内 Ghost 按钮。
4. 浅色主题必须用 `*.PillText` 系列，直接复用 `*.Default` 会导致对比度不足（实测 3.0–4.2）。

**实现注意**：状态映射写在 `Style.Triggers`（`DataTrigger Binding={Binding Severity, RelativeSource={RelativeSource Self}}`），**不能**写在 `ControlTemplate.Triggers` 里绑 `TemplatedParent`——原型验证过后者不触发。

### 6.6 SectionHeader / EmptyState（待实现）

- `SectionHeader`：标题（`Text.SectionTitle`）+ 右侧操作位；高度 32。
- `EmptyState`：居中图标（32px，`Text.Tertiary`）+ 一句说明（`Text.Secondary`）+ 可选主按钮；用于空表格、无异常、无日志。

### 6.7 状态横幅（Banner，待组件化）

- 四型：`info / success / warning / danger`，左图标 + 标题 + 描述 + 可选操作。
- 位置：页面顶部（页头之下），一屏最多 1 条。
- 扫描完成提示、资料库离线提示用它，不用弹窗。

---

## 7. 数据展示组件

### 7.1 DataGrid（关键组件）

| 项 | 规格 |
| --- | --- |
| 行高 | `Size.RowHeight`=36（紧凑 32） |
| 表头 | 高 34，`Bg.Grid.Header`，`Text.Secondary`，**11px / 600**（UI-06） |
| 斑马纹 | `AlternationCount=2`，`Bg.Grid.RowAlt` |
| 悬停 / 选中 | `Bg.Grid.RowHover` / `Bg.Grid.RowSelected` |
| 网格线 | 仅水平 1px `Border.Subtle` |
| 虚拟化 | `EnableRowVirtualization=True` + `VirtualizationMode=Recycling` + `ScrollUnit=Pixel` + `CanContentScroll=True`（缺一不可） |
| 列宽 | 数值列右对齐（`HorizontalAlignment=Stretch` + `TextAlignment=Right`），文本列左对齐，状态列左对齐（三个 pill 需对齐成列） |
| 排序 | 表头点击循环 `None → Asc → Desc`，箭头用 Glyph |
| 展开 | 多副本行用行内展开（`RowDetailsTemplate`），不用新窗口 |

列类型规范：

1. **主标识列**：主文本 13px `Text.Primary` + 次文本 11px `Text.Tertiary`（如 Workshop ID），行高 36 内两行。
2. **数值列**：右对齐，单位与数值之间一个半角空格（`105.7 MB`）。
3. **时间列**：`yyyy-MM-dd`，`Text.Secondary`；精确时间放 ToolTip。
4. **三状态列（v1.1）**：`文件` / `完整性` / `保护` 各一列，均用 `StatusPill`（见 §6.5）；每列独立绑定对应维度，禁止合并成一个"总状态"。
5. **辅助行（v1.1）**：主标识列第二行显示 `订阅 · 平台`（如 `已订阅 · 正常`），11px `Text.Tertiary`；平台为 `未知` 时必须显示"未知"，不得留空。
6. **异常列**：0 用 `Text.Tertiary`，1 用 `Warning.Default`，≥2 用 `Danger.Default`；不显示图标。
7. **操作列**：仅在需要行级操作时出现，`Button.Ghost` 图标按钮，最多 2 个。

**主状态摘要暂缓（UI-12）**：不设"总状态"列、不按主状态排序；等《02》生命周期状态机定稿后另立契约。**不得实现 `OverallStatus` 计算属性，也不得用"综合健康度"参与排序或状态色渲染**（Q-07 决议）。

**行展开契约（v1.1）**：`RowDetailsTemplate` 展示六维完整值 + **每个副本独立状态**（路径、文件/完整性/保护、大小、是否主副本）；展开不改变行高；无副本时显示"仅一个副本"。

### 7.2 Sparkline

- 纯 `DrawingContext` 绘制；高度固定 76；线宽 1.5；面积用 `Brush.Chart.Area`（纵向渐隐）。
- 不画坐标轴、不画网格、不画点；起止值靠上下文案说明。
- 数据点上限 200（超出先降采样）。

### 7.3 KPI 卡

- 结构：标签（12px `Text.Secondary`）→ 数值（28px `Text.Metric`）+ 单位（13px `Text.Tertiary`）→ 辅助行（11px，可含趋势色）。
- 四张一行；等宽；**不放图标**（原型验证：图标易变豆腐块且增加噪音）。
- 趋势色：正向 `Success.Default`，负向 `Danger.Default`，中性 `Text.Tertiary`。

---

## 8. 组合区块（L3，页面开发时直接复用）

| 区块 | 组成 | 用途 |
| --- | --- | --- |
| 页面骨架 | 页头 + 内容区（`Padding.Page`） | 所有页面统一 |
| 页头 | 标题（`Text.PageTitle` 20px）+ 副标题（`Text.Secondary` 12px）+ 右侧操作区 | 每页一个 |
| 筛选栏 | 搜索框 + Chips + 下拉 + 计数摘要 | 表格页 |
| 批量操作栏 | 选中数 + 操作按钮；无选中时隐藏 | 表格页 |
| 状态横幅 | 见 6.7 | 扫描/资料库状态 |
| 空状态 | 见 6.6 | 空表格、无日志 |
| 列表行（活动/异常） | 圆点 + 标题 12.5px + 描述 11px + 右侧时间 | 总览、日志 |

---

## 9. 尺寸与间距（引用设计规范，不重复维护）

所有数值以《UI设计规范 v2.0》§6.2 的尺寸 Token 为准。本文只列组件实现时最常引用的键：

| Token | 值 | 用于组件 |
| --- | --- | --- |
| `Size.TitleBarHeight` | 44 | 标题栏（原 `Size.TopBarHeight=52` 已作废） |
| `Size.PageHeaderHeight` | 64 | 页头区块 |
| `Size.NavWidth` / `NavItemHeight` | 228 / 38 | 导航 |
| `Size.ControlHeight` / `Sm` | 32 / 28 | 按钮、输入、下拉 |
| `Size.RowHeight` / `Compact` / `TableHeader` | 36 / 32 / 34 | 表格 |
| `Size.ScrollBar` | 10 | 滚动条 |
| `Radius.Sm/Md/Lg/Xl/Pill` | 4/6/10/14/999 | 圆角 |
| `Motion.Fast/Base/Slow` | 80/120/180 | 动效（无 240） |

间距刻度固定 `4/8/12/16/20/24/32`；**禁止** 5/7/13/18/22（原型遗留的 18 需在 P1 归一）。
区块之间 16–24，行内元素 8，卡片内边距 16 或 20（待视觉验收冻结）。

---

## 10. 复用规则与禁止清单

### 10.1 何时新建组件

满足任一条件才新建 L2 控件：
1. 需要自定义绘制（`OnRender`/`DrawingContext`）；
2. 需要新的依赖属性并影响模板；
3. 同一视觉结构在 ≥3 处出现且带状态逻辑。

否则用"样式 + 组合"解决。

### 10.2 禁止

1. 页面里写 `Style` / `ControlTemplate`（应上移到 `Themes/`）。
2. 任何位置出现颜色字面量（`#RRGGBB`、`Red`、`White`）——除 `Tokens.*.xaml` 自身。
3. 复制粘贴样式（`BasedOn` 或新建变体代替）。
4. 为单个页面改全局样式。
5. 在 ViewModel 里拼 UI 文案以外的视觉信息（颜色、字号）。
6. 使用 `MessageBox`（用自绘对话框服务）。
7. 使用未在图标表中登记的码点。

---

## 11. 新增组件流程

1. 提需求：写清用途、出现位置（≥2 处）、状态、尺寸。
2. 判断层级：L1 样式 / L2 控件 / L3 组合。
3. 在原型（`reference/ui-baseline`）里先做，跑一遍深浅主题 + 150% DPI 截图。
4. 更新本文档（组件契约表 + 状态矩阵）。
5. 评审通过后搬进产品 `Themes/` 或 `Controls/`。
6. 在《UI 设计规范》附录补一行 Token 对照（如涉及新 token）。

---

## 12. Code Review 检查清单（UI 相关 PR 必过）

- [ ] 没有颜色/字号/圆角字面量（除 token 文件）
- [ ] 颜色用 `DynamicResource`，尺寸用 `StaticResource`
- [ ] 交互元素实现 Hover / Pressed / Focus / Disabled 四态
- [ ] 表格绑定开启了 Recycling 虚拟化
- [ ] 只读属性绑定到 `RangeBase.Value` / `ToggleButton.IsChecked` 时显式 `Mode=OneWay`
- [ ] 深浅两套截图都能看（无硬编码深色假设）
- [ ] 150% DPI 下无错位、无模糊
- [ ] 文案在 `Strings.resx`（P2 起强制）
- [ ] 图标码点在 Win10/Win11 均验证过（且在白名单内）
- [ ] StatusPill 每行 ≤3 且严重度属于 5 档之一
- [ ] 状态信息不是「只有颜色」（颜色 + 文字双编码）
- [ ] 动效尊重 `SystemParameters.ClientAreaAnimation`
- [ ] 没有新增第三方依赖（或已在 ADR 记录）

---

## 13. 已知缺口（尚未做的组件）

| 组件 | 状态 | 计划 |
| --- | --- | --- |
| 模态对话框 / 确认框 | 未有 | P2（含危险操作二次确认、影响面清单） |
| Toast / 轻提示 | 未有 | P2 |
| ContextMenu（右键菜单） | 未有 | P2（表格行操作） |
| Tooltip 富内容（含路径） | 基础版 | P2 |
| Tabs / 分段控件 | 未有 | P3（设置页、统计页） |
| 日期范围选择 | 未有 | P4（统计） |
| 树形/分组列表 | 未有 | P5（资料库视图，若需要） |
| 图表（柱/饼/多系列） | 仅 Sparkline | 按 A-004，需求出现再评估 |
| 拖放放置区 | 未有 | 视需求 |
| 高对比度主题映射 | 未有 | P2（P2 起强制 `SystemColors` 回退） |
| 多副本列表（行内嵌套表格） | 未有 | P2（随行展开一起做） |

## 14. 无障碍与状态表达（v1.1 新增）

1. 每个 StatusPill 必须提供 `AutomationProperties.Name`，格式 `"<维度>：<值>"`（如"完整性：被改动"）。
2. 表格列头提供 `AutomationProperties.Name`，排序状态变化时播报。
3. 焦点环 1px `Border.Focus` + 1px 内留白，不被裁剪；所有交互元素可 Tab 到达。
4. 颜色不得作为唯一信息源；状态必须"颜色 + 文字"双编码（§6.5 已满足，异常列需补数字含义的 Tooltip）。
5. 高对比度模式下强制 `SystemColors`，禁用自定义 Token（P2 落地）。
6. 行展开的 `RowDetails` 可被读屏遍历，不设 `IsOffscreenBehavior=FromClip`。
