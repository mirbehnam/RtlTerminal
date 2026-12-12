<div align="center">
  <img src="RtlTerminal.png" width="112" height="112" alt="Rtl Terminal logo">
  <h1>Rtl Terminal</h1>
  <p>A Windows terminal built for Persian, Arabic and mixed-direction text.</p>
  <p>ترمینال ویندوز برای فارسی، عربی و متن‌های ترکیبی راست‌به‌چپ و چپ‌به‌راست</p>
  <p>طرفية لويندوز تدعم العربية والفارسية والنصوص المختلطة الاتجاه</p>
  <p><a href="#english">English</a> · <a href="#فارسی">فارسی</a> · <a href="#العربية">العربية</a></p>
  <p><strong><a href="https://github.com/mirbehnam/RtlTerminal/releases/latest">Download for Windows · دانلود برای ویندوز · تنزيل لويندوز</a></strong></p>
  <p><a href="https://mirbehnam.github.io/RtlTerminal/">Website</a> · <a href="https://github.com/mirbehnam/RtlTerminal/issues">Report an issue</a> · <a href="LICENSE">GPLv3</a></p>
  <p><a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-button.svg" width="280" height="77" alt="Support Rtl Terminal — help keep development moving forward"></a></p>
  <a href="screenshots/claude-code.png"><img src="screenshots/claude-code.png" width="960" alt="Rtl Terminal running Claude Code with the menu hidden and the tab bar visible, displaying right-to-left Persian and Arabic alongside English"></a>
</div>

## English

**Rtl Terminal** is an open-source terminal emulator for Windows by **behnamapps**. It brings readable Persian and Arabic text to PowerShell, Command Prompt and WSL, with Smart RTL handling mixed text, numbers and punctuation alongside terminal colors and interactive applications.

<p align="center">
  <a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-rtl-terminal.png" width="72" height="72" alt="Support RTL Terminal development"></a>
</p>

> **Help keep RTL Terminal moving forward**
>
> Your support helps me dedicate more time to RTL Terminal, fix bugs, and keep building the features you need. Every contribution makes a difference.
>
> **[Donate to support continued development](https://reymit.ir/mirbehnam?int)**

### AI tools, ready where you work

- **Install a complete skill pack with one click.** Preview the skills and required tools, then choose **Global** or **Current Project**. Existing verified installations are reused. Browse packs for **coding, 3D, game development, research, documents and media** in [Skill Library](docs/skill-library.md).
- **Keep your coding agents close.** Manage **Codex, Claude Code, OpenCode and other supported CLIs**, check updates and launch an installed agent from the AI menu. [AI Agents](docs/ai-agents.md).
- **Spend less time fixing setup.** **AI Setup Doctor** checks your environment and offers supported installs and repairs, including the shared FFmpeg/FFprobe package. [Doctor and tools](docs/shared-downloads-and-tools.md).
- **Browse offline and keep control.** Discover skills and packs with **repository stars and forks**, and **sort by popularity, name or catalog dates** locally. Cached skills remain searchable without a connection. Choose **skill files only** when you want to prepare Blender, Godot or another runtime yourself. Inspect installation details and remove managed copies together.
- **Speak your next prompt.** **Local voice typing** supports Persian, Arabic, English and other model languages. Use **Ctrl+Shift+Alt+H** and send your text through Quick Input. [Voice input](docs/voice-tinyasr.md).

Skills are pinned instructions and files. Agent runtime compatibility and managed Free Local execution are separate from installation. [Capabilities and limits](docs/free-local-mode.md).

### Screenshots

These examples show the actual CLI interfaces. Claude Code and OpenCode use local sample responses. The Codex screenshot shows an unsent draft.

**Codex** · A multiline draft with right-aligned Persian and Arabic and left-aligned English.

<a href="screenshots/codex.png"><img src="screenshots/codex.png" width="960" alt="Codex editing a multiline prompt with right-to-left Persian and Arabic lines, English text and a code path"></a>

**OpenCode** · Persian, Arabic and English in the same response, with colored code and status text.

<a href="screenshots/opencode.png"><img src="screenshots/opencode.png" width="960" alt="OpenCode in Rtl Terminal displaying right-to-left Persian and Arabic alongside English and code"></a>

### Install

Download `RtlTerminal-Setup-…-x64.exe` from the [latest release](https://github.com/mirbehnam/RtlTerminal/releases/latest) and run the installer.

- **Windows:** Windows 10 version 2004 (build 19041) or later, including Windows 11.
- **Architecture:** x64.
- **Runtime:** included in the installer; no separate .NET installation needed.

### Features

- **Skill Library.** Open **AI → Skill Library** to search offline, inspect packs and review [Free and Hybrid profiles](docs/free-local-mode.md). Prepare supported tools separately or explicitly choose standard Global or Current Project deployment across supported agent paths. Each skill has one inventory card and one managed uninstall action. Agent execution is outside the terminal's control and may use paid services. [Guide and screenshots](docs/skill-library.md).
- **AI Agents.** Manage coding CLIs under **AI → Agents**, or use **AI → Launch Agent** to start an installed agent in a suitable terminal. Cached results appear first; discovery stays off the startup path. [Details and supported methods](docs/ai-agents.md).
- **Suggested Tools.** Browse optional tools inside AI Setup Doctor, check them on demand, and review supported installations. FFmpeg and FFprobe share one download with independent verification. [Tools, download infrastructure and limitations](docs/shared-downloads-and-tools.md).
- **Quick Input.** Write multiline text with image/file tokens in a native editor using `Ctrl+Shift+Space`; Insert or Send to the captured pane, with in-memory drafts and safe-paste checks. [Guide](docs/quick-input.md).
- **Voice input.** Use the microphone beside Quick Input to record on your device. Dictation streams audio to the speech engine and shows partial text by default; **Advanced settings** can switch to pause-based segmentation. Every speech model can be downloaded in the app — Persian first, then Arabic, then English, then the rest — with a flag for each language a model supports.
- **Readable mixed text.** Smart RTL displays Persian, Arabic and English together, with word wrapping and ANSI, 256-color and true-color support.
- **Tabs and split panes.** Run PowerShell, Command Prompt and installed WSL distributions; split the active pane, combine tabs, rename them and assign tab colors.
- **Terminal macros.** Record commands and interactive keys, edit steps and replay with pause, resume or single-step controls. Files are encrypted, with optional password protection and sensitive inputs requested at runtime.
- **Directory history.** See the active pane's folder, open it in Explorer and revisit recent locations. The menu shows 20 directories; searchable history holds up to 200 and can be cleared or disabled.
- **Browse for a directory.** Pick any folder with the native Windows picker from **File → Open directory…**, the startup chooser or the directory history window.
- **Proxy Manager.** Inspect Environment, Windows System and WinHTTP settings, Set or Clear a selected scope, optionally include supported developer tools, and restore from ten encrypted configuration snapshots.
- **Personalization.** Preview light and dark themes, choose from six built-in terminal fonts, three optional GitHub font downloads, or your installed fonts, and use English, Persian or Arabic interface text without changing the layout direction.
- **Output and sharing.** Open a local HTML preview of the current page, recent content or retained history, or export the session as UTF-8 text.
- **Desktop integration.** Copy and paste, drop files or images into a pane, open links with Ctrl+click and optionally add “Open in RtlTerminal” to the Windows folder context menu.

### Getting started

Use **+** to open a terminal and its adjacent arrow to choose a profile. Right-click a tab for split and color options; double-click its name to rename it.

Tabs shrink to fit before showing scroll arrows; scrolling does not change the active tab. Closing a window with multiple tabs asks for confirmation.

Open **Edit → Settings** for fonts, themes, history and macro preferences. **Help → LANGUAGE** changes the interface language. The eye button on the toolbar opens the browser preview.

Open **Tools → Proxy Manager** to manage an existing proxy service. Fields stay empty unless settings already exist; enter your own host and port. Its **Help** button provides a short guide. Developer-tool changes are off by default, and a green status indicates configured settings, not a connection test.

Voice input downloads model and CPU runtime files on demand into `%LOCALAPPDATA%\RtlTerminal\Voice`. Paused downloads reuse completed blocks. Recording and transcription run offline after setup. Speech models come from [mirbehnam/tinyasr](https://github.com/mirbehnam/tinyasr), a GPL-3.0-or-later fork pinned to one commit. The ~1 MiB native engine ships with RTL Terminal; each model and the Silero VAD are downloaded on demand and verified with SHA-256. Model cards show a flag for every language the model supports, with Persian, Arabic and English leading the list. **Streaming mode** is the default engine and the selected model's first language (Persian when present) is the default language; **Advanced settings** can switch to pause-based segmentation or Automatic. A transcript merger removes repeated boundary words instead of writing them twice. [Speech model details](docs/voice-tinyasr.md).

Use **Voice input → Advanced settings** to choose the dictation engine (**Streaming mode** or **Segment by pause**), the language mode, and a local model folder containing the model `.tzf.gz` and `silero_vad.onnx.gz`. RTL Terminal verifies them and uses them in place. For offline setup, choose a folder with the matching CPU runtime archives before browsing for the model.

**Ctrl+Shift+Alt+H** toggles recording in the Voice input window or voice typing in the focused terminal pane or editable text field. Recognized text is inserted without pressing Enter. Advanced settings lets you adjust the pause before transcription and the minimum speech level (−37 dB by default) in **Segment by pause** mode; in **Streaming mode** both are automatic.

| Action | Shortcut |
| --- | --- |
| New tab | `Ctrl+Shift+T` |
| Next / previous tab | `Ctrl+Tab` / `Ctrl+Shift+Tab` |
| Split active pane | `Ctrl+Shift+D` |
| Switch panes | `Ctrl+Shift+Left` / `Ctrl+Shift+Right` |
| Close active pane or tab | `Ctrl+Shift+W` |
| Copy selection | `Ctrl+C` / `Ctrl+Shift+C` |
| Paste | `Ctrl+V` / `Ctrl+Shift+V` |
| Open a link | `Ctrl+click` |

With no text selected, `Ctrl+C` interrupts the running command. Pane shortcuts can be disabled in Settings.

### Guides and support

[Fonts](docs/fonts.md) · [Macros](docs/macros.md) · [Directory history](docs/directory-history.md) · [Browse for a directory](docs/browse-directory.md) · [WSL](docs/wsl-behavior.md) · [Interface languages](docs/ui-language.md) · [Proxy Manager and recovery](docs/proxy-manager.md)

For rendering issues, include your Windows version, shell, command, expected result and a screenshot in an [issue](https://github.com/mirbehnam/RtlTerminal/issues). Smart RTL handles automatically wrapped text; application-defined line breaks and full-screen terminal layouts are preserved. Rendering can vary between CLI applications.

## فارسی

**Rtl Terminal** ترمینالی متن‌باز برای ویندوز از **behnamapps** است که خواندن متن فارسی و عربی را در PowerShell، Command Prompt و WSL آسان‌تر می‌کند. قابلیت Smart RTL نمایش متن‌های ترکیبی، اعداد و نشانه‌ها را در کنار رنگ‌ها و برنامه‌های تعاملی ترمینال مدیریت می‌کند.

### نصب

فایل `RtlTerminal-Setup-…-x64.exe` را از [آخرین انتشار](https://github.com/mirbehnam/RtlTerminal/releases/latest) دریافت و اجرا کنید.

- **سیستم‌عامل:** ویندوز ۱۰ نسخهٔ ۲۰۰۴، بیلد ۱۹۰۴۱ یا جدیدتر؛ شامل ویندوز ۱۱.
- **معماری:** x64.
- **پیش‌نیاز:** نصب‌کننده شامل محیط اجرای .NET است و به نصب جداگانهٔ آن نیاز ندارد.

### قابلیت‌ها

- **ورودی سریع:** نوشتن متن چندخطی و پیوست تصویر و فایل با `Ctrl+Shift+Space`، درج یا ارسال به همان پنل، جهت RTL قابل تنظیم و پیش‌نویس مستقل در حافظه. [راهنما](docs/quick-input.md).
- **نمایش خوانای متن ترکیبی:** پشتیبانی از فارسی، عربی و انگلیسی در کنار هم، انتقال کلمات به خط بعد و رنگ‌های ANSI، پالت ۲۵۶‌رنگ و True Color.
- **تب‌ها و پنل‌های مجزا:** اجرای PowerShell، Command Prompt و توزیع‌های نصب‌شدهٔ WSL، تقسیم پنل فعال، ترکیب تب‌ها، تغییر نام و رنگ تب.
- **ماکروهای ترمینال:** ضبط فرمان‌ها و کلیدهای تعاملی، ویرایش مراحل و اجرای مجدد با امکان مکث، ادامه و اجرای گام‌به‌گام. فایل‌ها رمزگذاری می‌شوند و می‌توان برایشان رمز مستقل تعیین کرد یا ورودی‌های حساس را هنگام اجرا پرسید.
- **تاریخچهٔ پوشه‌ها:** نمایش پوشهٔ پنل فعال، بازکردن آن در اکسپلورر و بازگشت به مسیرهای اخیر. منو ۲۰ مسیر و پنجرهٔ جست‌وجو تا ۲۰۰ مسیر را نمایش می‌دهد؛ تاریخچه قابل پاک‌کردن و غیرفعال‌کردن است.
- **انتخاب پوشه:** انتخاب هر پوشه با پنجرهٔ بومی ویندوز از **File → Open directory…**، صفحهٔ شروع یا پنجرهٔ تاریخچهٔ پوشه‌ها.
- **مدیریت پراکسی:** مشاهدهٔ تنظیمات Environment، Windows System و WinHTTP، تنظیم یا پاک‌کردن محدودهٔ انتخابی، پشتیبانی اختیاری از ابزارهای توسعه و بازیابی از ده نسخهٔ پشتیبان رمزگذاری‌شده.
- **شخصی‌سازی محیط:** تم‌های روشن و تیره با پیش‌نمایش، انتخاب از ۶ فونت داخلی و ۳ فونت قابل دانلود از گیت‌هاب یا فونت‌های نصب‌شده و رابط فارسی، انگلیسی یا عربی بدون تغییر جهت چیدمان.
- **ذخیره و نمایش خروجی:** پیش‌نمایش HTML محلی از صفحهٔ فعلی، محتوای اخیر یا کل سابقهٔ نگه‌داری‌شده و ذخیرهٔ جلسه به‌صورت متن UTF-8.
- **هماهنگی با دسکتاپ:** کپی و پیست، کشیدن فایل یا تصویر روی پنل، بازکردن لینک با Ctrl و کلیک و افزودن اختیاری «Open in RtlTerminal» به منوی راست‌کلیک پوشه‌های ویندوز.

### شروع کار

با دکمهٔ **+** یک ترمینال باز کنید و با فلش کنارش محیط موردنظر را انتخاب کنید. گزینه‌های تقسیم و رنگ در راست‌کلیک تب قرار دارند؛ برای تغییر نام، روی نام تب دوبار کلیک کنید.

تب‌ها ابتدا برای جا شدن کوچک می‌شوند و سپس فلش‌های پیمایش ظاهر می‌شوند؛ پیمایش، تب فعال را تغییر نمی‌دهد. بستن پنجره با چند تب نیازمند تأیید است.

تنظیمات فونت، تم، تاریخچه و ماکرو در **Edit → Settings** قرار دارند. زبان رابط از **Help → LANGUAGE** تغییر می‌کند و دکمهٔ چشم در نوار بالا پیش‌نمایش مرورگر را باز می‌کند.

برای مدیریت پراکسی موجود، **Tools → Proxy Manager** را باز کنید. فیلدها خالی‌اند مگر اینکه تنظیماتی از قبل وجود داشته باشد؛ میزبان و پورت خودتان را وارد کنید. دکمهٔ **راهنما** توضیح کوتاهی دارد. تغییر ابزارهای توسعه ابتدا خاموش است و وضعیت سبز فقط ثبت تنظیمات را نشان می‌دهد، نه آزمایش اتصال.

| کار | میان‌بر |
| --- | --- |
| تب جدید | `Ctrl+Shift+T` |
| تب بعدی / قبلی | `Ctrl+Tab` / `Ctrl+Shift+Tab` |
| تقسیم پنل فعال | `Ctrl+Shift+D` |
| جابه‌جایی بین پنل‌ها | `Ctrl+Shift+Left` / `Ctrl+Shift+Right` |
| بستن پنل یا تب فعال | `Ctrl+Shift+W` |
| کپی متن انتخاب‌شده | `Ctrl+C` / `Ctrl+Shift+C` |
| پیست | `Ctrl+V` / `Ctrl+Shift+V` |
| بازکردن لینک | `Ctrl` و کلیک |

اگر متنی انتخاب نشده باشد، `Ctrl+C` فرمان جاری را متوقف می‌کند. میان‌برهای پنل‌ها در تنظیمات قابل غیرفعال‌کردن‌اند.

### راهنما و پشتیبانی

[فونت‌ها](docs/fonts.md) · [ماکروها](docs/macros.md) · [تاریخچهٔ پوشه‌ها](docs/directory-history.md) · [رفتار WSL](docs/wsl-behavior.md) · [زبان رابط](docs/ui-language.md) · [مدیریت پراکسی و بازیابی](docs/proxy-manager.md)

برای گزارش مشکل، نسخهٔ ویندوز، محیط خط فرمان، فرمان اجراشده، نتیجهٔ مورد انتظار و تصویر مشکل را در بخش [Issues](https://github.com/mirbehnam/RtlTerminal/issues) بفرستید. Smart RTL شکست خودکار خطوط را مدیریت می‌کند؛ شکست خط‌های صریح و چیدمان برنامه‌های تمام‌صفحه حفظ می‌شوند. نتیجهٔ نمایش ممکن است بین ابزارهای خط فرمان متفاوت باشد.

## العربية

**Rtl Terminal** هو محاكي طرفية مفتوح المصدر لنظام Windows من **behnamapps**، يساعد على قراءة العربية والفارسية في PowerShell وCommand Prompt وWSL. تتولى ميزة Smart RTL عرض النصوص المختلطة والأرقام وعلامات الترقيم، إلى جانب ألوان الطرفية والتطبيقات التفاعلية.

### التثبيت

نزّل الملف `RtlTerminal-Setup-…-x64.exe` من [أحدث إصدار](https://github.com/mirbehnam/RtlTerminal/releases/latest) وشغّل المثبّت.

- **النظام:** Windows 10 الإصدار 2004، البناء 19041 أو أحدث، بما في ذلك Windows 11.
- **المعمارية:** x64.
- **بيئة التشغيل:** مضمّنة في المثبّت؛ لا حاجة إلى تثبيت .NET بشكل منفصل.

### المميزات

- **الإدخال السريع:** كتابة نص متعدد الأسطر مع مرفقات الصور والملفات عبر `Ctrl+Shift+Space`، وإدراجه أو إرساله إلى الجزء نفسه، مع اتجاه RTL اختياري ومسودة مستقلة في الذاكرة. [الدليل](docs/quick-input.md).
- **نصوص مختلطة واضحة:** العربية والفارسية والإنجليزية مع التفاف الكلمات ودعم ألوان ANSI و256 لوناً والألوان الحقيقية.
- **علامات تبويب وأجزاء مستقلة:** تشغيل PowerShell وCommand Prompt وتوزيعات WSL المثبّتة، مع تقسيم الجزء النشط ودمج العلامات وتغيير أسمائها وألوانها.
- **ماكرو الطرفية:** تسجيل الأوامر والمفاتيح التفاعلية، وتحرير الخطوات وإعادة تشغيلها مع الإيقاف المؤقت والمتابعة والتنفيذ خطوة بخطوة. تُشفّر الملفات مع كلمة مرور اختيارية وإمكانية طلب المدخلات الحساسة أثناء التشغيل.
- **سجل المجلدات:** عرض مجلد الجزء النشط وفتحه في المستكشف والعودة إلى المجلدات الأخيرة. تعرض القائمة 20 موقعاً، وتتيح نافذة البحث الوصول إلى 200 موقع مع مسح السجل أو تعطيله.
- **استعراض مجلد:** اختيار أي مجلد عبر منتقي Windows الأصلي من **File → Open directory…** أو شاشة البدء أو نافذة سجل المجلدات.
- **إدارة الوكيل:** عرض إعدادات Environment وWindows System وWinHTTP، وتعيين النطاق المحدد أو مسحه، مع أدوات تطوير اختيارية واستعادة من عشر لقطات إعدادات مشفرة.
- **التخصيص:** سمات فاتحة وداكنة مع معاينة، وستة خطوط طرفية مضمّنة وثلاثة خطوط اختيارية تُنزّل من GitHub إلى جانب الخطوط المثبّتة، وواجهة عربية أو فارسية أو إنجليزية دون تغيير اتجاه التخطيط.
- **حفظ المخرجات وعرضها:** معاينة HTML محلية للصفحة الحالية أو المحتوى الأخير أو السجل المحتفظ به، وتصدير الجلسة كنص UTF-8.
- **التكامل مع سطح المكتب:** النسخ واللصق وإفلات الملفات والصور على الجزء وفتح الروابط باستخدام Ctrl مع النقر، وإضافة خيار «Open in RtlTerminal» إلى قائمة المجلدات اختيارياً.

### البدء

استخدم زر **+** لفتح طرفية والسهم المجاور لاختيار البيئة. انقر بزر الفأرة الأيمن على علامة التبويب لخيارات التقسيم واللون، أو انقر مرتين على اسمها لإعادة تسميتها.

تتقلص علامات التبويب قبل ظهور أسهم التمرير؛ ولا يغيّر التمرير العلامة النشطة. يتطلب إغلاق نافذة تضم عدة علامات تأكيداً.

توجد إعدادات الخط والسمات والسجل والماكرو في **Edit → Settings**. غيّر لغة الواجهة من **Help → LANGUAGE**، وافتح معاينة المتصفح بزر العين في شريط الأدوات.

افتح **Tools → Proxy Manager** لإدارة خدمة وكيل موجودة. تبقى الحقول فارغة ما لم توجد إعدادات سابقة؛ أدخل المضيف والمنفذ الخاصين بك. يوفر زر **المساعدة** دليلاً مختصراً. تعديل أدوات التطوير معطّل افتراضياً، والحالة الخضراء تعني وجود إعدادات وليس اختبار اتصال.

| الإجراء | الاختصار |
| --- | --- |
| علامة تبويب جديدة | `Ctrl+Shift+T` |
| العلامة التالية / السابقة | `Ctrl+Tab` / `Ctrl+Shift+Tab` |
| تقسيم الجزء النشط | `Ctrl+Shift+D` |
| التنقل بين الأجزاء | `Ctrl+Shift+Left` / `Ctrl+Shift+Right` |
| إغلاق الجزء أو العلامة النشطة | `Ctrl+Shift+W` |
| نسخ النص المحدد | `Ctrl+C` / `Ctrl+Shift+C` |
| اللصق | `Ctrl+V` / `Ctrl+Shift+V` |
| فتح رابط | `Ctrl` مع النقر |

عند عدم تحديد نص، يرسل `Ctrl+C` مقاطعة للأمر الجاري. يمكن تعطيل اختصارات الأجزاء من الإعدادات.

### الأدلة والدعم

[الخطوط](docs/fonts.md) · [الماكرو](docs/macros.md) · [سجل المجلدات](docs/directory-history.md) · [سلوك WSL](docs/wsl-behavior.md) · [لغات الواجهة](docs/ui-language.md) · [إدارة الوكيل والاستعادة](docs/proxy-manager.md)

للإبلاغ عن مشكلة، أرفق إصدار Windows والصدفة والأمر والنتيجة المتوقعة وصورة للمشكلة في [Issues](https://github.com/mirbehnam/RtlTerminal/issues). تتعامل Smart RTL مع التفاف الأسطر التلقائي مع الحفاظ على فواصل الأسطر الصريحة وتخطيط التطبيقات بملء الشاشة. قد تختلف نتائج العرض بين أدوات سطر الأوامر.

---

## Development

Build on Windows with the **.NET 10 SDK**, or open `RtlTerminal.sln` in an IDE that supports .NET 10 and WPF. `global.json` selects a stable .NET 10 SDK. Self-contained releases include the runtime, so users do not need to install .NET separately.

```powershell
git clone https://github.com/mirbehnam/RtlTerminal.git
cd RtlTerminal
dotnet build RtlTerminal.sln -c Release
dotnet run --project src/RtlTerminal/RtlTerminal.csproj
```

To create a self-contained build, run `./scripts/build-release.ps1`. With **Inno Setup 6** available on PATH, it also creates the installer. Keep the adjacent `ConPty` folder with the executable when distributing a portable build.

Development builds include **Tools → CLI Test Lab** for testing installed Claude, OpenCode and MiMo versions with isolated configuration and local sample responses. Use `./scripts/build-preview.ps1` for an optimized preview; official release builds exclude the lab. See the [CLI Test Lab guide](docs/cli-test-lab.md).

[Build, tests and repository layout](docs/project-layout.md) · [Renderer internals](docs/renderer.md) · [WinGet distribution](docs/winget.md) · [Security policy](SECURITY.md)

Bug reports, translations and pull requests are welcome.

## License

Created by **Behnam Tajadini · behnamapps**. Licensed exclusively under the [GNU General Public License v3.0 only (GPL-3.0-only)](LICENSE).

## References

- [TinyASR](https://github.com/dkaraush/tinyasr) by dkaraush — the on-device speech recognition engine and models (GPL-3.0-or-later) used for voice input; RTL Terminal downloads the models from the pinned [mirbehnam/tinyasr](https://github.com/mirbehnam/tinyasr) fork. See [speech model details](docs/voice-tinyasr.md).
- [TinyLID](https://github.com/dkaraush/tinylid) by dkaraush — spoken language identification for Automatic mode (GPL-3.0-or-later).
- [Silero VAD](https://github.com/snakers4/silero-vad) (MIT) — voice activity detection included with the speech models.
