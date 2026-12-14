#!/usr/bin/env bash
# 开发运行入口：编译并启动 Peapod（AwAUI 版）。
# Linux 上需要 scripts/setup-webview-linux.sh 先把 WebKitGTK 装到本地前缀。
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PREFIX="${PREFIX:-/tmp/wk}"
ARCH="$(dpkg --print-architecture 2>/dev/null || echo arm64)"

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH"

# Linux：注入本地 WebKitGTK（缺了就提示先跑 setup 脚本）
if [ "$(uname -s)" = "Linux" ] && [ -d "$PREFIX/patched" ]; then
  export LD_LIBRARY_PATH="$PREFIX/patched:$PREFIX/root/usr/lib/$ARCH${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
  export WEBKIT_DISABLE_SANDBOX=1
fi

cd "$ROOT_DIR"
dotnet build src/Peapod.App -v q --nologo

ARGS=("$@")
# 无显示时自动落到软件渲染（配合 Xvfb 使用）
if [ -z "${DISPLAY:-}" ] && [ -z "${WAYLAND_DISPLAY:-}" ]; then
  echo "未检测到图形会话：请先启动 Xvfb（Xvfb :99 -screen 0 1600x1000x24 &）并设置 DISPLAY=:99" >&2
fi

exec dotnet src/Peapod.App/bin/Debug/net11.0/Peapod.dll "${ARGS[@]}"
