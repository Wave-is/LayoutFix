<div align="center">
  <img src="assets/logo.png" alt="LayoutFix Logo" width="128" />
  <h1>LayoutFix v1.1.0</h1>
  <p><b>A safety-first Windows keyboard-layout fixer and text translator.</b></p>
  <p>
    <a href="#english">English</a> •
    <a href="#русский">Русский</a> •
    <a href="#українська">Українська</a>
  </p>
</div>

<br>

---

## 🇺🇸 English

# LayoutFix 🛠️

A lightweight, powerful Windows background utility designed to solve common typing annoyances. **LayoutFix** automatically corrects incorrectly typed text when you forget to switch your keyboard layout (say goodbye to retyping `vfibyf` into `машина`!). It also features hotkeys for instant text case conversion and **Offline AI Translation** using local LLMs right inside any window.

### Core Features:
- **Automatic Layout Discovery**: Detects installed Windows keyboard layouts; the order can be changed in Settings.
- **Smart Auto-Correction**: 27 bundled language dictionaries are loaded on demand. If what you typed is a valid word in the *current* layout, LayoutFix will *not* auto-convert it. When RU and UK produce the same visible word, the target layout is selected only with at least a 2× corpus-normalized frequency margin; genuinely shared words remain unchanged. Stable protocol/format/CLI tokens such as `TLS`, `HTTP`, `JSON`, `SSH`, and `npm` remain manual-only even when their wrong-layout spelling collides with a target-language word.
- **Online or Offline Translation**: Translate selected text through the online provider or an optional local Qwen/Qwen2.5 or ALMA model.
  Validated offline targets are EN/RU/FR/ES for Light, EN/RU/UK/FR/ES for Balanced, and EN/RU/UK/DE/FR/ES for ALMA. Guarded offline output preserves standalone numbers, dates, times, percentages, and explicit EN/RU/UK negation. Balanced additionally preserves technical identifiers, nested lists, fenced code, Markdown tables, and link destinations; both senior models prove controlled single-name transliteration, Balanced also passes the multi-identity Olivia/Lucas/Madrid case, and ALMA proves long text and another multi-name identity case. Both senior models pass DE/FR/ES→EN control cases. Targets or combinations that have not passed the quality gate are rejected instead of inserting mixed-language, substituted-name, grammatically known-bad, incomplete, or structurally damaged output; online translation remains available when explicitly enabled.
  The proper-name guard also recognizes conservative `th→т`, `j→дж`, and `x→кс` phonetic equivalents while continuing to reject culturally substituted names; the current Balanced model safely rejects weak Theodore/Jennifer candidates instead of inserting them.
- **Text Manipulation Hotkeys & Quick Action Palette**: Press `Ctrl+Alt+A` to open the Quick Action Palette (Fix Layout, Change Case, Transliterate, Number to Text, Paste Plain Text, Translate, Proofread), or use direct global hotkeys.
- **Smart Caps Lock, Layout Punctuation & Sliding Context**: Automatically fixes accidental Caps Lock (`hELLO` → `Hello`, `gHBDTN` → `Привет`), layout-mapped punctuation (`hj,jn` → `робот`, `[jhjij` → `хорошо`), and RU/UK tie-breaking via a 2-word in-memory context window.
- **Windows 11 UX & Controls**: Modern tray flyout with 1-click active-app mode (`All` / `Manual` / `Off`), quick 15m/1h pause, private session counters, optional floating Caret Language Pill, optional Undo HUD bar, visual hotkey key-caps, live settings search, and an interactive setup wizard.
- **Custom Dictionary, Snippets, Sync & Multi-Provider AI**: Supports multiline custom snippets (`\n`, `{date}`, `{time}`, `{datetime}`, `{clipboard}`), a Translation Glossary, folder/JSON profile sync, isolated offline proofreading (`Light`/`Balanced` Qwen models), and optional DeepL, LibreTranslate, or local OpenAI-compatible (Ollama / LM Studio) endpoints alongside Google Cloud Translation v2.
- **Verified GitHub updates**: LayoutFix checks the latest stable GitHub release in the background, downloads the matching installer or portable package, verifies its SHA-256 digest and version, and prepares it without interrupting your work. Apply it with the small update action in the tray/About page, or let LayoutFix install it on the next launch.

### Safety and privacy

- Automatic correction is disabled by default. When enabled, it remains disabled by default in code editors/IDEs (including Antigravity, VS Code derivatives, Cursor/Windsurf, and JetBrains products), terminals/shells, remote-desktop clients, and known-problematic Adobe processes; manual hotkeys remain available.
- Keyboard-hook callbacks only enqueue work; clipboard, dictionary, network, and model operations run outside the hook.
- The optional local model runs in a separate worker process; cancellation, timeout, or a native model crash cannot take down the keyboard-hook process.
- Before replacing text, LayoutFix re-checks the exact window, focused control, and selected text.
- Online translation is disabled by default and uses the official, billable [Google Cloud Translation Basic v2 API](https://cloud.google.com/translate/docs/reference/rest/v2/translate). It requires the user's own API key, which is kept in Windows Credential Manager rather than `settings.json`; history and diagnostic logging are also disabled by default. Opt-in support logs record timestamps, operation IDs, failure stages/reasons, and limited target metadata (application name/version, window/control class, and supported UI Automation patterns). They never record typed/selected text, window titles, clipboard contents, API keys, custom replacements, or absolute Windows paths.
- During testing, enable **Diagnostic logs for testing** and, if useful, **Show diagnostic popup messages** on the General settings page. The log folder can be changed there to an absolute local, mapped-drive, or UNC path; when that destination is temporarily unavailable, LayoutFix keeps diagnostics in the private `%LOCALAPPDATA%\LayoutFix\Logs` fallback instead of blocking correction. Reproduce the failure, then send `layoutfix.log` (and `layoutfix.log.bak` if present) together with the safe report from About.
- The About page can generate a readable compatibility report for support. It contains runtime metadata and configuration counts, never typed text, clipboard data, paths, API keys, process names, custom replacements, or log contents.
- Chromium provenance metadata and supported complex clipboard values (including bitmap and application streams) are cloned by value and restored byte-for-byte. If any advertised value type cannot be cloned safely, LayoutFix cancels before changing either the text or clipboard.
- Windows blocks input injection into elevated applications from a normal process; run both applications at the same integrity level.

### Installation
1. Go to the [Releases](../../releases) tab.
2. Download `LayoutFix_Setup.exe`.
3. Verify the adjacent `LayoutFix_Setup.exe.sha256` checksum, then install the app. It will silently run in your system tray.

The first updater-enabled release must be installed manually over an older build. After that one-time bootstrap, future stable releases can be downloaded and applied inside LayoutFix.

> **Unsigned installer notice:** the v1.1.0 installer is intentionally distributed without an Authenticode signature, so Windows SmartScreen may show an unknown-publisher warning. Install it only after verifying the checksum. Automatic correction remains disabled by default.

---

## 🇷🇺 Русский

# LayoutFix 🛠️

**LayoutFix** — это умная и быстрая утилита для Windows, которая автоматически исправляет опечатки, когда вы забыли переключить язык (например, `ghbdtn` -> `привет`). Кроме того, программа умеет переводить выделенный текст с помощью **локальных нейросетей без интернета** и менять регистр текста по нажатию одной кнопки!

### Основные возможности:
- **Автоматическое определение раскладок**: Программа считывает установленные раскладки Windows; их порядок можно изменить в настройках.
- **Золотое правило**: 27 языковых словарей загружаются по требованию. Если набранный текст является существующим словом в *текущей* раскладке, программа его не тронет. Если RU и UK дают одинаковое видимое слово, целевая раскладка выбирается только при нормализованном частотном перевесе не менее 2×; действительно общие слова остаются без изменений. Устойчивые названия протоколов, форматов и CLI (`TLS`, `HTTP`, `JSON`, `SSH`, `npm`) остаются доступными для ручной смены раскладки, но автоматически не исправляются при случайном совпадении со словом другого языка.
- **Онлайн- и офлайн-перевод**: Выделите текст и нажмите хоткей. Можно использовать сетевой перевод или скачать локальную модель Qwen/Qwen2.5 либо ALMA; безопасный режим локальной модели по умолчанию работает на CPU.
  Проверенные офлайн-языки назначения: EN/RU/FR/ES для Light, EN/RU/UK/FR/ES для Balanced и EN/RU/UK/DE/FR/ES для ALMA. Guard офлайн-результата точно сохраняет отдельные числа, даты, время, проценты и явное EN/RU/UK-отрицание. Balanced дополнительно сохраняет технические идентификаторы, вложенные списки, fenced code, Markdown-таблицы и адреса ссылок; обе старшие модели подтверждены для контролируемой транслитерации одиночного имени, Balanced также проходит multi-identity кейс Olivia/Lucas/Madrid, а ALMA — длинные тексты и другой кейс с несколькими именами. Обе старшие модели проходят DE/FR/ES→EN. Непроверенные или слабые сочетания отклоняются, а не вставляют смешанный, подменяющий имя, грамматически известный как ошибочный, неполный или структурно повреждённый результат; при явном включении остаётся доступен онлайн-перевод.
  Guard имён также распознаёт консервативные фонетические соответствия `th→т`, `j→дж` и `x→кс`, продолжая отклонять культурную подмену имени; слабые реальные варианты Theodore/Jennifer текущая Balanced-модель безопасно отклоняет, а не вставляет.
- **Хоткеи и палитра быстрых действий**: Нажмите `Ctrl+Alt+A`, чтобы открыть Quick Action Palette (исправление раскладки, регистр, транслитерация, число прописью, вставка без форматирования, перевод, корректура), либо используйте прямые глобальные клавиши.
- **Smart Caps Lock, буквы на пунктуации и контекст 1–2 слов**: Автоисправление случайного Caps Lock (`hELLO` → `Hello`, `gHBDTN` → `Привет`), слов с буквами на клавишах пунктуации (`hj,jn` → `робот`, `[jhjij` → `хорошо`) и разрешение спорных слов RU/UK по короткому окну в памяти.
- **Интерфейс в стиле Windows 11**: Современный Flyout в трее (быстрое переключение режима активного приложения, пауза 15 мин / 1 ч, приватная статистика сессии), опциональный индикатор раскладки у каретки (Caret Pill), мини-панель быстрого отката, key-cap бейджи хоткеев, поиск по настройкам и мастер первого запуска.
- **Словарь, сниппеты, синхронизация и новые AI-провайдеры**: Многострочные сниппеты (`\n`, `{date}`, `{time}`, `{datetime}`, `{clipboard}`), глоссарий перевода, синхронизация профиля через папку или JSON, локальная корректура текста и опциональная поддержка DeepL, LibreTranslate и локальных OpenAI-совместимых моделей (Ollama / LM Studio) в дополнение к Google Cloud Translation v2.
- **Проверенные обновления с GitHub**: LayoutFix в фоне проверяет последний стабильный GitHub-релиз, скачивает подходящий установщик или portable-пакет, сверяет SHA-256 и версию и готовит обновление, не мешая работе. Применить его можно маленькой кнопкой в трее/«О программе» либо автоматически при следующем запуске.

### Безопасность и приватность

- Автоисправление по умолчанию выключено. После включения оно всё равно по умолчанию не работает в редакторах кода/IDE (включая Antigravity, варианты VS Code, Cursor/Windsurf и продукты JetBrains), терминалах/shell, клиентах удалённого рабочего стола и известных проблемных процессах Adobe; ручные хоткеи остаются доступными.
- Keyboard hook только ставит действие в очередь: clipboard, словари, сеть и модель не выполняются внутри callback.
- Локальная модель запускается в отдельном worker-процессе: отмена, таймаут или сбой нативной модели не останавливают горячие клавиши.
- Перед заменой повторно проверяются исходное окно, контрол и точный выделенный текст.
- Онлайн-перевод по умолчанию выключен и использует официальный платный [Google Cloud Translation Basic v2 API](https://cloud.google.com/translate/docs/reference/rest/v2/translate). Нужен собственный API-ключ пользователя; он хранится в Диспетчере учётных данных Windows, а не в `settings.json`. История и диагностические логи также выключены. Включённый support-лог записывает время, идентификаторы операций, этапы и причины ошибок и ограниченные сведения о цели (имя/версия приложения, классы окна/контрола и доступные UI Automation patterns), но никогда не записывает введённый/выделенный текст, заголовки окон, содержимое буфера, API-ключи, свои автозамены или абсолютные Windows-пути.
- Для тестирования включите на вкладке «Основные» параметры «Диагностические логи для тестирования» и при необходимости «Показывать диагностические сообщения». Там же можно указать абсолютный путь к локальной папке, сетевому диску или UNC-ресурсу; если он временно недоступен, LayoutFix продолжит писать диагностику в приватный резерв `%LOCALAPPDATA%\LayoutFix\Logs`, не задерживая исправление текста. После воспроизведения ошибки передайте `layoutfix.log` (и `layoutfix.log.bak`, если он есть) вместе с безопасным отчётом со вкладки «О программе».
- На вкладке «О программе» формируется читаемый отчёт для диагностики совместимости. В нём есть только сведения о среде и счётчики настроек — без введённого текста, буфера обмена, путей, API-ключей, имён процессов, своих автозамен и содержимого логов.
- Метаданные Chromium и поддерживаемые сложные значения буфера (включая bitmap и потоки приложений) клонируются по значению и восстанавливаются побайтно. Если тип хотя бы одного объявленного значения нельзя безопасно клонировать, LayoutFix отменяет операцию до изменения текста или буфера.
- Windows запрещает обычному процессу ввод в приложение, запущенное от администратора; уровни прав должны совпадать.

### Установка
1. Перейдите на вкладку [Releases](../../releases).
2. Скачайте `LayoutFix_Setup.exe`.
3. Сверьте контрольную сумму с файлом `LayoutFix_Setup.exe.sha256`, затем установите программу — она свернется в системный трей и будет работать в фоне.

Первую версию со встроенным обновлятором нужно один раз установить вручную поверх старой. После этого следующие стабильные релизы можно скачивать и применять прямо внутри LayoutFix.

> **Неподписанный установщик:** v1.1.0 намеренно распространяется без подписи Authenticode, поэтому Windows SmartScreen может показать предупреждение о неизвестном издателе. Устанавливайте его только после проверки контрольной суммы. Автоисправление по умолчанию выключено.

---

## 🇺🇦 Українська

# LayoutFix 🛠️

**LayoutFix** — це розумна та потужна утиліта для Windows, яка автоматично виправляє помилки, коли ви забули перемикнути мову (наприклад, `ghbdtn` -> `привіт`). Програма також вміє перекладати виділений текст за допомогою **локальних нейромереж без інтернету** та змінювати регістр тексту гарячими клавішами!

### Основні можливості:
- **Автоматичне визначення розкладок**: Програма зчитує встановлені розкладки Windows; їх порядок можна змінити в налаштуваннях.
- **Золоте правило**: 27 мовних словників завантажуються за потреби. Якщо набраний текст є існуючим словом у *поточній* розкладці, програма його не чіпатиме. Коли RU та UK дають однакове видиме слово, цільова розкладка обирається лише за нормалізованої частотної переваги щонайменше 2×; справді спільні слова залишаються без змін. Сталі назви протоколів, форматів і CLI (`TLS`, `HTTP`, `JSON`, `SSH`, `npm`) можна виправити вручну, але вони не змінюються автоматично за випадкового збігу зі словом іншої мови.
- **Онлайн- та офлайн-переклад**: Виділіть текст і натисніть хоткей. Можна використовувати мережевий переклад або локальні моделі Qwen/Qwen2.5 чи ALMA.
  Перевірені офлайн-мови призначення: EN/RU/FR/ES для Light, EN/RU/UK/FR/ES для Balanced і EN/RU/UK/DE/FR/ES для ALMA. Guard офлайн-результату точно зберігає окремі числа, дати, час, відсотки та явне EN/RU/UK-заперечення. Balanced додатково зберігає технічні ідентифікатори, вкладені списки, fenced code, Markdown-таблиці та адреси посилань; обидві старші моделі підтверджені для контрольованої транслітерації одного імені, Balanced також проходить multi-identity кейс Olivia/Lucas/Madrid, а ALMA — довгі тексти й інший кейс із кількома іменами. Обидві старші моделі проходять DE/FR/ES→EN. Неперевірені або слабкі комбінації відхиляються, а не вставляють змішаний, такий, що підміняє ім'я, граматично відомий як помилковий, неповний чи структурно пошкоджений результат; за явного ввімкнення залишається доступним онлайн-переклад.
  Guard імен також розпізнає консервативні фонетичні відповідності `th→т`, `j→дж` і `x→кс`, водночас відхиляючи культурну підміну імені; слабкі реальні варіанти Theodore/Jennifer поточна Balanced-модель безпечно відхиляє, а не вставляє.
- **Гарячі клавіші та палітра швидких дій**: Натисніть `Ctrl+Alt+A`, щоб відкрити Quick Action Palette (виправлення розкладки, регістр, транслітерація, число прописом, вставка без форматування, переклад, коректура), або користуйтеся прямими гарячими клавішами.
- **Smart Caps Lock, літери на пунктуації та контекст 1–2 слів**: Автовиправлення випадкового Caps Lock (`hELLO` → `Hello`, `gHBDTN` → `Привет`), слів із літерами на клавішах пунктуації (`hj,jn` → `робот`, `[jhjij` → `хорошо`) та вирішення неоднозначності RU/UK за коротким вікном у пам'яті.
- **Сучасний інтерфейс Windows 11**: Компактний Flyout у треї (режим активного застосунку в 1 клік, пауза 15 хв / 1 год, приватні лічильники сесії), опційний індикатор розкладки біля каретки (Caret Pill), мініпанель швидкого скасування, візуальні key-cap бейджі, пошук у налаштуваннях і майстер першого запуску.
- **Словник, сніпети, синхронізація та AI-провайдери**: Багаторядкові сніпети (`\n`, `{date}`, `{time}`, `{datetime}`, `{clipboard}`), глосарій перекладу, синхронізація профілю через папку або JSON, локальна коректура тексту та опційна підтримка DeepL, LibreTranslate і локальних OpenAI-сумісних ендпоїнтів (Ollama / LM Studio) на додачу до Google Cloud Translation v2.
- **Перевірені оновлення з GitHub**: LayoutFix у фоні перевіряє останній стабільний GitHub-реліз, завантажує відповідний інсталятор або portable-пакет, звіряє SHA-256 і версію та готує оновлення без переривання роботи. Застосувати його можна маленькою кнопкою у треї/«Про програму» або автоматично під час наступного запуску.

### Безпека та приватність

- Автовиправлення вимкнене за замовчуванням. Після ввімкнення воно й надалі типово не працює в редакторах коду/IDE (зокрема Antigravity, варіантах VS Code, Cursor/Windsurf і продуктах JetBrains), терміналах/shell, клієнтах віддаленого робочого столу та відомих проблемних процесах Adobe; ручні гарячі клавіші залишаються доступними.
- Перед заміною повторно перевіряються початкове вікно, контрол і точний виділений текст.
- Локальна модель запускається в окремому worker-процесі: скасування, таймаут або збій моделі не зупиняють гарячі клавіші.
- Онлайн-переклад за замовчуванням вимкнений і використовує офіційний платний [Google Cloud Translation Basic v2 API](https://cloud.google.com/translate/docs/reference/rest/v2/translate). Потрібен власний API-ключ користувача; він зберігається у Диспетчері облікових даних Windows, а не в `settings.json`. Історія та діагностичні журнали також вимкнені. Увімкнений support-журнал записує час, ідентифікатори операцій, етапи й причини помилок та обмежені відомості про ціль (назву/версію застосунку, класи вікна/контрола й доступні UI Automation patterns), але ніколи не записує введений/виділений текст, заголовки вікон, вміст буфера, API-ключі, власні автозаміни або абсолютні Windows-шляхи.
- Для тестування ввімкніть на вкладці «Загальні» параметри «Діагностичні журнали для тестування» і за потреби «Показувати діагностичні повідомлення». Там само можна вказати абсолютний шлях до локальної папки, мережевого диска або UNC-ресурсу; якщо він тимчасово недоступний, LayoutFix продовжить записувати діагностику до приватного резерву `%LOCALAPPDATA%\LayoutFix\Logs`, не затримуючи виправлення тексту. Після відтворення помилки передайте `layoutfix.log` (і `layoutfix.log.bak`, якщо він є) разом із безпечним звітом із вкладки «Про програму».
- На вкладці «Про програму» формується читабельний звіт для діагностики сумісності. Він містить лише відомості про середовище та лічильники налаштувань — без введеного тексту, буфера обміну, шляхів, API-ключів, назв процесів, власних автозамін і вмісту журналів.
- Метадані Chromium і підтримувані складні значення буфера (зокрема bitmap та потоки застосунків) клонуються за значенням і відновлюються побайтно. Якщо тип хоча б одного оголошеного значення не можна безпечно клонувати, LayoutFix скасовує операцію до зміни тексту або буфера.

### Встановлення
1. Перейдіть на вкладку [Releases](../../releases).
2. Завантажте `LayoutFix_Setup.exe`.
3. Звірте контрольну суму з файлом `LayoutFix_Setup.exe.sha256`, потім установіть програму — вона згорнеться в системний трей.

Першу версію з вбудованим оновлювачем потрібно один раз встановити вручну поверх старої. Після цього наступні стабільні релізи можна завантажувати й застосовувати безпосередньо в LayoutFix.

> **Непідписаний інсталятор:** v1.1.0 навмисно поширюється без підпису Authenticode, тому Windows SmartScreen може показати попередження про невідомого видавця. Встановлюйте його лише після перевірки контрольної суми. Автовиправлення типово вимкнене.

---

<div align="center">
  <i>Developed with ❤️ by the Wave-is Open Source Team</i><br>
</div>
