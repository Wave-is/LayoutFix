# LayoutFix v1.1.0

Major feature release covering three roadmap stages while preserving LayoutFix's strict privacy, opt-in network/automation defaults, and isolated worker architecture.

## Stage 1 — Smart Input 2.0 & Fast Control
- **Layout-Mapped Punctuation Words**: Automatic correction now handles words whose target letters sit on punctuation keys (for example `hj,jn` -> `робот`, `[jhjij` -> `хорошо`, `;bpym` -> `жизнь`, `c]tcnm` -> `съесть`, `` dc` `` -> `всё`), plus safe trimming of non-technical trailing punctuation (`ghbdtn, ` -> `привет, `) while keeping technical tokens like `foo.bar`, `[code]`, and `ytn[` untouched.
- **Smart Caps Lock**: Detects and fixes accidental inverted casing (`hELLO` -> `Hello`, `пРИВЕТ` -> `Привет`, and combined wrong-layout `gHBDTN` -> `Привет`), turns Caps Lock off, and supports single-hotkey Undo.
- **2-Word Sliding Language Context**: Disambiguates shared RU/UK words using immediate in-memory recent word context in the active window (resets on unknown/technical tokens, Enter/Tab, or mouse click; never written to disk or logs).
- **Fast Per-App Tray Control & Optional Per-App Layout Memory**: Switch the active external application between **All actions allowed**, **Manual only**, and **Disabled** directly from the tray menu or flyout; optionally remember preferred keyboard layouts per application.
- **Folder Profile Sync & JSON Export/Import**: Synchronize user exceptions, custom replacements, translation glossary, hotkeys, exclusions, and layout order across PCs via a chosen local/cloud-synced folder or JSON file without syncing API keys, diagnostic paths, or translation history.

## Stage 2 — Modern Windows 11 UX
- **Windows 11 Tray Flyout & Quick Pause**: Left-clicking the tray icon opens a themed flyout displaying active layout, hook status, 1-click active-app mode switching, 15-minute / 1-hour pause controls, private session counters, quick translator launch, and update actions; right-click preserves the classic menu.
- **Floating Caret Language Pill (Opt-In)**: Lightweight, non-activating click-through pill near the text caret showing the active layout indicator when switching layouts or windows.
- **Quick Auto-Correction Undo HUD (Opt-In)**: Non-activating mini-bar offering 1-click **Undo** or **+ Exception** right after automatic replacement.
- **Modern Settings Refresh & Setup Wizard**: Windows 11 rounded DWM/Mica styling, live settings search filter, key-cap shortcut badges, and an interactive 3-step onboarding wizard with a live test sandbox.

## Stage 3 — Power-User Toolbox & AI Expansion
- **Quick Action Palette (`Ctrl+Alt+A`)**: Floating command palette with live filtering and `1–8` shortcuts to trigger Fix Layout, Change Case, Transliterate, Number to Text, Paste Plain Text (`PastePlain`), Translate, Open Translator, and Proofread.
- **Multiline Snippets & Template Expansion**: Custom replacements now support `\n` newlines as well as `{date}`, `{time}`, `{datetime}`, and `{clipboard}` (lazily read, sanitized, and bounded to 512 chars).
- **Translation Glossary & Multi-Provider Expansion**: Enforce exact term translations via a portable glossary, proofread/fix grammar via the isolated offline Qwen/Qwen2.5 worker (`Ctrl+Alt+R` or Translator window), or explicitly configure DeepL, LibreTranslate, or local OpenAI-compatible endpoints (Ollama / LM Studio) alongside Google Cloud Translation v2.

Use `LayoutFix_Setup.exe` (or `LayoutFix_Portable_win-x64.zip`) and verify its `.sha256` checksum before running. The installer is unsigned.
