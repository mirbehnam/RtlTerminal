namespace RtlTerminal;

public sealed partial class UiText
{
    private const string ToolTranslationData = """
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
""";
}
