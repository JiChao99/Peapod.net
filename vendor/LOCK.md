# Vendor 版本锁定

Peapod 以源码 ProjectReference 方式引用以下两个框架仓库（`vendor/` 本身被 `.gitignore` 忽略）：

| 目录 | 基线 | 说明 |
| --- | --- | --- |
| `vendor/AwAUI` | `AwAUI/AwAUI` `v0.2.15`（commit `385b100`） | 通过 `git archive upstream/main` 同步；含一个本地补丁：`Win32WebViewBackend` 的 WebMessage origin 规范化（见 `docs/patches/awaui-win32-origin-normalize.patch`） |
| `vendor/AwA.Arc` | `AwA.Arc` commit `fafac23` | 保持原位；本轮未改动 |

## 复现 vendor/AwAUI

```bash
git clone https://github.com/AwAUI/AwAUI.git vendor/AwAUI
cd vendor/AwAUI
git checkout v0.2.15
cd ../..
git apply -p1 docs/patches/awaui-win32-origin-normalize.patch
```

> 说明：`AwAUI` 需要 .NET SDK 11；本地 `run.cmd` 默认使用 `%USERPROFILE%\.dotnet`。
> 每次同步 AwAUI 后都要重新确认 origin 补丁是否仍需要（上游尚未合入时保留）。
