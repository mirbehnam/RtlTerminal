namespace RtlTerminal;

public sealed partial class UiText
{
    private const string SkillTranslationData = """
No skill updates available|به‌روزرسانی مهارتی موجود نیست|لا توجد تحديثات مهارات متاحة
Up-to-date installations|نصب‌های به‌روز|التثبيتات المحدّثة
Catalog updated|تاریخ به‌روزرسانی در کاتالوگ|تاريخ التحديث في الكتالوج
Update selected|به‌روزرسانی موارد انتخاب‌شده|تحديث العناصر المحددة
Update all eligible|به‌روزرسانی همهٔ موارد واجد شرایط|تحديث جميع العناصر المؤهلة
Metadata-only update|به‌روزرسانی فقط اطلاعات نسخه|تحديث بيانات الإصدار فقط
Update blocked by catalog review|این نسخه در کاتالوگ تأیید نشده است|لم يُعتمد هذا الإصدار في الكتالوج
Catalog entry unavailable or source changed|مهارت در کاتالوگ موجود نیست یا منبع آن تغییر کرده است|المهارة غير متاحة في الكتالوج أو تغيّر مصدرها
Review skill rollback|بررسی بازگشت به نسخهٔ قبلی|مراجعة استعادة الإصدار السابق
Review skill updates|بررسی به‌روزرسانی مهارت‌ها|مراجعة تحديثات المهارات
Close affected agent sessions before continuing. Start a new session to load the changed skills.|پیش از ادامه، نشست ایجنت‌های مربوط را ببندید. برای بارگذاری مهارت‌های تغییرکرده نشست تازه‌ای باز کنید.|أغلق جلسات الوكلاء المعنيين قبل المتابعة. افتح جلسة جديدة لتحميل المهارات المعدّلة.
Dependencies are listed for review. Install tools separately if needed.|پیش‌نیازها برای بررسی نمایش داده شده‌اند. در صورت نیاز، ابزارها را جداگانه نصب کنید.|تُعرض التبعيات للمراجعة. ثبّت الأدوات بشكل منفصل عند الحاجة.
Roll back skill|بازگشت به نسخهٔ قبلی|استعادة إصدار المهارة السابق
Confirm skill updates|تأیید به‌روزرسانی مهارت‌ها|تأكيد تحديثات المهارات
Cached update results may be stale|نتیجهٔ ذخیره‌شدهٔ به‌روزرسانی ممکن است قدیمی باشد|قد تكون نتائج التحديث المخزّنة قديمة
Start a new agent session to reload its skills.|برای بارگذاری دوبارهٔ مهارت‌ها، یک نشست تازه باز کنید.|افتح جلسة وكيل جديدة لإعادة تحميل المهارات.
Check for skill updates|بررسی به‌روزرسانی مهارت‌ها|التحقق من تحديثات المهارات
Select for update|انتخاب برای به‌روزرسانی|تحديد للتحديث
Target skill revision|نسخهٔ مقصد مهارت|مراجعة المهارة المستهدفة
Installed revision|نسخهٔ نصب‌شده|المراجعة المثبّتة
Target metadata|اطلاعات نسخهٔ مقصد|بيانات الإصدار المستهدف
Files added|فایل‌های افزوده|الملفات المضافة
Files removed|فایل‌های حذف‌شده|الملفات المحذوفة
Files changed|فایل‌های تغییرکرده|الملفات المعدّلة
Previous skill revision restored|نسخهٔ قبلی مهارت بازیابی شد|تمت استعادة إصدار المهارة السابق
Skill update committed|به‌روزرسانی مهارت انجام شد|اكتمل تحديث المهارة
Skill update failed|به‌روزرسانی مهارت ناموفق بود|تعذّر تحديث المهارة
Skill update requires review. Existing files have been preserved.|به‌روزرسانی به بررسی نیاز دارد. فایل‌های موجود حفظ شدند.|يتطلب التحديث مراجعة. تم الحفاظ على الملفات الموجودة.
The skill update plan changed. Check for updates and review it again.|طرح به‌روزرسانی تغییر کرده است. دوباره بررسی کنید و طرح تازه را ببینید.|تغيّرت خطة التحديث. تحقّق من التحديثات وراجع الخطة مجددًا.
Install skill files only|فقط فایل‌های مهارت نصب شوند|تثبيت ملفات المهارة فقط
Recommended order|ترتیب پیشنهادی|الترتيب المقترح
Drag to move|برای جابه‌جایی بکشید|اسحب للتحريك
Sort by|مرتب‌سازی بر اساس|ترتيب حسب
Most stars|بیشترین ستاره|الأكثر نجوماً
Most forks|بیشترین فورک|الأكثر تفريعاً
Name A–Z|نام: صعودی|الاسم: تصاعدياً
Name Z–A|نام: نزولی|الاسم: تنازلياً
Recently added|تازه اضافه‌شده|أضيفت حديثاً
Catalog updated|تاریخ به‌روزرسانی کاتالوگ|تاريخ تحديث الكتالوج
Forks|فورک|تفريعات
Stale|قدیمی|قديمة
{0} distinct repositories|{0} مخزن مجزا|{0} مستودعات مستقلة
Repository statistics unavailable|آمار مخزن در دسترس نیست|إحصاءات المستودع غير متاحة
GitHub repository statistics, not individual skill ratings|آمار مخزن گیت‌هاب؛ نه امتیاز هر مهارت|إحصاءات مستودع GitHub وليست تقييمات المهارة
Catalog statistics seed|آمار اولیهٔ همراه کاتالوگ|إحصاءات أولية من الكتالوج
Showing cached repository statistics|آمار ذخیره‌شدهٔ مخزن نمایش داده می‌شود|عرض إحصاءات المستودع المحفوظة
Repository counts are not ratings of individual skills. Unknown values sort last.|آمار مخزن امتیاز مهارت نیست. موارد نامشخص در انتها قرار می‌گیرند.|إحصاءات المستودع ليست تقييماً للمهارة. القيم المجهولة في النهاية.
Skip tool installation. Runtime requirements remain visible.|نصب ابزارها رد می‌شود. پیش‌نیازهای اجرا همچنان نمایش داده می‌شوند.|يتم تجاوز تثبيت الأدوات وتظل متطلبات التشغيل ظاهرة.
Required to run|برای اجرا لازم است|مطلوب للتشغيل
Needs review|نیازمند بررسی|يحتاج مراجعة
Existing copy will be backed up|نسخهٔ موجود پشتیبان‌گیری می‌شود|سيتم حفظ نسخة احتياطية من النسخة الموجودة
Existing copies will be preserved outside the skills directory before installation.|نسخه‌های موجود پیش از نصب در پوشهٔ پشتیبان خارج از پوشهٔ مهارت‌ها حفظ می‌شوند.|سيتم حفظ النسخ الموجودة خارج مجلد المهارات قبل التثبيت.
Previous copy preserved|نسخهٔ قبلی حفظ شد|تم حفظ النسخة السابقة
Access denied to installation destination|دسترسی به مقصد نصب مجاز نیست|الوصول إلى وجهة التثبيت مرفوض
More information|اطلاعات بیشتر|مزيد من المعلومات
Install pack|نصب پک|تثبيت الحزمة
Skills|مهارت‌ها|المهارات
Install this pack and its required tools|نصب مهارت‌های این پک و ابزارهای موردنیاز|تثبيت مهارات هذه الحزمة والأدوات المطلوبة
Installs standard skill files. Agent execution is not isolated.|فایل‌های عادی مهارت نصب می‌شوند. اجرای ایجنت ایزوله نیست.|يتم تثبيت ملفات المهارة العادية. تشغيل الوكيل غير معزول.
Ready to install|آمادهٔ نصب|جاهز للتثبيت
No additional tools required|ابزار دیگری لازم نیست|لا حاجة إلى أدوات إضافية
{0} skills · {1} already installed · {2} required tools|{0} مهارت · {1} از قبل نصب‌شده · {2} ابزار موردنیاز|{0} مهارة · {1} مثبتة مسبقاً · {2} أداة مطلوبة
{0} installed · {1} already installed · {2} need review|{0} نصب شد · {1} از قبل نصب بود · {2} نیازمند بررسی|{0} تم تثبيتها · {1} مثبتة مسبقاً · {2} تحتاج مراجعة
{0} installed · {1} already installed · {2} failed|{0} نصب شد · {1} از قبل نصب بود · {2} ناموفق|{0} تم تثبيتها · {1} مثبتة مسبقاً · {2} فشلت
{0} required tools could not be prepared|آماده‌سازی {0} پیش‌نیاز ناموفق بود|تعذّر تجهيز {0} من المتطلبات
This pack is already installed|این پک از قبل نصب شده است|هذه الحزمة مثبتة مسبقاً
Pack installed|پک نصب شد|تم تثبيت الحزمة
Pack partially installed|پک به‌صورت ناقص نصب شد|تم تثبيت الحزمة جزئياً
Conflicting dependency versions|نسخه‌های پیش‌نیاز با هم تعارض دارند|إصدارات المتطلبات متعارضة
Required tools could not be verified|ابزارهای ضروری تأیید نشدند|تعذر التحقق من الأدوات المطلوبة
Existing files require review|فایل‌های موجود نیازمند بررسی هستند|الملفات الموجودة تحتاج مراجعة
Another installation is running|نصب دیگری در حال اجراست|هناك عملية تثبيت أخرى
Installed version requires review|نسخهٔ نصب‌شده نیازمند بررسی است|الإصدار المثبت يحتاج مراجعة
No supported installation destinations|مقصد نصب پشتیبانی‌شده موجود نیست|لا توجد وجهات تثبيت مدعومة
Cancelling...|در حال لغو…|جارٍ الإلغاء…
Prepare Node.js and npm first, then reopen this dialog.|ابتدا Node.js و npm را آماده کنید، سپس این پنجره را دوباره باز کنید.|جهّز Node.js وnpm أولاً ثم أعد فتح هذه النافذة.
Catalog changed. Reopen this skill to review its requirements.|کاتالوگ تغییر کرده است. برای بررسی پیش‌نیازها مهارت را دوباره باز کنید.|تغير الفهرس. أعد فتح المهارة لمراجعة المتطلبات.
Copy standard files even if manual requirements remain unverified|حتی اگر پیش‌نیازهای دستی تأیید نشدند، فایل‌ها به‌صورت عادی کپی شوند|نسخ الملفات العادية حتى إذا لم يتم التحقق من المتطلبات اليدوية
Review missing requirements before confirming.|پیش‌نیازهای ناقص را پیش از تأیید بررسی کنید.|راجع المتطلبات الناقصة قبل التأكيد.
Free|رایگان|مجاني
Hybrid|ترکیبی|هجين
Reviewed scope only. Local execution unavailable.|فقط قابلیت بررسی‌شده. اجرای محلی در دسترس نیست.|للقدرة المراجعة فقط. التشغيل المحلي غير متاح.
Free Local Mode|حالت محلی رایگان|الوضع المحلي المجاني
No reviewed local profile|پروفایل محلی بررسی‌شده موجود نیست|لا يوجد ملف محلي تمت مراجعته
Local execution unavailable. Agents can run upstream instructions outside RTL Terminal. Network access, credentials and charges are not controlled.|اجرای محلی در دسترس نیست. ایجنت می‌تواند دستورها را خارج از کنترل ترمینال اجرا کند. دسترسی به شبکه، اطلاعات ورود و هزینه‌ها تحت کنترل نیستند.|التشغيل المحلي غير متاح. يمكن للوكيل تنفيذ التعليمات خارج تحكم الطرفية. لا يمكن ضبط الوصول إلى الشبكة وبيانات الدخول والتكاليف.
Local capabilities|قابلیت‌های محلی|القدرات المحلية
Excluded cloud features|قابلیت‌های ابری خارج از محدوده|الميزات السحابية المستبعدة
Local requirements|پیش‌نیازهای محلی|المتطلبات المحلية
Restrictions and evidence|محدودیت‌ها و شواهد بررسی|القيود وأدلة المراجعة
Standard installation|نصب عادی|تثبيت عادي
Verified skill files only. Tool installation requires separate approval.|فقط فایل‌های بررسی‌شدهٔ مهارت کپی می‌شوند. نصب ابزارها به تأیید جداگانه نیاز دارد.|يتم نسخ ملفات المهارة المتحقق منها فقط. يتطلب تثبيت الأدوات موافقة منفصلة.
Upstream dependencies (information only)|پیش‌نیازهای نسخهٔ اصلی (فقط جهت اطلاع)|متطلبات المصدر الأصلي (للعلم فقط)
Project package required|بسته باید در پروژه موجود باشد|يلزم وجود الحزمة في المشروع
Install standard skill files without isolation|نصب عادی فایل‌های مهارت بدون محیط ایزوله|تثبيت ملفات المهارة العادية دون عزل
Prepare tools|آماده‌سازی ابزارها|تجهيز الأدوات
Prepare tools only. No skill files will be installed.|فقط ابزارها آماده می‌شوند. فایل مهارت نصب نمی‌شود.|سيتم تجهيز الأدوات فقط دون تثبيت ملفات المهارة.
Selected tools verified. No skill files installed.|ابزارهای انتخابی بررسی شدند. فایلی از مهارت نصب نشد.|تم التحقق من الأدوات المحددة دون تثبيت ملفات المهارة.
Required tools|ابزارهای ضروری|الأدوات المطلوبة
References outside the skill root are not installed or executed|ارجاع‌های بیرون پوشه مهارت نصب یا اجرا نمی‌شوند|لا تُثبّت أو تُشغّل المراجع خارج مجلد المهارة
Managed destinations|مقصدهای مدیریت‌شده|الوجهات المُدارة
Managed copy will be verified|نسخه مدیریت‌شده بررسی خواهد شد|سيتم التحقق من النسخة المُدارة
Will install|نصب خواهد شد|سيُثبّت
This skill will be installed for all of the following AI agents:|با نصب این مهارت، در تمام موارد زیر نصب خواهد شد:|ستُثبَّت هذه المهارة لجميع وكلاء الذكاء الاصطناعي التاليين:
All managed copies across all scopes will be removed. Local edits remain protected.|تمام نسخه‌های مدیریت‌شده در همه محدوده‌ها حذف می‌شوند. تغییرات محلی محافظت می‌شوند.|ستُزال جميع النسخ المُدارة في كل النطاقات. تبقى التعديلات المحلية محمية.
Checking installation...|در حال بررسی نصب…|جارٍ التحقق من التثبيت…
Missing or modified destination|مقصد مفقود یا تغییریافته|وجهة مفقودة أو معدّلة
Partial installation|نصب ناقص|تثبيت جزئي
Partial uninstall|حذف ناقص|إزالة جزئية
Some managed destinations could not be removed. Modified files remain protected.|بعضی مقصدهای مدیریت‌شده حذف نشدند. فایل‌های تغییریافته محافظت شدند.|تعذرت إزالة بعض الوجهات المُدارة. بقيت الملفات المعدّلة محمية.
Could not open official documentation|باز کردن مستندات رسمی ممکن نشد|تعذر فتح الوثائق الرسمية
Included in the selected shared package|همراه بستهٔ مشترک انتخاب‌شده نصب می‌شود|مضمن في الحزمة المشتركة المحددة
Manual verification or installation required|نیازمند بررسی یا نصب دستی|يلزم التحقق أو التثبيت يدوياً
Compatibility has not been verified|سازگاری تأیید نشده است|لم يُتحقق من التوافق
Optional tools|ابزارهای اختیاری|الأدوات الاختيارية
Select all|انتخاب همه|تحديد الكل
Deselect all|لغو انتخاب همه|إلغاء تحديد الكل
Confirm install|تأیید نصب|تأكيد التثبيت
Already installed|از قبل نصب شده|مثبت مسبقاً
Outdated|نسخه قدیمی|إصدار قديم
Checking requirements|بررسی پیش‌نیازها|فحص المتطلبات
Installing for selected agents|نصب برای ایجنت‌های انتخاب‌شده|التثبيت للوكلاء المحددين
Skill scripts will not run. Only explicitly selected tools can be installed.|اسکریپت‌های مهارت اجرا نمی‌شوند. فقط ابزارهای انتخاب‌شده نصب می‌شوند.|لن تُشغَّل سكربتات المهارة. تُثبَّت الأدوات المحددة فقط.
Only the listed tools and selected skill destinations will be changed|فقط ابزارهای فهرست‌شده و مقصدهای انتخاب‌شده تغییر می‌کنند|ستتغير الأدوات المدرجة والوجهات المحددة فقط
Required dependencies are missing or unverified. Review them before installing the skill.|پیش‌نیازهای ضروری موجود یا تأییدشده نیستند. پیش از نصب آن‌ها را بررسی کنید.|المتطلبات المطلوبة مفقودة أو غير متحقق منها. راجعها قبل تثبيت المهارة.
Dependency installation was not verified. Skill files have not been installed.|نصب پیش‌نیاز تأیید نشد. فایل‌های مهارت نصب نشده‌اند.|لم يُتحقق من تثبيت المتطلبات. لم تُثبَّت ملفات المهارة.
Skill Library|کتابخانهٔ مهارت‌ها|مكتبة المهارات
Install skill|نصب مهارت|تثبيت مهارة
Uninstall skill|حذف مهارت|إلغاء تثبيت المهارة
Uninstall|حذف نصب|إلغاء التثبيت
Current project|پروژهٔ فعلی|المشروع الحالي
Global|سراسری|عام
Choose project or global installation|انتخاب نصب پروژه‌ای یا سراسری|اختر التثبيت للمشروع أو عاماً
Choose where to install this skill|محل نصب مهارت را انتخاب کنید|اختر مكان تثبيت المهارة
Available in all projects for the selected agents|در همهٔ پروژه‌ها برای ایجنت‌های انتخاب‌شده در دسترس است|متاح في جميع المشاريع للوكلاء المحددين
Only selected managed copies will be removed|فقط نصب‌های مدیریت‌شدهٔ انتخابی حذف می‌شوند|ستُزال النسخ المدارة المحددة فقط
Files only — scripts and dependencies will not run|فقط فایل‌ها؛ اسکریپت یا وابستگی اجرا نمی‌شود|ملفات فقط؛ لن تُنفذ سكربتات أو تبعيات
Open Skill Library from a Windows project terminal to use this option|برای این گزینه، کتابخانه را از تب پروژه در ویندوز باز کنید|افتح المكتبة من طرفية مشروع Windows لاستخدام هذا الخيار
No supported installed agents were found|ایجنت نصب‌شدهٔ پشتیبانی‌شده‌ای پیدا نشد|لم يُعثر على وكلاء مثبتين مدعومين
Some installations could not be completed|بعضی نصب‌ها انجام نشدند|تعذر إكمال بعض التثبيتات
Checking requirements...|در حال بررسی پیش‌نیازها|جارٍ فحص المتطلبات
Default Python environment|محیط پیش‌فرض پایتون|بيئة Python الافتراضية
Requires manual verification|نیازمند بررسی دستی|يتطلب تحققاً يدوياً
Could not verify this requirement|این پیش‌نیاز قابل بررسی نبود|تعذر التحقق من هذا المتطلب
Project virtual environment requires separate verification|محیط مجازی پروژه به بررسی جداگانه نیاز دارد|تتطلب البيئة الافتراضية للمشروع تحققاً منفصلاً
Discover and manage AI agent skills|کشف و مدیریت مهارت‌های ایجنت‌ها|اكتشف مهارات الوكلاء وأدرها
Refresh Catalog|تازه‌سازی کاتالوگ|تحديث الفهرس
Fetch and verify the native catalog|دریافت و بررسی کاتالوگ اصلی|جلب الفهرس الأصلي والتحقق منه
Cache information|اطلاعات کش|معلومات التخزين المؤقت
Discover|کشف مهارت‌ها|استكشاف
Packs|مجموعه‌ها|الحزم
Installed|نصب‌شده|مثبتة
Updates|تغییرات نسخه|التحديثات
Sources|منابع|المصادر
Loading skill catalog...|در حال دریافت کاتالوگ مهارت‌ها|جارٍ تحميل فهرس المهارات
Refreshing...|در حال تازه‌سازی|جارٍ التحديث
Cached catalog|کاتالوگ ذخیره‌شده|الفهرس المخزن
Catalog verified|کاتالوگ بررسی شد|تم التحقق من الفهرس
Catalog unavailable|کاتالوگ در دسترس نیست|الفهرس غير متاح
Showing the cached catalog|نمایش کاتالوگ ذخیره‌شده|عرض الفهرس المخزن
Last checked|آخرین بررسی|آخر تحقق
Last successful refresh|آخرین تازه‌سازی موفق|آخر تحديث ناجح
Search skills, publishers, tags|جست‌وجوی مهارت، ناشر و برچسب|البحث عن مهارات وناشرين ووسوم
All Categories|همهٔ دسته‌ها|جميع الفئات
All Publishers|همهٔ ناشران|جميع الناشرين
Agent compatibility|سازگاری ایجنت|توافق الوكيل
Any compatibility|هر وضعیت سازگاری|أي حالة توافق
Featured only|فقط برگزیده‌ها|المميزة فقط
Show deprecated|نمایش مهارت‌های غیرفعال|إظهار المهارات غير النشطة
Reset filters|پاک کردن فیلترها|إعادة ضبط المرشحات
Clear search|پاک کردن جست‌وجو|مسح البحث
Featured Skills|مهارت‌های برگزیده|مهارات مميزة
All Skills|همهٔ مهارت‌ها|جميع المهارات
Search results|نتایج جست‌وجو|نتائج البحث
No skills match your filters|مهارتی با این فیلترها پیدا نشد|لا توجد مهارات مطابقة
Previous|قبلی|السابق
Next|بعدی|التالي
Review the skill and choose an agent before installing|پیش از نصب مهارت را بررسی و ایجنت را انتخاب کنید|راجع المهارة واختر الوكيل قبل التثبيت
Skill Packs|مجموعه‌های مهارت|حزم المهارات
Back to packs|بازگشت به مجموعه‌ها|العودة إلى الحزم
{0} skills|{0} مهارت|{0} مهارات
{0} active|{0} فعال|{0} نشط
View pack|مشاهدهٔ مجموعه|عرض الحزمة
Catalog Sources|منابع کاتالوگ|مصادر الفهرس
Local-first catalog — enabling a source does not establish trust|کاتالوگ محلی؛ فعال بودن منبع به معنای قابل اعتماد بودن آن نیست|فهرس محلي؛ تمكين المصدر لا يثبت موثوقيته
Enabled · Native|فعال · اصلی|مفعل · أصلي
Unavailable|در دسترس نیست|غير متاح
Adapter not available|رابط منبع پشتیبانی نمی‌شود|محول المصدر غير متاح
Verified snapshot cached locally|نسخهٔ بررسی‌شده به‌صورت محلی ذخیره شده است|لقطة متحقق منها مخزنة محلياً
Reference only — no content is downloaded from this source|فقط مرجع؛ محتوایی از این منبع دریافت نمی‌شود|مرجع فقط؛ لا يتم تنزيل محتوى من هذا المصدر
View source|مشاهدهٔ منبع|عرض المصدر
Add Custom Source|افزودن منبع دلخواه|إضافة مصدر مخصص
External source adapters are not available in Phase 1|رابط منابع خارجی در مرحلهٔ اول در دسترس نیست|محولات المصادر الخارجية غير متاحة في المرحلة الأولى
Revision changes|تغییرات نسخهٔ منبع|تغييرات المراجعة
Available catalog revision|نسخهٔ موجود در کاتالوگ|مراجعة الفهرس المتاحة
Managed Skills|مهارت‌های مدیریت‌شده|المهارات المدارة
Bytes and paths verified; POSIX modes not verified|بایت‌ها و مسیرها بررسی شدند؛ مجوزهای POSIX بررسی نشده‌اند|تم التحقق من البايتات والمسارات؛ لم تُفحص أوضاع POSIX
Windows user installations managed by RTL Terminal · WSL installation is not supported|نصب‌های کاربر ویندوز تحت مدیریت RTL Terminal؛ نصب در WSL پشتیبانی نمی‌شود|تثبيتات مستخدم Windows المدارة بواسطة RTL Terminal؛ تثبيت WSL غير مدعوم
All agents|همهٔ ایجنت‌ها|جميع الوكلاء
No catalog revision changes|تغییری در نسخهٔ کاتالوگ نیست|لا توجد تغييرات في مراجعة الفهرس
No managed skills yet|هنوز مهارتی نصب نکرده‌اید|لا توجد مهارات مدارة بعد
Browse Skills|مرور مهارت‌ها|تصفح المهارات
Installed at|زمان نصب|تاريخ التثبيت
Automatic updates and external skill adoption are not supported|به‌روزرسانی خودکار و مدیریت نصب‌های خارجی پشتیبانی نمی‌شود|التحديث التلقائي واعتماد التثبيتات الخارجية غير مدعومين
Current catalog revision|مطابق نسخهٔ فعلی کاتالوگ|مطابق لمراجعة الفهرس الحالية
Catalog entry unavailable|مهارت در کاتالوگ موجود نیست|المهارة غير موجودة في الفهرس
Revision changed — review required|نسخهٔ منبع تغییر کرده؛ نیاز به بررسی|تغيرت المراجعة؛ يلزم فحصها
Install for an agent|نصب برای ایجنت|تثبيت لوكيل
Installation copies verified files only · No scripts or dependencies are executed|فقط فایل‌های بررسی‌شده کپی می‌شوند؛ اسکریپت یا وابستگی اجرا نمی‌شود|تُنسخ الملفات المتحقق منها فقط؛ لا تُنفذ سكربتات أو تبعيات
Check installed agents|بررسی ایجنت‌های نصب‌شده|فحص الوكلاء المثبتين
Windows · User scope · Runtime compatibility is not verified|ویندوز · محدودهٔ کاربر · سازگاری هنگام اجرا بررسی نشده است|Windows · نطاق المستخدم · توافق التشغيل غير متحقق منه
Review installation|بررسی نصب|مراجعة التثبيت
MiMo, Antigravity, custom configuration roots and WSL installation require a supported provider|نصب برای MiMo، Antigravity، مسیرهای سفارشی و WSL به رابط پشتیبانی‌شده نیاز دارد|يتطلب التثبيت لـ MiMo وAntigravity والمسارات المخصصة وWSL محولاً مدعوماً
Agent Compatibility|سازگاری ایجنت‌ها|توافق الوكلاء
Unknown is not incompatible · Supporting SKILL.md does not verify this skill|نامشخص به معنای ناسازگار نیست؛ پشتیبانی SKILL.md سازگاری این مهارت را تأیید نمی‌کند|غير معروف لا يعني غير متوافق؛ دعم SKILL.md لا يثبت توافق هذه المهارة
Requirements|پیش‌نیازها|المتطلبات
Assessment|وضعیت بررسی|التقييم
required|ضروری|مطلوب
optional|اختیاری|اختياري
No dependencies declared in the audited metadata|وابستگی‌ای در اطلاعات بررسی‌شده اعلام نشده است|لا توجد تبعيات معلنة في البيانات المدققة
Dependencies have not been verified|وابستگی‌ها بررسی نشده‌اند|لم يتم التحقق من التبعيات
Open AI Setup Doctor|باز کردن عیب‌یاب هوش مصنوعی|فتح فاحص إعداد الذكاء الاصطناعي
Security review|بررسی امنیتی|المراجعة الأمنية
Publisher verification|تأیید هویت ناشر|التحقق من الناشر
Manual review|بررسی انسانی|المراجعة اليدوية
Automated scan|اسکن خودکار|الفحص التلقائي
Contains scripts|دارای اسکریپت|يحتوي على سكربتات
Network|شبکه|الشبكة
Elevated privileges|دسترسی مدیر|صلاحيات مرتفعة
External services|سرویس‌های خارجی|الخدمات الخارجية
License|مجوز|الترخيص
License evidence|مدرک مجوز|دليل الترخيص
Security and License|امنیت و مجوز|الأمان والترخيص
Integrity is not authenticity or a security guarantee|تطابق فایل‌ها تأیید هویت ناشر یا تضمین امنیت نیست|سلامة الملفات لا تثبت الأصالة ولا تضمن الأمان
Source Information|اطلاعات منبع|معلومات المصدر
File count|تعداد فایل‌ها|عدد الملفات
Catalog version|نسخهٔ کاتالوگ|إصدار الفهرس
This skill may instruct an agent to use tools or execute code when you invoke it later|این مهارت ممکن است هنگام استفاده به ایجنت دستور استفاده از ابزار یا اجرای کد بدهد|قد تطلب هذه المهارة من الوكيل استخدام أدوات أو تنفيذ تعليمات عند استدعائها لاحقاً
No skill scripts or dependencies will run during installation|هنگام نصب هیچ اسکریپت یا وابستگی‌ای اجرا نمی‌شود|لن تُنفذ سكربتات أو تبعيات أثناء التثبيت
Review Requirements and license evidence in Details before continuing|پیش از ادامه، پیش‌نیازها و مدرک مجوز را در جزئیات بررسی کنید|راجع المتطلبات ودليل الترخيص في التفاصيل قبل المتابعة
Windows verifies bytes and paths; POSIX executable modes and runtime behavior are not verified|در ویندوز بایت‌ها و مسیرها بررسی می‌شوند؛ مجوز اجرایی POSIX و رفتار اجرا بررسی نمی‌شوند|يتحقق Windows من البايتات والمسارات؛ لا تُفحص أوضاع POSIX أو سلوك التشغيل
I have reviewed the license, requirements and security information|مجوز، پیش‌نیازها و اطلاعات امنیتی را بررسی کرده‌ام|راجعت الترخيص والمتطلبات والمعلومات الأمنية
Remove managed skill?|این نصب مدیریت‌شده حذف شود؟|إزالة المهارة المدارة؟
Only this managed installation will be removed · Local edits block removal|فقط همین نصب حذف می‌شود؛ وجود ویرایش محلی مانع حذف است|ستتم إزالة هذا التثبيت فقط؛ التعديلات المحلية تمنع الإزالة
Clear catalog cache|پاک کردن کش کاتالوگ|مسح ذاكرة الفهرس المؤقتة
Installed skill records and files are stored separately and will not be removed|سوابق و فایل‌های مهارت‌های نصب‌شده جداگانه نگهداری می‌شوند و حذف نخواهند شد|سجلات المهارات المثبتة وملفاتها محفوظة بشكل منفصل ولن تُحذف
Catalog cache cleared — installed skills are unchanged|کش کاتالوگ پاک شد؛ مهارت‌های نصب‌شده تغییری نکردند|مُسحت ذاكرة الفهرس؛ المهارات المثبتة لم تتغير
Skill installed — bytes verified|مهارت نصب شد؛ بایت‌ها بررسی شدند|تم تثبيت المهارة والتحقق من البايتات
Managed skill removed|مهارت مدیریت‌شده حذف شد|تمت إزالة المهارة المدارة
Skill Library could not be opened. Other terminals are unaffected.|کتابخانهٔ مهارت‌ها باز نشد؛ سایر نشست‌ها تغییری نکردند|تعذر فتح مكتبة المهارات؛ الجلسات الأخرى لم تتأثر
Skill Library could not complete this operation. Retry or reopen this tab.|عملیات انجام نشد؛ دوباره تلاش کنید یا این تب را باز کنید|تعذر إكمال العملية؛ حاول مجدداً أو أعد فتح علامة التبويب
compatible|سازگار طبق اطلاعات ناشر|متوافق حسب البيانات
verified|تأییدشده با مدرک|متحقق منه بدليل
incompatible|ناسازگار|غير متوافق
unknown|نامشخص|غير معروف
active|فعال|نشط
deprecated|منسوخ|مهجور
archived|بایگانی‌شده|مؤرشف
moved|منتقل‌شده|منقول
needs-review|نیازمند بررسی|يحتاج إلى مراجعة
temporarily-unavailable|موقتاً در دسترس نیست|غير متاح مؤقتاً
Pending|در انتظار تکمیل|قيد الإكمال
Removing|در حال حذف|جارٍ الإزالة
metadata-checked|اطلاعات اولیه بررسی شده|تم فحص البيانات الوصفية
not-reviewed|بررسی انسانی نشده|غير مراجع يدوياً
not-verified|تأیید نشده|غير متحقق منه
reviewed|بررسی‌شده|تمت مراجعته
flagged|دارای هشدار|عليه تحذير
completed|تکمیل‌شده|مكتمل
audited|بررسی‌شده از روی محتوا|مدقق من المحتوى
documented|مستندشده|موثق
unverified|تأیید نشده|غير متحقق منه
True|بله|نعم
False|خیر|لا
External file references require manual review.|ارجاع به فایل‌های بیرونی به بررسی دستی نیاز دارد|مراجع الملفات الخارجية تتطلب مراجعة يدوية
License notices outside the skill root require manual installation.|مجوز بیرون از پوشهٔ مهارت است؛ نصب دستی لازم است|الترخيص خارج مجلد المهارة؛ يلزم التثبيت اليدوي
Flagged skills require manual review.|مهارت‌های دارای هشدار به بررسی دستی نیاز دارند|المهارات ذات التحذيرات تتطلب مراجعة يدوية
A verified declared license is required.|وجود مجوز اعلام‌شده و بررسی‌شده لازم است|يلزم ترخيص معلن تم التحقق منه
This source or lifecycle cannot be installed.|نصب این منبع یا وضعیت مهارت پشتیبانی نمی‌شود|هذا المصدر أو حالة المهارة غير مدعوم للتثبيت
Only pinned GitHub repositories are supported.|فقط مخزن‌های گیت‌هاب با کامیت ثابت پشتیبانی می‌شوند|تُدعم مستودعات GitHub ذات المراجعة المثبتة فقط
Links and submodules cannot be installed.|نصب لینک‌ها و زیرماژول‌ها پشتیبانی نمی‌شود|تثبيت الروابط والوحدات الفرعية غير مدعوم
Destination already exists. Existing skills are never adopted or overwritten.|مسیر مقصد از قبل وجود دارد؛ مهارت موجود بازنویسی نمی‌شود|الوجهة موجودة؛ لن تتم الكتابة فوق المهارات الحالية
Local skill content changed. Removal is blocked to protect your edits.|محتوای مهارت تغییر کرده است؛ برای حفظ ویرایش‌ها حذف متوقف شد|تغير المحتوى المحلي؛ تم منع الحذف لحماية تعديلاتك
Additional local files were found. Removal is blocked.|فایل‌های محلی اضافه پیدا شد؛ حذف متوقف شد|عُثر على ملفات محلية إضافية؛ تم منع الحذف
Downloaded skill file does not match the pinned manifest.|فایل دریافت‌شده با فهرست ثبت‌شده مطابقت ندارد|الملف المنزل لا يطابق البيان المثبت
""";
}
