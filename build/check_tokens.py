# -*- coding: utf-8 -*-
"""主题 token 一致性守护（对应《04 UI 设计规范》§7、《05 UI 组件规范》"主题"一节）。

三件事，任一不满足即失败：
  1. Tokens.Dark 与 Tokens.Light 的键集合必须完全一致（差集为空）；
  2. XAML 里 {StaticResource}/{DynamicResource} 引用的键必须真实存在；
  3. 主题字典里不得出现未登记的硬编码颜色。
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")

ROOT = Path(__file__).resolve().parent.parent
THEMES = ROOT / "src/Swg.Presentation.Wpf/Themes"
DARK = THEMES / "Tokens.Dark.xaml"
LIGHT = THEMES / "Tokens.Light.xaml"

KEY = re.compile(r'x:Key="([^"]+)"')
REF = re.compile(r"\{(?:StaticResource|DynamicResource)\s+([A-Za-z0-9_.]+)\s*\}")
HEX = re.compile(r'"#[0-9A-Fa-f]{3,8}"')

problems: list[str] = []


def keys_of(path: Path) -> set[str]:
    return set(KEY.findall(path.read_text(encoding="utf-8")))


def scan_references() -> tuple[dict[str, list[str]], set[str]]:
    """返回 (键 -> 引用位置列表, 全部已定义键)。"""
    refs: dict[str, list[str]] = {}
    defined: set[str] = set()

    files = [p for p in list((ROOT / "src").rglob("*.xaml")) if "obj" not in p.parts and "bin" not in p.parts]
    for path in files:
        text = path.read_text(encoding="utf-8")
        defined |= set(KEY.findall(text))
        relative = str(path.relative_to(ROOT)).replace("\\", "/")
        for index, line in enumerate(text.splitlines(), start=1):
            for name in REF.findall(line):
                refs.setdefault(name, []).append(f"{relative}:{index}")

    return refs, defined


def main() -> int:
    if not DARK.exists() or not LIGHT.exists():
        print("缺少 Tokens.Dark.xaml 或 Tokens.Light.xaml")
        return 1

    dark, light = keys_of(DARK), keys_of(LIGHT)
    for name in sorted(dark - light):
        problems.append(f"深色有、浅色缺：{name}")
    for name in sorted(light - dark):
        problems.append(f"浅色有、深色缺：{name}")

    refs, defined = scan_references()
    for name, places in sorted(refs.items()):
        if name not in defined:
            problems.append(f"引用了不存在的资源键 {name}（{', '.join(places[:3])}）")

    for path in THEMES.glob("*.xaml"):
        if path in (DARK, LIGHT):
            continue
        for index, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
            if HEX.search(line) and "Color" not in line:
                problems.append(f"{path.name}:{index} 出现硬编码颜色，应走 token")

    print(f"token 统计：深色 {len(dark)} 键 / 浅色 {len(light)} 键 / 引用 {len(refs)} 个 / 定义 {len(defined)} 个")
    if problems:
        print(f"问题 {len(problems)} 处：")
        for item in problems:
            print(" -", item)
        return 1

    print("token 检查通过：明暗键集合一致、引用全部可解析、无硬编码颜色")
    return 0


if __name__ == "__main__":
    sys.exit(main())
