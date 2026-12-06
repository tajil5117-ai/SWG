# -*- coding: utf-8 -*-
"""分层与依赖守护（对应《06 技术架构》§10、§20 与《09 AI 开发规则》§4）。

P1 验收要求「违规引用能被拦」，所以这里按"出现即失败"执行：
  * 8 个工程的引用方向
  * Domain 不依赖任何其他层与 IO/UI
  * Presentation 不碰数据库与文件系统
  * 删除/移动/替换类 API 只允许出现在未来的网关里（现在必须 0 处）
  * 不引入第三方 UI 库
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parent.parent
SRC = ROOT / "src"

EXPECTED_PROJECTS = [
    "src/Swg.Domain/Swg.Domain.csproj",
    "src/Swg.Application/Swg.Application.csproj",
    "src/Swg.Infrastructure/Swg.Infrastructure.csproj",
    "src/Swg.Presentation.Wpf/Swg.Presentation.Wpf.csproj",
    "src/Swg.App/Swg.App.csproj",
    "tests/Swg.Domain.Tests/Swg.Domain.Tests.csproj",
    "tests/Swg.Application.Tests/Swg.Application.Tests.csproj",
    "tests/Swg.Infrastructure.Tests/Swg.Infrastructure.Tests.csproj",
]

ALLOWED_REFERENCES = {
    "Swg.Domain": set(),
    "Swg.Application": {"Swg.Domain"},
    "Swg.Infrastructure": {"Swg.Domain", "Swg.Application"},
    "Swg.Presentation.Wpf": {"Swg.Domain", "Swg.Application"},
    "Swg.App": {"Swg.Domain", "Swg.Application", "Swg.Infrastructure", "Swg.Presentation.Wpf"},
    "Swg.Domain.Tests": {"Swg.Domain"},
    "Swg.Application.Tests": {"Swg.Application"},
    "Swg.Infrastructure.Tests": {"Swg.Domain", "Swg.Application", "Swg.Infrastructure"},
}

FORBIDDEN_NAMESPACES = {
    "Swg.Domain": ["System.IO", "System.Windows", "Microsoft.Data.Sqlite"],
    "Swg.Application": ["System.Windows", "Microsoft.Data.Sqlite"],
    "Swg.Infrastructure": ["System.Windows"],
    "Swg.Presentation.Wpf": ["Microsoft.Data.Sqlite", "System.Windows.Forms"],
}

FILE_SYSTEM_APIS_IN_PRESENTATION = [
    r"\bFile\.", r"\bDirectory\.", r"\bFileInfo\b", r"\bDirectoryInfo\b",
    r"\bFileStream\b", r"\bPath\.GetFullPath\b",
]

# 删除 / 移动 / 替换 属于 L2 及以上的破坏性操作，只能经由网关实现。
DESTRUCTIVE_APIS = [
    r"\bFile\.Delete\s*\(", r"\bDirectory\.Delete\s*\(",
    r"\bFile\.Move\s*\(", r"\bFile\.Replace\s*\(",
    r"\bFileInfo\.Delete\s*\(", r"\bDirectoryInfo\.Delete\s*\(",
]
GATEWAY_FILES = {
    "src/Swg.Infrastructure/FileSystem/FileDeleteGateway.cs",
    "src/Swg.Infrastructure/FileSystem/FileReplaceGateway.cs",
    "src/Swg.Infrastructure/FileSystem/FileMoveGateway.cs",
    "src/Swg.Infrastructure/FileSystem/ModCleanupGateway.cs",
}

ALLOWED_PACKAGES = {"Microsoft.Extensions.DependencyInjection", "Microsoft.Data.Sqlite", "xunit.v3"}

problem_prefix = "违规"
problems: list[str] = []


def read(path: Path) -> str:
    return path.read_text(encoding="utf-8", errors="replace")


def check_projects() -> None:
    sln = ROOT / "SWG.slnx"
    if not sln.exists():
        problems.append("缺少 SWG.slnx")
        return
    text = read(sln)
    for project in EXPECTED_PROJECTS:
        if project.replace("/", "\\") not in text and project not in text:
            problems.append(f"解决方案缺少工程：{project}")

    found = sorted(str(p.relative_to(ROOT)).replace("\\", "/") for p in ROOT.glob("**/*.csproj")
                   if "obj" not in p.parts and "bin" not in p.parts
                   and not str(p.relative_to(ROOT)).startswith(("artifacts", "reference")))
    if len(found) != 8:
        problems.append(f"工程总数应为 8，实际 {len(found)}：{found}")


def check_references() -> None:
    for project in EXPECTED_PROJECTS:
        path = ROOT / project
        if not path.exists():
            continue
        name = path.stem
        allowed = ALLOWED_REFERENCES.get(name, set())
        for ref in re.findall(r'ProjectReference\s+Include="([^"]+)"', read(path)):
            target = Path(ref.replace("\\", "/")).stem
            if target not in allowed:
                problems.append(f"{name} 不允许引用 {target}")
        for package in re.findall(r'PackageReference\s+Include="([^"]+)"', read(path)):
            if package not in ALLOWED_PACKAGES:
                problems.append(f"{name} 引入了未批准的包：{package}")


def check_sources() -> None:
    for cs in SRC.rglob("*.cs"):
        if "obj" in cs.parts or "bin" in cs.parts:
            continue
        relative = str(cs.relative_to(ROOT)).replace("\\", "/")
        layer = cs.relative_to(SRC).parts[0]
        text = read(cs)

        for forbidden in FORBIDDEN_NAMESPACES.get(layer, []):
            if re.search(rf"using\s+{re.escape(forbidden)}\s*;", text):
                problems.append(f"{relative} 使用了禁止的命名空间 {forbidden}")

        if layer == "Swg.Presentation.Wpf":
            for pattern in FILE_SYSTEM_APIS_IN_PRESENTATION:
                if re.search(pattern, text):
                    problems.append(f"{relative} 在表现层直接访问文件系统（{pattern}）")

        if relative not in GATEWAY_FILES:
            for pattern in DESTRUCTIVE_APIS:
                if re.search(pattern, text):
                    problems.append(f"{relative} 直接调用了破坏性文件操作（{pattern}），应走网关")

    for xaml in list(SRC.rglob("*.xaml")):
        if "obj" in xaml.parts or "bin" in xaml.parts:
            continue
        if "Themes" in xaml.parts:
            continue
        text = read(xaml)
        for match in re.finditer(r'(?:Background|Foreground|BorderBrush|Fill|Stroke)="(#[0-9A-Fa-f]{3,8})"', text):
            problems.append(f"{xaml.relative_to(ROOT)} 硬编码颜色 {match.group(1)}，应使用主题 token")


def main() -> int:
    check_projects()
    check_references()
    check_sources()

    if problems:
        print(f"{problem_prefix} {len(problems)} 处：")
        for item in problems:
            print(" -", item)
        return 1

    print("分层检查通过：8 工程、引用方向、命名空间、文件操作、依赖包")
    return 0


if __name__ == "__main__":
    sys.exit(main())
