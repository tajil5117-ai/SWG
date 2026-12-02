# SWG — Steam Workshop Guardian

本地优先的 Steam 创意工坊模组保护工具。技术路线：C# / .NET 10 LTS / WPF / MVVM / SQLite（自包含 x64 单包）。

## 当前阶段

**P1 解决方案骨架 + 设计系统落地**（进行中）。业务功能自 P3 起实现，当前各页面为占位。

## 目录

| 路径 | 内容 |
| --- | --- |
| `src/Swg.Domain` | 领域模型与规则，不依赖 WPF / SQLite / 磁盘 |
| `src/Swg.Application` | 用例编排、抽象接口 |
| `src/Swg.Infrastructure` | SQLite、文件系统、硬链接、哈希、日志 |
| `src/Swg.Presentation.Wpf` | MVVM 表现层、设计系统资源 |
| `src/Swg.App` | 入口、DI 组合根、单实例、全局异常 |
| `tests/` | Domain / Application / Infrastructure 测试（集成测试用 `[Trait("Category","Integration")]` 归入 Infrastructure.Tests） |
| `build/` | 分层校验、Token 一致性校验 |
| `docs/` | 正式文档，入口 `docs/00-文档索引.md` |
| `reference/ui-baseline/` | 视觉基准原型，不参与编译 |

## 构建与校验

```bash
dotnet build SWG.sln
dotnet test SWG.sln
python build/check_layering.py
python build/check_tokens.py
```

## 运行

```bash
dotnet run --project src/Swg.App -- --self-check artifacts/p1-shell
dotnet run --project src/Swg.App
```
