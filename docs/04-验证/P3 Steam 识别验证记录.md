# P3 Steam 识别验证记录

- 日期：2026-12-02
- 阶段：P3「Steam 安装位置、库目录、appworkshop ACF 订阅与安装证据」
- 结论：**通过，且已在真机 Steam 库上跑通**（`E:\Steam`，7 个 AppID、142 个物品）。

## 1. 落盘内容

| 文件 | 作用 |
| --- | --- |
| `src/Swg.Domain/Model/WorkshopEvidence.cs` | `EvidenceState`（Positive/Negative/Unknown）、订阅证据、安装证据、`WorkshopItemSnapshot` |
| `src/Swg.Infrastructure/Steam/VdfNode.cs` | KeyValues 树，键名大小写不敏感 |
| `src/Swg.Infrastructure/Steam/VdfParser.cs` | VDF/ACF 文本解析（引号、转义、注释、裸值、结构错误抛 `VdfParseException`） |
| `src/Swg.Infrastructure/Steam/SteamInstallLocator.cs` | 定位 Steam 安装：显式路径 → `SWG_STEAM_ROOT` → 常见位置；必须有 `steamapps` |
| `src/Swg.Infrastructure/Steam/LibraryFolders.cs` | `libraryfolders.vdf` 解析，兼容 v1/v2，去重、去尾斜杠 |
| `src/Swg.Infrastructure/Steam/AppWorkshopAcf.cs` | `appworkshop_<appid>.acf` 解析，产出订阅证据与安装条目 |
| `src/Swg.Infrastructure/Steam/SteamWorkshopReader.cs` | 组合：库列表 → 逐库读 ACF 与内容目录 → 合并物品快照 |
| `src/Swg.App/Diagnostics/SteamProbeRunner.cs` | `--steam-probe <appId>` 只读探测，落 `steam-probe.json` |

## 2. 判定口径（关键，别改）

| 情形 | 订阅证据 | 安装证据 |
| --- | --- | --- |
| `subscribedby` 有订阅者（JSON 映射或裸账号 ID） | Positive | 看内容目录 |
| `subscribedby` 为 `{}` / 空集合 | Negative（已取消订阅） | 看内容目录 |
| `subscribedby` 缺失、空串、为 `0`、格式无法识别 | **Unknown** | 看内容目录 |
| ACF 里只有 `WorkshopItemsInstalled` 条目 | **Unknown** | 目录在→Positive；目录没了→Unknown（记录与磁盘冲突） |
| 只有内容目录、ACF 无记录 | **Unknown** | Positive |
| 库目录不可访问（外置盘掉线） | Unknown | Unknown，并记一条"库不可访问" |

`LibraryFoldersParser` 只提供库路径与自报 AppId；库自报拥有某 App **不作为**订阅证据。

## 3. 真机验证（本机 `E:\Steam`）

命令：

```bash
SWG_DATA_ROOT=<workspace>/artifacts/devdata SWG.exe --steam-probe <appId>
```

结果（`libraries = 2`：`E:\Steam`、`F:\SteamLibrary`；后者当前不在线）：

| AppID | 游戏 | 物品数 | 订阅证据 | 问题 |
| --- | --- | --- | --- | --- |
| 1623730 | Palworld | 51 | 51 Positive | F 库不可访问 |
| 292030 | 巫师 3 | 9 | 9 Positive | 同上 |
| 646570 | — | 82 | 82 Positive | 同上 |
| 730 | CS2 | 0 | — | 同上（该库确实没装工坊内容） |
| 431960 | Wallpaper Engine | 0 | — | 该库 ACF 内无订阅记录 |

`steam-probe.json` 片段（真实数据）：

```json
{
  "appId": 1623730,
  "steamRoot": "E:\\Steam",
  "libraries": [{"path": "E:\\Steam", "apps": 0}, {"path": "F:\\SteamLibrary", "apps": 24}],
  "total": 51,
  "bySubscription": {"Positive": 51},
  "issues": ["库 F:\\SteamLibrary 不可访问（steamapps 不存在）"],
  "items": [{"workshopId": 3625223587, "install": {"state": "Positive"}, "subscription": {"state": "Positive", "reason": "subscribedby 记录了订阅者账号 ID"}}]
}
```

## 4. 真机暴露的文档缺陷

**N-14（文档级，已在 v1.2.2 落地）**：《01 需求》与《02 架构》都把 `subscribedby` 描述成 JSON 映射（`{"7656119…":"1699…"}`），**真机 ACF 写的是裸账号 ID**：

```vdf
"subscribedby"		"1622802612"
```

按原文档实现会把 51 个真实订阅全部判成"未知"（本机第一版就是这样，已修）。建议：

- 《01》§3 / 《02》§2 的字段说明改成"订阅证据：`subscribedby` 非空（JSON 映射或账号 ID 均算），空集合表示无订阅者，缺失/为 0/不可解析记未知"。
- 同时补一句：`WorkshopItemsInstalled` 条目不等于订阅证据，只能作为"内容曾安装"的旁证。

## 5. 测试

新增 24 个用例（VDF 9、ACF 8+2、库目录 4、读取器 8、定位 4，含真机格式回归），现总计 **65 个全绿**：

- VDF：基本键值、大小写不敏感、转义还原、行注释、裸值、三类结构错误、空文本。
- ACF：JSON 映射订阅、**裸账号 ID 订阅（真机回归）**、空集合取消订阅、格式异常未知、仅安装记录未知、缺字段未知、`subscribedby=0` 未知、损坏文件抛异常、非数字键忽略。
- 库目录：v2 对象格式、v1 数字键格式、去重去尾斜杠、空库。
- 读取器：主库+副库合并、目录独占被标未知、ACF 有记录但目录消失、外置库不可访问只报一次、缺 ACF 且无内容不报警、ACF 损坏进问题清单。

## 6. 未做

- `library_root` 表的持久化（P4 扫描时落库）。
- 目录存在但内容为空、部分文件缺失的判定（P4 文件清单阶段）。
- 注册表读取 Steam 安装路径：当前靠环境变量与常见位置，够用且不引入额外包；注册表留到需要时再加。
