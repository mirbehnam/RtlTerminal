namespace RtlTerminal;

public sealed partial class UiText
{
    private const string ToolTranslationData = """
Install manually|نصب دستی|تثبيت يدوي
Tool verification timed out. PATH was not changed. Recheck and try again.|مهلت بررسی ابزار تمام شد. PATH تغییر نکرد. دوباره بررسی و تلاش کنید.|انتهت مهلة التحقق من الأداة. لم يتغير PATH. أعد الفحص والمحاولة.
Tool verification timed out. Recheck the tool to confirm its current status.|مهلت بررسی ابزار تمام شد. برای تأیید وضعیت فعلی، دوباره بررسی کنید.|انتهت مهلة التحقق من الأداة. أعد فحصها لتأكيد حالتها الحالية.
Install skill files and approved helper tools|نصب فایل مهارت‌ها و ابزارک‌های تأییدشده|تثبيت ملفات المهارات والأدوات المساعدة المعتمدة
Skill files can be installed. Missing runtimes must be prepared before use.|فایل مهارت‌ها قابل نصب است. پیش‌نیازهای موجودنبودن باید پیش از استفاده آماده شوند.|يمكن تثبيت ملفات المهارات. يجب تجهيز متطلبات التشغيل الناقصة قبل الاستخدام.
Skill files installed; runtime requirements remain|فایل مهارت‌ها نصب شد؛ برخی پیش‌نیازهای اجرا آماده نیستند|تم تثبيت ملفات المهارات؛ بعض متطلبات التشغيل غير جاهزة
Using cached tool results. No applications will be installed.|استفاده از نتایج کش‌شدهٔ ابزارها؛ نرم‌افزارهای بزرگ نصب نمی‌شوند.|استخدام نتائج الأدوات المخزنة؛ لن تُثبّت التطبيقات الكبيرة.
Installation verifies every file before completion.|پیش از پایان نصب، صحت تمام فایل‌ها بررسی می‌شود.|يتم التحقق من سلامة جميع الملفات قبل اكتمال التثبيت.
Check timed out. Skill files can still be installed.|مهلت بررسی تمام شد؛ فایل مهارت‌ها همچنان قابل نصب است.|انتهت مهلة الفحص؛ لا يزال بالإمكان تثبيت ملفات المهارات.
Elapsed: {0}|زمان سپری‌شده: {0}|الوقت المنقضي: {0}
Add to PATH|افزودن به PATH|إضافة إلى PATH
Recheck the tool first.|ابتدا ابزار را دوباره بررسی کنید.|أعد فحص الأداة أولاً.
The executable changed. Recheck before repairing PATH.|فایل اجرایی تغییر کرده است. پیش از اصلاح PATH دوباره بررسی کنید.|تغيّر الملف التنفيذي. أعد الفحص قبل إصلاح PATH.
Installed outside PATH|نصب‌شده خارج از PATH|مثبّت خارج PATH
Add the verified tool directory to User PATH and this process.|پوشهٔ ابزار تأییدشده به PATH کاربر و این فرایند اضافه می‌شود.|ستتم إضافة مجلد الأداة المتحقق منها إلى PATH المستخدم وهذه العملية.
Existing terminal sessions keep their current environment. Open a new terminal after this repair.|نشست‌های فعلی محیط خود را حفظ می‌کنند. پس از اصلاح، یک تب ترمینال جدید باز کنید.|تحتفظ الجلسات الحالية ببيئتها. افتح طرفية جديدة بعد هذا الإصلاح.
3D & Animation|سه‌بعدی و پویانمایی|ثلاثي الأبعاد والرسوم المتحركة
No automatic repair is available. Review details.|تعمیر خودکار موجود نیست. جزئیات را بررسی کنید.|الإصلاح التلقائي غير متاح. راجع التفاصيل.
Missing package component|بخشی از بسته نصب نشده است|أحد مكونات الحزمة غير مثبت
Diagnostics|عیب‌یابی|التشخيص
Publishing PATH|ثبت مسیر در PATH|تسجيل المسار في PATH
Required DLLs are missing. Reinstall the complete distribution; copying the executable alone is insufficient.|کتابخانه‌های DLL لازم موجود نیستند بستهٔ کامل را دوباره نصب کنید کپی کردن فایل اجرایی به‌تنهایی کافی نیست|مكتبات DLL المطلوبة مفقودة أعد تثبيت التوزيعة الكاملة نسخ الملف التنفيذي وحده لا يكفي
Repair FFmpeg package|ترمیم بستهٔ FFmpeg|إصلاح حزمة FFmpeg
Download and verify both FFmpeg and FFprobe|دانلود و بررسی FFmpeg و FFprobe|تنزيل FFmpeg وFFprobe والتحقق منهما
An earlier PATH copy fails. Doctor found a working copy later in PATH.|نسخهٔ اول در PATH خراب است. دکتر نسخهٔ سالم دیگری در PATH پیدا کرد.|النسخة الأولى في PATH معطلة. عثر برنامج الفحص على نسخة سليمة لاحقاً في PATH.
Executable verified|فایل اجرایی تأیید شد|تم التحقق من الملف التنفيذي
Use installed Chrome for HyperFrames or download the pinned Chromium build|استفاده از Chrome نصب‌شده برای HyperFrames یا دانلود نسخهٔ مشخص Chromium|استخدام Chrome المثبت لـ HyperFrames أو تنزيل إصدار Chromium المحدد
HyperFrames browser override does not point to an existing executable|مسیر مرورگر تنظیم‌شده برای HyperFrames به فایل اجرایی موجود اشاره نمی‌کند|مسار المتصفح المضبوط لـ HyperFrames لا يشير إلى ملف تنفيذي موجود
Configured browser does not meet the required version|مرورگر تنظیم‌شده با نسخهٔ موردنیاز مطابقت ندارد|المتصفح المضبوط لا يطابق الإصدار المطلوب
Prefer working copy|اولویت دادن به نسخهٔ سالم|تفضيل النسخة السليمة
Move the verified copy ahead in PATH|نسخهٔ تأییدشده را در ابتدای PATH قرار بده|نقل النسخة المتحقق منها إلى مقدمة PATH
Details|جزئیات|التفاصيل
Official documentation|مستندات رسمی|الوثائق الرسمية
Installation method|روش نصب|طريقة التثبيت
Prerequisites|پیش‌نیازها|المتطلبات
Destination|مسیر نصب|وجهة التثبيت
Access denied|دسترسی محدود|الوصول مرفوض
Completed|تکمیل شد|اكتمل
This tool requires Node.js {0} or newer.|این ابزار به Node.js نسخهٔ {0} یا جدیدتر نیاز دارد|تتطلب هذه الأداة Node.js بالإصدار {0} أو أحدث
Already installed · verified without reinstalling|از قبل نصب شده و بدون نصب مجدد تأیید شد|مثبت مسبقاً تم التحقق دون إعادة تثبيت
Extend your AI agent capabilities|قابلیت‌های ایجنت‌های خود را گسترش دهید|وسّع قدرات وكلاء الذكاء الاصطناعي
Check All Tools|بررسی همهٔ ابزارها|فحص جميع الأدوات
Search tools|جست‌وجوی ابزارها|البحث عن أدوات
Filter by status|فیلتر وضعیت|تصفية حسب الحالة
Video & Multimedia|ویدئو و چندرسانه‌ای|الفيديو والوسائط
Image Processing|پردازش تصویر|معالجة الصور
Documents & PDF|اسناد و PDF|المستندات وPDF
Browser & Desktop Automation|خودکارسازی مرورگر و دسکتاپ|أتمتة المتصفح وسطح المكتب
Audio & Speech|صدا و گفتار|الصوت والكلام
Data & Analysis|داده و تحلیل|البيانات والتحليل
Developer Utilities|ابزارهای توسعه|أدوات المطورين
Installation available|نصب قابل پشتیبانی|التثبيت متاح
Manual installation|نصب دستی|تثبيت يدوي
Not installed|نصب نشده|غير مثبت
Not checked|بررسی نشده|لم يُفحص
Installed · version unknown|نصب شده نسخه نامشخص|مثبت والإصدار غير معروف
Installed but not runnable|نصب شده اما قابل اجرا نیست|مثبت لكن لا يعمل
Unsupported environment|محیط پشتیبانی‌نشده|بيئة غير مدعومة
Cached · recheck recommended|کش شده نیازمند بررسی مجدد|مخزن مؤقتاً يُنصح بإعادة الفحص
{0} tools · {1} installed · {2} not installed · {3} unchecked or unknown|{0} ابزار · {1} نصب شده · {2} نصب نشده · {3} بررسی نشده یا نامشخص|{0} أداة · {1} مثبتة · {2} غير مثبتة · {3} لم تُفحص أو غير معروفة
{0} packages · {1} installed · {2} not installed · {3} unchecked or unknown|{0} بسته · {1} نصب شده · {2} نصب نشده · {3} بررسی نشده یا نامشخص|{0} حزمة · {1} مثبتة · {2} غير مثبتة · {3} لم تُفحص أو غير معروفة
{0} tool capabilities|{0} قابلیت ابزار|{0} قدرة أداة
Shared package: {0}|بستهٔ مشترک: {0}|حزمة مشتركة: {0}
Partial installation · a package component is missing|نصب ناقص یکی از اجزای بسته موجود نیست|تثبيت جزئي أحد مكونات الحزمة مفقود
Partial installation|نصب ناقص|تثبيت جزئي
No tools match the current filters.|ابزاری مطابق فیلترها پیدا نشد|لا توجد أدوات تطابق المرشحات
Installation provenance|منشأ نصب|مصدر التثبيت
Last checked|آخرین بررسی|آخر فحص
Package components|اجزای بسته|مكونات الحزمة
Source verified|تاریخ بررسی منبع|تاريخ مراجعة المصدر
Skill dependency identifiers|شناسه‌های پیش‌نیاز مهارت|معرّفات متطلبات المهارات
Checked {0} of {1} tools|{0} ابزار از {1} ابزار بررسی شد|فُحصت {0} من {1} أداة
Checking prerequisites|بررسی پیش‌نیازها|فحص المتطلبات
Installation scope|محدودهٔ نصب|نطاق التثبيت
Managed by package installer|توسط نصب‌کننده تعیین می‌شود|يحدده مثبت الحزمة
The package installer may request administrator permission and download declared package dependencies. Existing terminal sessions are not restarted.|نصب‌کننده ممکن است دسترسی مدیر بخواهد و وابستگی‌های اعلام‌شدهٔ بسته را دانلود کند نشست‌های فعلی ترمینال دوباره راه‌اندازی نمی‌شوند|قد يطلب المثبت صلاحيات المسؤول وينزل تبعيات الحزمة المعلنة لن تُعاد جلسات الطرفية الحالية
Use verified portable download|دانلود نسخهٔ قابل حمل با بررسی هش|تنزيل النسخة المحمولة مع التحقق من البصمة
WSL checks run only on request and may start the selected distribution. Automatic installation is not supported.|بررسی WSL تنها با درخواست شما انجام می‌شود و ممکن است توزیع انتخابی را روشن کند نصب خودکار پشتیبانی نمی‌شود|يُفحص WSL عند الطلب فقط وقد يبدأ التوزيعة المختارة التثبيت التلقائي غير مدعوم
Preparing|آماده‌سازی|التحضير
Receiving headers|دریافت اطلاعات فایل|استقبال معلومات الملف
Downloading|در حال دانلود|جارٍ التنزيل
Downloaded|دانلود شد|نُزّل الملف
Cached artifact verified|فایل کش‌شده بررسی شد|تم التحقق من الملف المخزن
Verifying integrity|بررسی یکپارچگی|التحقق من السلامة
Checking published checksum|بررسی هش منتشرشده|فحص البصمة المنشورة
Extracting|استخراج فایل‌ها|استخراج الملفات
Verifying installation|بررسی نصب|التحقق من التثبيت
Verification required|نیازمند بررسی|يلزم التحقق
Installation verified|نصب بررسی و تأیید شد|تم التحقق من التثبيت
Cancelled. The package was rechecked; cancellation does not guarantee rollback.|لغو شد وضعیت بسته دوباره بررسی شد لغو به معنی بازگردانی کامل نصب نیست|أُلغيت العملية أُعيد فحص الحزمة الإلغاء لا يضمن التراجع الكامل
Verification required. Review the terminal output and executable paths; existing terminals may have an older PATH.|نصب نیازمند بررسی است خروجی ترمینال و مسیرها را ببینید نشست‌های قبلی ممکن است PATH قدیمی داشته باشند|يلزم التحقق راجع مخرجات الطرفية والمسارات قد تحمل الجلسات الحالية PATH قديماً
Inspect audio and video streams without transcoding.|بررسی جریان‌های صدا و تصویر بدون تبدیل|فحص مسارات الصوت والفيديو دون تحويل
Create video compositions with HTML and agent workflows.|ساخت ویدئو با HTML و گردش کار ایجنت|إنشاء فيديو باستخدام HTML ووكلاء الذكاء الاصطناعي
Read detailed media format and codec metadata.|خواندن جزئیات قالب و کدک رسانه|قراءة تفاصيل تنسيقات الوسائط والترميز
Process large images with low memory usage.|پردازش تصاویر بزرگ با حافظهٔ کم|معالجة الصور الكبيرة بذاكرة قليلة
Inspect and edit image and document metadata.|بررسی و ویرایش فرادادهٔ تصویر و سند|فحص بيانات الصور والمستندات وتحريرها
Convert common document formats into Markdown.|تبدیل قالب‌های متداول سند به Markdown|تحويل المستندات الشائعة إلى Markdown
Convert structured documents between markup formats.|تبدیل اسناد ساختاریافته میان قالب‌های نشانه‌گذاری|تحويل المستندات المنظمة بين تنسيقات الترميز
Render PDF pages; verify the PDF conversion utilities.|رندر صفحات PDF و بررسی ابزارهای تبدیل آن|عرض صفحات PDF وفحص أدوات تحويلها
Convert office documents with the native office suite.|تبدیل اسناد اداری با مجموعهٔ بومی آفیس|تحويل المستندات المكتبية بالحزمة الأصلية
Compile structured documents to PDF.|تولید PDF از اسناد ساختاریافته|تحويل المستندات المنظمة إلى PDF
Extract structured content from complex documents.|استخراج محتوای ساختاریافته از اسناد پیچیده|استخراج محتوى منظم من مستندات معقدة
Recognize text in images with local language data.|تشخیص متن تصویر با دادهٔ زبان محلی|التعرف على النص في الصور ببيانات لغوية محلية
Control a browser from an agent through structured page references.|کنترل مرورگر توسط ایجنت با ارجاع‌های ساختاریافته|تحكم الوكيل بالمتصفح عبر مراجع منظمة
Inspect desktop accessibility trees and automate supported applications.|بررسی ساختار دسترس‌پذیری دسکتاپ و خودکارسازی برنامه‌ها|فحص شجرة إمكانية الوصول وأتمتة التطبيقات المدعومة
Automate browser tasks from coding agents.|خودکارسازی کارهای مرورگر از ایجنت کدنویسی|أتمتة مهام المتصفح بوكلاء البرمجة
Transcribe audio locally with separately downloaded speech models.|تبدیل محلی گفتار با مدل‌های جداگانهٔ قابل دانلود|نسخ الصوت محلياً بنماذج كلام تُنزّل منفصلة
Transform and analyze audio files.|تبدیل و تحلیل فایل‌های صوتی|تحويل الملفات الصوتية وتحليلها
Query local data files with an analytical SQL engine.|پرس‌وجوی فایل‌های محلی با موتور تحلیلی SQL|استعلام ملفات البيانات المحلية بمحرك SQL تحليلي
Filter and transform JSON data.|فیلتر و تبدیل دادهٔ JSON|تصفية بيانات JSON وتحويلها
Query YAML, JSON, XML and other structured data.|پرس‌وجوی YAML و JSON و سایر داده‌های ساختاریافته|استعلام YAML وJSON وبيانات منظمة أخرى
Identify file types from their contents.|تشخیص نوع فایل از محتوای آن|تحديد نوع الملف من محتواه
Search project files quickly with regular expressions.|جست‌وجوی سریع فایل‌های پروژه با عبارت منظم|البحث السريع في ملفات المشروع بتعابير نمطية
Find files using concise search patterns.|یافتن فایل‌ها با الگوهای جست‌وجوی کوتاه|العثور على الملفات بأنماط بحث موجزة
Search and rewrite source code using syntax trees.|جست‌وجو و بازنویسی کد با درخت نحو|البحث في الشيفرة وإعادة كتابتها بأشجار البنية
Manage repository issues, pull requests and workflows.|مدیریت ایشو و پول ریکوئست و گردش کار مخزن|إدارة المشكلات وطلبات الدمج ومسارات العمل
Manage Python projects and isolated tool environments.|مدیریت پروژهٔ Python و محیط‌های مستقل ابزار|إدارة مشاريع Python وبيئات الأدوات المعزولة
Run Python tools in isolated environments.|اجرای ابزارهای Python در محیط‌های مستقل|تشغيل أدوات Python في بيئات معزولة
Manage JavaScript dependencies and workspaces.|مدیریت وابستگی‌ها و فضای کاری JavaScript|إدارة تبعيات JavaScript ومساحات العمل
Inspect and extract common archive formats.|بررسی و استخراج قالب‌های متداول آرشیو|فحص تنسيقات الأرشيف الشائعة واستخراجها
Inspect and query local SQLite databases.|بررسی و پرس‌وجوی پایگاه دادهٔ محلی SQLite|فحص قواعد SQLite المحلية واستعلامها
Codex background server|سرور پس‌زمینهٔ Codex|خادم Codex في الخلفية
Repair Codex server|ترمیم سرور Codex|إصلاح خادم Codex
Codex server verification timed out.|مهلت بررسی سرور Codex تمام شد.|انتهت مهلة التحقق من خادم Codex.
Codex could not query its background server. Close Codex before repairing.|Codex نتوانست وضعیت سرور پس‌زمینهٔ خود را بخواند. پیش از ترمیم، Codex را ببندید.|تعذّر على Codex الاستعلام من خادمه في الخلفية. أغلق Codex قبل الإصلاح.
The Codex server folder uses a link or mount point that Windows may block.|پوشهٔ سرور Codex از پیوند یا نقطهٔ اتصال (mount point) استفاده می‌کند که ممکن است توسط ویندوز مسدود شود.|يستخدم مجلد خادم Codex ارتباطاً أو نقطة وصل قد يحظرها Windows.
The Codex background server executable is missing.|فایل اجرایی سرور پس‌زمینهٔ Codex یافت نشد.|الملف التنفيذي لخادم Codex في الخلفية مفقود.
Stale Codex server PID files were found while Codex is not running.|فایل‌های PID قدیمی سرور Codex در حالی که Codex اجرا نیست پیدا شدند.|تم العثور على ملفات PID قديمة لخادم Codex بينما Codex غير قيد التشغيل.
Rebuild the Codex server from the installed CLI package.|بازسازی سرور Codex از بستهٔ CLI نصب‌شده.|إعادة بناء خادم Codex من حزمة CLI المثبّتة.
Close all Codex sessions first. The previous server is kept as a backup, stale PID/socket files are cleared, and user settings, auth, and chat history are untouched. This pins the server to the installed CLI version.|ابتدا تمام نشست‌های Codex را ببندید. نسخهٔ قبلی سرور به‌عنوان پشتیبان نگه داشته می‌شود، فایل‌های قدیمی PID و سوکت پاک می‌شوند و تنظیمات، ورود و تاریخچهٔ گفتگو دست‌نخورده می‌مانند. این کار سرور را روی نسخهٔ نصب‌شدهٔ CLI تثبیت می‌کند.|أغلق جميع جلسات Codex أولاً. يُحتفظ بالخادم السابق كنسخة احتياطية وتُزال ملفات PID والمقبس القديمة دون المساس بالإعدادات أو تسجيل الدخول أو سجل المحادثات. يؤدي هذا إلى تثبيت الخادم على إصدار CLI المثبّت.
Codex server files need verification or repair.|فایل‌های سرور Codex نیاز به بررسی یا ترمیم دارند.|تحتاج ملفات خادم Codex إلى التحقق أو الإصلاح.
Codex server files are available.|فایل‌های سرور Codex آماده و در دسترس هستند.|ملفات خادم Codex متاحة وجاهزة.
If Codex cannot start, codex --no-daemon can run it without the shared server.|اگر Codex اجرا نمی‌شود، می‌توانید آن را با دستور codex --no-daemon بدون سرور اشتراکی اجرا کنید.|إذا تعذّر تشغيل Codex، يمكن تشغيله عبر codex --no-daemon دون الخادم المشترك.
Codex server package repaired. Start a new Codex session.|بستهٔ سرور Codex ترمیم شد. یک نشست جدید Codex باز کنید.|تم إصلاح حزمة خادم Codex. ابدأ جلسة Codex جديدة.
Cleared {0} stale server runtime file(s).|{0} فایل قدیمیِ اجرای سرور پاک شد.|تمت إزالة {0} من ملفات التشغيل القديمة للخادم.
Close all Codex sessions and stop its server before repairing.|پیش از ترمیم، تمام نشست‌های Codex را ببندید و سرور آن را متوقف کنید.|أغلق جميع جلسات Codex وأوقف خادمه قبل الإصلاح.
The installed Codex package changed. Recheck before repairing.|بستهٔ نصب‌شدهٔ Codex تغییر کرده است. پیش از ترمیم دوباره بررسی کنید.|تغيّرت حزمة Codex المثبّتة. أعد الفحص قبل الإصلاح.
Linked repair paths require manual review.|مسیرهای ترمیم دارای پیوند نیاز به بررسی دستی دارند.|تتطلب مسارات الإصلاح المرتبطة مراجعة يدوية.
The Codex package exceeds the repair limits.|حجم یا تعداد فایل‌های بستهٔ Codex از حد مجاز ترمیم بیشتر است.|تتجاوز حزمة Codex حدود الإصلاح المسموح بها.
The Codex runtime package could not be verified.|بستهٔ اجرایی Codex قابل تأیید نبود.|تعذّر التحقق من حزمة تشغيل Codex.
Source|منبع|المصدر
Version|نسخه|الإصدار
Backup|نسخهٔ پشتیبان|النسخة الاحتياطية
Terminal input is busy. Wait for the current paste to finish.|ورودی ترمینال مشغول است. تا پایان چسباندن فعلی صبر کنید.|إدخال الطرفية مشغول. انتظر حتى ينتهي اللصق الحالي.
OpenCode installation|نصب OpenCode|تثبيت OpenCode
OpenCode installation is healthy.|نصب OpenCode سالم و آماده است.|تثبيت OpenCode سليم وجاهز.
OpenCode command is missing after an incomplete update.|دستور OpenCode پس از یک آپدیت ناقص حذف یا خراب شده است.|أمر OpenCode مفقود بعد تحديث غير مكتمل.
Found {0} leftover OpenCode temporary shim file(s).|{0} فایل موقت باقی‌مانده از آپدیت ناقص OpenCode پیدا شد.|تم العثور على {0} من ملفات OpenCode المؤقتة المتبقية.
Found {0} leftover OpenCode temporary package folder(s).|{0} پوشهٔ موقت باقی‌مانده از آپدیت ناقص OpenCode پیدا شد.|تم العثور على {0} من مجلدات حزمة OpenCode المؤقتة المتبقية.
Repair & install OpenCode|ترمیم و نصب OpenCode|إصلاح وتثبيت OpenCode
Clean incomplete OpenCode update leftovers and install the latest @opencode/cli via npm.|پاک‌سازی فایل‌های ناقص آپدیت OpenCode و نصب آخرین نسخهٔ @opencode/cli با npm.|تنظيف بقايا التحديث غير المكتمل لـ OpenCode وتثبيت أحدث إصدار من @opencode/cli عبر npm.
Close all OpenCode sessions first. Only leftover npm temporary files are removed; your OpenCode config and skills are untouched.|ابتدا همهٔ نشست‌های OpenCode را ببندید. فقط فایل‌های موقتِ باقی‌ماندهٔ npm پاک می‌شوند؛ تنظیمات و مهارت‌های OpenCode دست‌نخورده می‌مانند.|أغلق جميع جلسات OpenCode أولاً. تُزال فقط ملفات npm المؤقتة المتبقية؛ إعدادات ومهارات OpenCode تبقى دون مساس.
OpenCode is broken or missing after an incomplete update.|OpenCode پس از یک آپدیت ناقص خراب یا حذف شده است.|OpenCode معطل أو مفقود بعد تحديث غير مكتمل.
Leftover OpenCode temporary update files were found.|فایل‌های موقت باقی‌مانده از آپدیت OpenCode پیدا شد.|تم العثور على ملفات تحديث مؤقتة متبقية لـ OpenCode.
Incomplete npm updates can leave OpenCode missing from PATH or block future updates.|آپدیت‌های ناقص npm ممکن است دستور OpenCode را از PATH حذف کنند یا مانع آپدیت‌های بعدی شوند.|قد تؤدي تحديثات npm غير المكتملة إلى فقدان OpenCode من PATH أو منع التحديثات اللاحقة.
Close all OpenCode sessions before repairing.|پیش از ترمیم، همهٔ نشست‌های OpenCode را ببندید.|أغلق جميع جلسات OpenCode قبل الإصلاح.
npm is missing. Install npm first, then retry repairing OpenCode.|npm نصب نیست. ابتدا npm را نصب کنید و سپس دوباره OpenCode را ترمیم کنید.|npm غير مثبت. ثبّت npm أولاً ثم أعد محاولة إصلاح OpenCode.
OpenCode installation failed. Close any running terminals using OpenCode and try again.|نصب OpenCode ناموفق بود. ترمینال‌هایی که از OpenCode استفاده می‌کنند را ببندید و دوباره تلاش کنید.|فشل تثبيت OpenCode. أغلق أي طرفية تستخدم OpenCode وحاول مجدداً.
OpenCode {0} repaired and installed.|OpenCode نسخهٔ {0} ترمیم و نصب شد.|تم إصلاح وتثبيت OpenCode بالإصدار {0}.
OpenCode repaired and installed. Open a new terminal tab to use it.|OpenCode ترمیم و نصب شد. برای استفاده یک تب ترمینال جدید باز کنید.|تم إصلاح وتثبيت OpenCode. افتح علامة تبويب طرفية جديدة لاستخدامه.
Cleaned {0} leftover temporary item(s).|{0} مورد موقت باقی‌مانده پاک‌سازی شد.|تم تنظيف {0} عنصر مؤقت متبقٍ.
""";
}
