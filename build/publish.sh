#!/usr/bin/env bash
# 自包含 x64 单文件发布。用法：./build/publish.sh [输出目录]
set -euo pipefail
cd "$(dirname "$0")/.."
out="${1:-artifacts/publish/win-x64}"
dotnet publish src/Swg.App/Swg.App.csproj \
  -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none \
  -p:PublishReadyToRun=false \
  -o "$out"
# 单文件运行时要把原生库解到临时目录；在 %TEMP% 不可写的机器上需显式指定可写目录。
echo "发布完成：$out"
