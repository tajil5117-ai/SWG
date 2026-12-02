#!/usr/bin/env bash
# 运行全部测试工程。此环境无法使用 `dotnet test`（MTP 需要命名管道回连，沙箱拒绝），
# 因此直接执行测试可执行文件；任一工程失败即返回非 0。
set -u
export TESTINGPLATFORM_TELEMETRY_OPTOUT=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1
cd "$(dirname "$0")/.." || exit 1
config="${1:-Debug}"
fail=0
for proj in Domain Application Infrastructure; do
  exe="tests/Swg.${proj}.Tests/bin/${config}/net10.0/Swg.${proj}.Tests.exe"
  if [ ! -f "$exe" ]; then
    echo "[MISS] $exe 不存在，先执行 dotnet build"
    fail=1
    continue
  fi
  echo "=== Swg.${proj}.Tests ==="
  "$exe" || fail=1
done
if [ "$fail" -ne 0 ]; then
  echo "测试未全部通过"
  exit 1
fi
echo "全部测试工程通过"
