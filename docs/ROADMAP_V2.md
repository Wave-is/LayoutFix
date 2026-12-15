# LayoutFix v1.1.0 — Дорожная карта развития (Этапы 1–3 — Выполнено)

Документ фиксирует трёхэтапный план развития LayoutFix до релиза `v1.1.0` с сохранением всех гарантий приватности, безопасности и стабильности из `VISION.md`. Все этапы 1–3 реализованы, покрыты тестами и проверены полным Windows E2E + GitHub CI.

## Базовые инварианты (действуют на всех этапах)
1. **Приватность по умолчанию**: никогда не логировать введённый/выделенный текст, содержимое буфера обмена, заголовки окон, API-ключи, пользовательские правила (`UserExceptions`, `UserAutocorrect`) и пути (в т.ч. `ProfileSyncDirectory`).
2. **Опциональность (opt-in)**: автоконверсия, отправка текста во внешние API, AI/LLM-функции и индикатор каретки остаются управляемыми пользователем без скрытой передачи данных.
3. **Изоляция `LLamaSharp`**: основной процесс `LayoutFix.exe` не должен ссылаться на `LLamaSharp` (проверяется в CI и Release Pipeline).
4. **Неизменность CI-гейтов**:
   - `TreatWarningsAsErrors=true` во всех проектах `.NET 8`.
   - `--settings-clean-close-test` = 0 записей при открытии/закрытии окна настроек без правок.
   - `--settings-snapshot` (все 7 вкладок на `en`, `ru`, `uk`) без наложения контролов.
   - `--startup-lifecycle-test` запускается без модальных окон.
   - Существующие регрессионные тесты (включая `TechnicalPunctuation_DoesNotTriggerDictionaryLayoutGuess`, `Run-AutoCorrectionE2E.ps1`, `Run-BrowserCompatibilityE2E.ps1`).

---

## Этап 1 — Smart Input 2.0 и быстрое управление

### 1.1 Буквы на клавишах пунктуации в автокоррекции
- **Проблема**: русские/украинские буквы `б`, `ю`, `ж`, `э`, `х`, `ъ`, `ё` набираются в английской раскладке как `,`, `.`, `;`, `'`, `[`, `]`, `` ` `` (`hj,jn` → `робот`, `[jhjij` → `хорошо`, `;bpym` → `жизнь`, `c]tcnm` → `съесть`, `` dc` `` → `всё`).
- **Реализация**:
  - `AutoConversionService.IsLayoutMappedPunctuation(...)` буферизует одиночную пунктуацию/символ как часть слова, если она взаимно-однозначно отображается в букву другой активной раскладки.
  - Полное слово проверяется первым (`hj,jn` → `робот`, `[jhjij` → `хорошо`).
  - Если полное слово не найдено в словаре/автозаменах, `TryTrimOuterLayoutPunctuation` отрезает внешнюю нетехническую пунктуацию (`ghbdtn, ` → `привет, `), но блокирует технические конструкции (`foo.bar`, `[code]`, `[ghbdtn]`, `ytn[`).
- **Файлы**: `src/LayoutFix.Infrastructure/Services/AutoConversionService.cs`.

### 1.2 Smart Caps Lock
- **Задача**: при случайно включённом Caps Lock автоматически исправлять инвертированный регистр (`пРИВЕТ` → `Привет`, `hELLO` → `Hello`, а также в сочетании с неверной раскладкой `gHBDTN` → `Привет`) и отключать Caps Lock.
- **Реализация**:
  - Новая настройка `AppSettings.SmartCapsLockEnabled` (включена по умолчанию, работает только при активном `AutoConversionEnabled` и физически включённом Caps Lock).
  - Методы `IInputInjector.IsCapsLockOn()` и `TurnOffCapsLockAsync()` в `InputInjector`.
  - Сохранение кандидата в `AutoCorrectionMemory` для отката по `Undo` (`Ctrl+Shift+Backspace`).
- **Файлы**: `AppSettings.cs`, `IInputInjector.cs`, `InputInjector.cs`, `AutoConversionService.cs`.

### 1.3 Контекст последних 1–2 слов (in-memory)
- **Задача**: при неоднозначности `ru` vs `uk` на одном и том же вводе разрешать конфликт по недавнему языку ввода в этом же окне (до 2 языков, TTL 60 с, сброс при смене окна или клике мыши, без сохранения на диск и без логирования).
- **Реализация**:
  - Перегрузка `IDictionaryAnalyzer.TryGetCorrection(..., recentContextLanguages, out suggestion)` и `IsKnownWord(word, layoutCode)`.
  - `AutoConversionService` фиксирует язык подтверждённых автозамен и известных словарных слов (длиной ≥ 3) в текущем окне.
- **Файлы**: `IDictionaryAnalyzer.cs`, `DictionaryAnalyzer.cs`, `AutoConversionService.cs`.

### 1.4 Быстрое управление для активного приложения в трее и память раскладки
- **Задача**:
  - Подменю в трее для последнего активного внешнего приложения (`Все действия разрешены` / `Только вручную` / `Отключено в этом приложении`).
  - Опциональное запоминание раскладки для каждого приложения (`AppSettings.RememberLayoutPerApp`, выкл. по умолчанию).
- **Реализация**:
  - `AppExclusionPolicy` (`AllAllowed`, `ManualOnly`, `Disabled`) и фильтр системных/собственных процессов.
  - `PerAppLayoutService` с ограниченным по памяти словарём (до 128 процессов).
  - Интеграция в `TrayManager` (таймер опроса и `ContextMenuStrip.Opening`).
- **Файлы**: `AppExclusionPolicy.cs`, `PerAppLayoutService.cs`, `TrayManager.cs`, `AppHost.cs`.

### 1.5 Синхронизация профиля через папку и Экспорт/Импорт JSON
- **Задача**: перенос `UserExceptions`, `UserAutocorrect`, хоткеев, исключений и языковых предпочтений между ПК через выбранную пользователем папку (OneDrive / Google Drive / сетевая шара) или JSON-файл без облачного аккаунта и без утечки API-ключей, истории и путей логов.
- **Реализация**:
  - DTO `ProfileSyncPayload` и `ProfileSyncService` (атомарная запись, union-merge списков исключений/автозамен без потери записей).
  - UI в `SettingsForm` (вкладка Dictionary) и локализация EN/RU/UK.
- **Файлы**: `ProfileSyncPayload.cs`, `ProfileSyncService.cs`, `SettingsService.cs`, `SettingsForm.cs`, `DiagnosticsReportBuilder.cs`, `locales/{en,ru,uk}.json`.

---

## Этап 2 — Современный UX для Windows 11

### 2.1 Плавающий индикатор раскладки у каретки ("Caret Pill")
- **Цель**: ненавязчивый индикатор (`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT`) рядом с текстовым курсором на 0.8–1.2 с при смене раскладки или окна (через UIA/Win32 `GetGUIThreadInfo`), отключаемый в настройках и автоматически подавляемый в headless/smoke-тестах.

### 2.2 Современный Tray Flyout и тема Windows 11
- **Цель**:
  - Левый клик по иконке трея открывает компактный современный Flyout (текущее приложение + переключатель режима, автокоррекция, пауза на 15 мин / 1 ч, приватные счётчики за сессию без текста, быстрый запуск переводчика, статус обновлений); правый клик сохраняет классическое контекстное меню.
  - В `SettingsForm`: Windows 11 Mica/Backdrop (`DwmSetWindowAttribute`), поиск по настройкам, визуальные key-cap бейджи хоткеев (с сохранением всех 7 вкладок и `--settings-snapshot`).

### 2.3 Мастер первого запуска и мини-HUD отмены автоисправления
- **Цель**:
  - Интерактивный Onboarding Wizard для новых профилей с «песочницей» (`ghbdtn` + Scroll Lock), строго подавляемый на существующих профилях и во всех тестовых запусках (`--smoke-test`, `--startup-lifecycle-test`).
  - Опциональный неблокирующий mini-HUD для мгновенной отмены автозамены / добавления слова в исключения в 1 клик.

---

## Этап 3 — Инструментарий продвинутого пользователя, AI и релиз `v1.1.0`

### 3.1 Палитра быстрых действий (Quick Action Palette)
- **Цель**: единый хоткей открывает компактное меню действий над выделенным текстом (`FixLayout`, `ChangeCase`, `Transliterate`, `PastePlain`, `NumberToText`, `Translate`, `Proofread`).

### 3.2 Многострочные сниппеты / Text Expander
- **Цель**: расширение пользовательских шаблонов с подстановкой `{date}`, `{time}`, `{clipboard}` с жёсткими ограничениями на длину, без рекурсивного срабатывания и с защитой буфера обмена.

### 3.3 Расширение перевода и AI (глоссарий, proofread, провайдеры)
- **Цель**:
  - Пользовательский глоссарий для стабильного перевода терминов (`TranslationCoordinator`).
  - Локальный режим корректуры/переформулирования (`Proofread`) внутри изолированного `LayoutFix.TranslationWorker` + `OfflineTranslationProtocol`.
  - Опциональная поддержка локальных OpenAI-совместимых endpoint'ов (Ollama / LM Studio) и дополнительного онлайн-провайдера (LibreTranslate / DeepL) с сохранением opt-in и текущей интеграции Google Translate v2.

### 3.4 Релиз `v1.1.0`
- Обновление версий (`Directory.Build.props`, `README.md`, `installer.iss`), подготовка `RELEASE_NOTES_v1.1.0.md`.
- Полное прохождение GitHub CI (unit/integration + весь интерактивный Windows E2E + Browser Compatibility + Offline LLM checks) и публикация релиза `v1.1.0` через `Release Pipeline`.
