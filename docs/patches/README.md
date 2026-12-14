# 补丁

| 文件 | 状态 | 说明 |
| --- | --- | --- |
| `awaui-win32-origin-normalize.patch` | ✅ 当前仍需要 | Win32 `WebMessageReceived` 的 `sourceOrigin` 规范化；已按 AwAUI v0.2.15 生成并应用到 `vendor/AwAUI` |

旧的 environment 缓存补丁已被上游 AwAUI v0.2.11 #18 取代；移植阶段的应用侧历史补丁也已合并进源码树，不再保留。
