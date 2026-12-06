# SWG — Steam Workshop Guardian

本地优先的 Steam 创意工坊模组保护工具：把订过的模组在本地留一份可用的副本，作者删了、下架了、你自己手滑了，都还能装回去。

技术栈：C# / .NET 10 / WPF / MVVM / SQLite。发布形态是自包含 x64 单文件，目标机不需要装 .NET。

![扫描中心](docs/images/screenshot-scan.png)

## 它做什么

- **扫描**：快速扫描核对文件存在性，完整扫描重算 SHA-256 做完整性校验；发现变化只提示，不擅自改动模组文件。
- **硬链接保护**：把模组内容硬链接到 `SWG-Protection` 目录，几乎不占额外空间。硬链接与原文件同 inode，**不构成独立备份**，界面上会明确标注。
- **独立备份**：作者下架（双证据 + 间隔规则确认）后，复制一份带 SHA-256 清单的独立副本。
- **恢复**：六步向导，逐文件校验后落盘，覆盖前自动留 `.swg-bak-*`，校验失败的坏样本改名 `.swg-bad-*` 留证。
- **恢复后重建保护**：恢复成功 + 校验通过 + 仍符合保护条件 + 不覆盖旧副本，四个条件同时满足才自动重建；有冲突时开新的版本目录，旧副本一个字节都不动。
- **工坊信息与缩略图**：可联网同步工坊标题，按开关下载预览图做模组缩略图。
- **本地命名**：读不到作者给的名字时，可以自己起名，重扫不会被覆盖。

## 用它

1. 下载 `SWG-Setup-x.y.z.exe`，双击安装（只装当前用户，不弹 UAC）。
2. 第一次启动会自动识别 Steam 库、扫描模组、把数据库升级到最新结构。
3. 你的数据都在 `%LOCALAPPDATA%\SWG`：数据库、日志、缩略图缓存；卸载安装包不会动这里。

首版只在 Windows 11 x64 上验证过。Windows 10 没做专项适配，能跑就算赚到。

## 自己构建

```bash
dotnet build SWG.slnx
./build/test-all.sh                  # Domain / Application / Infrastructure 三套测试
py -3 build/check_layering.py        # 分层与文件操作守卫
py -3 build/check_tokens.py          # 设计 token 一致性

./build/publish.sh dist/publish      # 自包含单文件
ISCC.exe build/installer/swg.iss      # 打安装包（Inno Setup 6）
```

命令行入口：

```bash
SWG.exe --db-check                    # 数据库迁移与自检
SWG.exe --db-backup                   # 数据库快照
SWG.exe --db-restore <快照文件>        # 从快照恢复（先自动留底）
SWG.exe --library-scan                # 扫描资料库
SWG.exe --full-scan                   # 完整扫描（重算哈希）
SWG.exe --catalog-sync 200            # 同步工坊标题
SWG.exe --restore-plan <modId>        # 生成恢复计划
SWG.exe --restore <planId>            # 执行恢复
SWG.exe --diagnose                    # 只读诊断：Steam 根、库状态、各 AppID 模组数
```

反馈“某个游戏一个模组都没识别出来”时，先让对方跑 `SWG.exe --diagnose`，把控制台输出或 `%LOCALAPPDATA%\SWG\probe\diagnose.json` 发回来——里面会写清 Steam 根在哪、每个库在不在线、每个 AppID 各扫到几个模组。

## 目录

| 路径 | 内容 |
| --- | --- |
| `src/Swg.Domain` | 领域模型与规则，不依赖 WPF / SQLite / 磁盘 |
| `src/Swg.Application` | 用例编排、抽象接口 |
| `src/Swg.Infrastructure` | SQLite、文件系统、硬链接、哈希、网络、日志 |
| `src/Swg.Presentation.Wpf` | MVVM 表现层、设计系统资源 |
| `src/Swg.App` | 入口、DI 组合根、单实例、全局异常 |
| `tests/` | Domain / Application / Infrastructure 测试 |
| `build/` | 分层校验、token 校验、发布脚本、安装包脚本 |
| `docs/` | 需求、架构、验证记录，入口 `docs/00-文档索引.md` |

## 边界与设计取舍

- **硬链接 ≠ 独立备份**：同 inode，原地改一处两边一起变；跨卷建不了链，只能走独立备份。
- **不删模组、不删备份**：全项目没有任何删除模组文件或备份副本的代码路径；重建保护遇到冲突就换新目录。
- **失败分开记**：恢复失败、重建失败、备份失败各有各的状态位，不会互相掩盖。
- 完整扫描 16 万个条目约 3.5 分钟，扫描期间窗口可拖动、可切页。

## 文档

- `docs/00-文档索引.md`：全部文档入口
- `docs/01-需求/`：需求说明、规则
- `docs/02-架构/`：架构、技术决策记录（ADR）
- `docs/04-验证/`：各阶段验证记录与实测数据
- `docs/05-计划/开发计划.md`：阶段、验收项

## 作者

tajil5117-ai · <https://github.com/tajil5117-ai>

软件里的「关于」页有同样的信息，断网也看得见。

## 许可

仓库未附开源许可证。代码公开可读，如需复用请先开 issue 说明用途。
