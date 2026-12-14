#!/usr/bin/env bash
# 无 root 安装 WebKitGTK，供 Peapod（AwAUI 版）在 Linux 上跑多页 WebView。
#
# 背景（详见 docs/BLOCKERS.md Linux 一节）：
#   A1 本机没有 libwebkit2gtk-4.1，且没有 sudo；
#   A2 WebKitGTK 把子进程目录编译死在 /usr/lib/<triplet>/webkit2gtk-4.1，且不认 WEBKIT_EXEC_PATH。
# 因此这里：下载 .deb 解到本地前缀 → 复制 helper 目录 → 对库做等长路径补丁。
#
# 用法：
#   scripts/setup-webview-linux.sh          # 装到 /tmp/wk
#   PREFIX=$HOME/.local/peapod-webkit scripts/setup-webview-linux.sh
set -euo pipefail

PREFIX="${PREFIX:-/tmp/wk}"
ARCH="$(dpkg --print-architecture 2>/dev/null || echo arm64)"
ROOT="$PREFIX/root"
DEBS="$PREFIX/debs"
PATCHED="$PREFIX/patched"
WKBINS="$PREFIX/wkbins"
LISTS="$PREFIX/apt-lists"

echo "==> 1/5 准备 apt 索引（无需 root）"
mkdir -p "$LISTS/partial" "$PREFIX/cache/archives/partial" "$DEBS"
if [ ! -f "$LISTS/main/binary-$ARCH/Packages" ]; then
  apt-get update \
    -o Dir::State::Lists="$LISTS" \
    -o Dir::Cache="$PREFIX/cache" \
    -o APT::Get::List-Cleanup=0 >/dev/null
fi

echo "==> 2/5 下载 WebKitGTK 及其缺失依赖"
cd "$DEBS"
PKGS=(
  libwebkit2gtk-4.1-0
  libjavascriptcoregtk-4.1-0
  libsoup-3.0-0
  libharfbuzz-icu0
  libhyphen0
  libmanette-0.2-0
)
apt-get download -o Dir::State::Lists="$LISTS" "${PKGS[@]}"

echo "==> 3/5 解包到 $ROOT"
mkdir -p "$ROOT"
for deb in "$DEBS"/*.deb; do
  dpkg-deb -x "$deb" "$ROOT"
done

echo "==> 4/5 复制 WebKit 子进程目录到 $WKBINS"
mkdir -p "$WKBINS"
rm -rf "$WKBINS/webkit2gtk-4.1"
cp -a "$ROOT/usr/lib/$ARCH/webkit2gtk-4.1" "$WKBINS/webkit2gtk-4.1"

echo "==> 5/5 补丁：把编译期路径改成 $WKBINS（等长替换，保持 ELF 长度不变）"
mkdir -p "$PATCHED"
python3 - "$ROOT/usr/lib/$ARCH/libwebkit2gtk-4.1.so.0" "$PATCHED/libwebkit2gtk-4.1.so.0" "$WKBINS" <<'PY'
import sys
src, dst, wkbins = sys.argv[1], sys.argv[2], sys.argv[3]
data = bytearray(open(src, 'rb').read())
orig_len = len(data)
reps = [
    (b'/usr/lib/aarch64-linux-gnu/webkit2gtk-4.1/injected-bundle/',
     wkbins.encode() + b'/webkit2gtk-4.1/injected-bundle/'),
    (b'/usr/lib/aarch64-linux-gnu/webkit2gtk-4.1',
     wkbins.encode() + b'/webkit2gtk-4.1'),
]
for old, new in reps:
    if old not in data:
        print(f"  ! 未找到待替换串，跳过： {old.decode()}")
        continue
    assert len(new) <= len(old), "新路径比原路径长，无法等长替换"
    padded = new + b'\x00' * (len(old) - len(new))
    data = bytearray(bytes(data).replace(old, padded))
assert len(data) == orig_len, "补丁后长度变化，ELF 会被破坏"
open(dst, 'wb').write(bytes(data))
import os
os.chmod(dst, 0o755)
print(f"  ✓ 已写出 {dst}")
PY

cat <<EOF

完成。运行 Peapod（AwAUI 版）需要的环境变量：

  export LD_LIBRARY_PATH=$PATCHED:$ROOT/usr/lib/$ARCH
  export WEBKIT_DISABLE_SANDBOX=1      # 无特权环境下避免 WebKit 自带沙箱出问题

  # 有虚拟显示时：
  Xvfb :99 -screen 0 1600x1000x24 &
  DISPLAY=:99 scripts/run-dev.sh
EOF
