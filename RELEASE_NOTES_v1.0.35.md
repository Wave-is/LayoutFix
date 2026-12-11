# LayoutFix 1.0.35

- Reduced the pre-injection settle delay in automatic correction from 250 ms to 35 ms and batched backspace, replacement, and trigger injection into a single ordered `SendInput` call so normal continuous typing does not cancel valid corrections.
- Batched UI Automation target safety probes into a single `CacheRequest` round-trip to cut latency and prevent accessibility probe timeouts in Chromium, WebView2, and Qt editors.
- Enabled transient focus retries for embedded Chromium/WebView2 controls (such as Tauri hosts) whose focused window class is `Chrome_WidgetWin_1`, and made word-start `AutoDiagnostic` logging respect the logging setting with accurate boundary reasons.

Use LayoutFix_Setup.exe or the in-app update. The installer is unsigned.
