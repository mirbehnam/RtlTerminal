namespace RtlTerminal;

public sealed partial class UiText
{
    private const string TranslationData = """
Run as administrator|اجرا با دسترسی مدیر|تشغيل كمسؤول
Open a new RTL Terminal window with administrator privileges|باز کردن پنجرهٔ جدید RTL Terminal با دسترسی مدیر|فتح نافذة RTL Terminal جديدة بصلاحيات المسؤول
Could not open an administrator window. Please try again.|باز کردن پنجره با دسترسی مدیر ممکن نشد دوباره تلاش کنید|تعذر فتح نافذة بصلاحيات المسؤول حاول مرة أخرى
Suggested tools|ابزارهای پیشنهادی|الأدوات المقترحة
Optional media tools for AI workflows|ابزارهای اختیاری چندرسانه‌ای برای کار با هوش مصنوعی|أدوات وسائط اختيارية للعمل مع الذكاء الاصطناعي
Install Windows App Installer (WinGet) to enable one-click downloads.|برای فعال‌شدن دانلود و نصب مستقیم Windows App Installer را نصب کنید|ثبّت Windows App Installer لتفعيل التنزيل والتثبيت المباشر
Convert audio and video, extract frames and prepare media for AI workflows.|تبدیل صدا و ویدئو، استخراج فریم و آماده‌سازی رسانه برای کار با هوش مصنوعی|تحويل الصوت والفيديو واستخراج الإطارات وتجهيز الوسائط للعمل مع الذكاء الاصطناعي
Resize, crop, convert and prepare images from agent commands.|تغییر اندازه، برش، تبدیل و آماده‌سازی تصویر با فرمان‌های ایجنت|تغيير حجم الصور وقصها وتحويلها وتجهيزها بأوامر الوكيل
Warnings|هشدارها|التحذيرات
Suggested|پیشنهادها|المقترحات
Optional improvements, not errors.|بهبودهای اختیاری، نه خطاها|تحسينات اختيارية وليست أخطاء
Install Git|نصب گیت|تثبيت Git
Download and install|دانلود و نصب|تنزيل وتثبيت
Install Node.js LTS and npm on this computer.|نسخهٔ پایدار Node.js و npm روی این رایانه نصب می‌شود|سيتم تثبيت Node.js LTS وnpm على هذا الكمبيوتر
Install Git for Windows on this computer.|گیت برای ویندوز روی این رایانه نصب می‌شود|سيتم تثبيت Git لويندوز على هذا الكمبيوتر
Requires internet access. Installation progress opens in a terminal tab.|به اینترنت نیاز دارد روند نصب در تب ترمینال نمایش داده می‌شود|يتطلب الإنترنت ويظهر تقدم التثبيت في علامة تبويب طرفية
Installation verification pending|تأیید نصب در انتظار بررسی|التحقق من التثبيت معلق
Unverified|تأییدنشده|غير متحقق منه
Command completed successfully. Installation verification is pending; refresh the installation.|فرمان با موفقیت پایان یافت تأیید نصب در انتظار بررسی است وضعیت نصب را بازخوانی کنید|اكتمل الأمر بنجاح والتحقق من التثبيت معلق أعد فحص التثبيت
Priority issues|مشکلات با اولویت بالا|المشكلات ذات الأولوية
Agent installation failed|نصب ایجنت ناموفق بود|فشل تثبيت الوكيل
Fix problem|رفع مشکل|إصلاح المشكلة
Working...|در حال انجام…|جارٍ التنفيذ…
Install npm|نصب npm|تثبيت npm
Open AI Setup Doctor to check npm, Git, network access and other prerequisites, fix the reported issues, then retry installation.|برای بررسی npm، گیت، شبکه و سایر پیش‌نیازها به AI Setup Doctor بروید، مشکلات را برطرف کنید و دوباره نصب را انجام دهید.|افتح AI Setup Doctor لفحص npm وGit والشبكة والمتطلبات الأخرى، وأصلح المشكلات ثم أعد محاولة التثبيت.
Fix|اصلاح|إصلاح
Fix options|راهکار اصلاح|خيارات الإصلاح
Installation guide|راهنمای نصب|دليل التثبيت
Another diagnostic operation is running.|یک عملیات تشخیصی دیگر در حال اجراست|عملية تشخيص أخرى قيد التنفيذ
Repair command finished. Review the rechecked diagnostic results.|فرمان اصلاحی پایان یافت نتایج بررسی مجدد را مرور کنید|انتهى أمر الإصلاح راجع نتائج إعادة الفحص
Text copied|متن کپی شد|تم نسخ النص
Click to copy|برای کپی کلیک کنید|انقر للنسخ
Could not copy text. Try again.|کپی متن ممکن نشد دوباره تلاش کنید|تعذر نسخ النص حاول مجدداً
Choose a folder|انتخاب پوشه|اختر مجلداً
Custom|دلخواه|مخصص
Reset|بازنشانی|إعادة تعيين
Browse|انتخاب|استعراض
Search folders|جست‌وجوی پوشه‌ها|البحث في المجلدات
Clear search|پاک‌کردن جست‌وجو|مسح البحث
Bookmark folder|نشان‌گذاری پوشه|وضع إشارة للمجلد
Remove from history|حذف از تاریخچه|إزالة من السجل
Unable to update directory history. Please try again.|به‌روزرسانی تاریخچه ممکن نشد دوباره تلاش کنید|تعذر تحديث سجل المجلدات يرجى المحاولة مرة أخرى
Browse folders|انتخاب پوشه‌ها|استعراض المجلدات
Choose another folder|انتخاب یک پوشهٔ دیگر|اختر مجلداً آخر
Home folder|پوشهٔ کاربر|المجلد الرئيسي
Recent folders|پوشه‌های اخیر|المجلدات الأخيرة
Voice input|ورودی صوتی|إدخال صوتي
Recording voice input|در حال ضبط ورودی صوتی|جارٍ تسجيل الإدخال الصوتي
Pause before transcribing|مدت مکث پیش از تبدیل به متن|مدة التوقف قبل التحويل إلى نص
Minimum speech level|حداقل سطح صدا|الحد الأدنى لمستوى الكلام
Lower the level for a quiet microphone.|اگر صدای میکروفون ضعیف است، آستانه را پایین‌تر بگذارید.|اخفض الحد إذا كانت إشارة الميكروفون ضعيفة.
Voice typing shortcut|میانبر تایپ صوتی|اختصار الكتابة الصوتية
Choose a model in Voice input first.|ابتدا یک مدل در پنجرهٔ ورودی صوتی انتخاب کنید.|اختر نموذجًا من نافذة الإدخال الصوتي أولًا.
sec|ثانیه|ث
Done|انجام شد|تم
Speech models|مدل‌های گفتار|نماذج الكلام
Search by language|جست‌وجوی زبان|البحث حسب اللغة
Clear language search|پاک کردن جست‌وجوی زبان|مسح البحث عن اللغة
Dictation engine|موتور دیکته|محرك الإملاء
Segment by pause|بخش‌بندی با مکث|تقسيم حسب التوقف
Streaming mode|حالت جریانی|الوضع التدفقي
Streaming mode sends audio to the speech engine and shows partial text.|حالت جریانی صدا را به موتور گفتار می‌فرستد و متن ناقص را نشان می‌دهد.|الوضع التدفقي يرسل الصوت إلى محرك الكلام ويعرض النص الجزئي.
Streaming mode is unavailable.|حالت جریانی در دسترس نیست.|الوضع التدفقي غير متاح.
Replace partial words in terminal|جایگزینی کلمات موقت در ترمینال|استبدال الكلمات المؤقتة في الطرفية
Off: only finished words are typed in the terminal; partial words are shown next to the microphone.|خاموش: فقط کلمات نهایی در ترمینال تایپ می‌شوند؛ کلمات موقت کنار میکروفون نشان داده می‌شوند.|إيقاف: تُكتب الكلمات النهائية فقط في الطرفية؛ وتُعرض الكلمات المؤقتة بجانب الميكروفون.
No matching models. Try Persian or English.|مدل منطبقی پیدا نشد. فارسی یا انگلیسی را امتحان کنید.|لا توجد نماذج مطابقة. جرّب الفارسية أو الإنجليزية.
No matching models. Try another language.|مدل منطبقی پیدا نشد. زبان دیگری را امتحان کنید.|لا توجد نماذج مطابقة. جرّب لغة أخرى.
Advanced settings|تنظیمات پیشرفته|إعدادات متقدمة
Use a model already on this computer.|از مدل موجود روی این دستگاه استفاده کنید.|استخدم نموذجًا موجودًا على هذا الجهاز.
CPU runtime packages|بسته‌های اجراگر CPU|حزم مشغّل المعالج
Optional|اختیاری|اختياري
Browse file|انتخاب فایل|استعراض ملف
Browse folder|انتخاب پوشه|استعراض مجلد
Runtime packages are downloaded when needed.|بسته‌های اجراگر در صورت نیاز دانلود می‌شوند.|تُنزّل حزم المشغّل عند الحاجة.
Download a model or choose a local file in Advanced settings.|یک مدل دانلود کنید یا از تنظیمات پیشرفته فایل محلی انتخاب کنید.|نزّل نموذجًا أو اختر ملفًا محليًا من الإعدادات المتقدمة.
Required model file is missing.|یکی از فایل‌های لازم مدل پیدا نشد.|أحد ملفات النموذج المطلوبة مفقود.
The file does not match this model version.|فایل با این نسخهٔ مدل مطابقت ندارد.|الملف لا يطابق إصدار هذا النموذج.
Preparing local model|در حال آماده‌سازی مدل محلی|جارٍ إعداد النموذج المحلي
Finishing model setup|در حال تکمیل آماده‌سازی مدل|جارٍ إكمال إعداد النموذج
Setup paused. Select the model to resume.|آماده‌سازی متوقف شد. برای ادامه مدل را دوباره انتخاب کنید.|توقف الإعداد مؤقتًا. اختر النموذج للمتابعة.
Model setup failed.|آماده‌سازی مدل ناموفق بود.|تعذّر إعداد النموذج.
Set up runtime|آماده‌سازی اجراگر|إعداد المشغّل
Local model|مدل محلی|نموذج محلي
Downloaded|دانلودشده|تم تنزيله
Record and transcribe on this computer.|صدا را ضبط کنید و روی همین دستگاه به متن تبدیل کنید.|سجّل الصوت وحوّله إلى نص على هذا الجهاز.
Persian|فارسی|الفارسية
Persian and English|فارسی و انگلیسی|الفارسية والإنجليزية
English|انگلیسی|الإنجليزية
Automatic|خودکار|تلقائي
Language|زبان|اللغة
Recognition language|زبان تشخیص|لغة التعرّف
25 languages including English|۲۵ زبان از جمله انگلیسی|٢٥ لغة منها الإنجليزية
Pause download|توقف دانلود|إيقاف التنزيل مؤقتًا
Open in Quick Input|باز کردن در ورودی سریع|فتح في الإدخال السريع
Use model|انتخاب مدل|استخدام النموذج
Selected|انتخاب شده|مُحدد
Transcript|متن تشخیص‌داده‌شده|النص المستخرج
Recording|در حال ضبط|جارٍ التسجيل
Recording and transcribing|در حال ضبط و تبدیل به متن|جارٍ التسجيل والتحويل إلى نص
Microphone level|سطح صدای میکروفون|مستوى الميكروفون
No microphone signal received. Check the input device and microphone access in Windows.|صدایی از میکروفون دریافت نشد. دستگاه ورودی و دسترسی میکروفون را در تنظیمات ویندوز بررسی کنید.|لم تصل إشارة من الميكروفون. تحقّق من جهاز الإدخال وإذن الميكروفون في إعدادات ويندوز.
Start recording|شروع ضبط|بدء التسجيل
Stop and transcribe|پایان ضبط و تبدیل به متن|إنهاء التسجيل وتحويله إلى نص
Choose a model to download.|یک مدل برای دانلود انتخاب کنید.|اختر نموذجًا لتنزيله.
Voice input requires the x64 version of RTL Terminal.|ورودی صوتی به نسخهٔ x64 ترمینال نیاز دارد.|يتطلب الإدخال الصوتي إصدار x64 من الطرفية.
Downloading model and CPU runtime|در حال دانلود مدل و اجراگر CPU|جارٍ تنزيل النموذج ومشغّل المعالج
Verifying download|در حال بررسی فایل‌های دانلودشده|جارٍ التحقق من التنزيل
Model is ready to record.|مدل برای ضبط آماده است.|النموذج جاهز للتسجيل.
Download paused. Select Download to resume.|دانلود متوقف شد. برای ادامه، دانلود را دوباره انتخاب کنید.|تم إيقاف التنزيل مؤقتًا. اختر تنزيل للمتابعة.
Download failed.|دانلود ناموفق بود.|تعذّر التنزيل.
The recording was too short.|مدت ضبط خیلی کوتاه بود.|مدة التسجيل قصيرة جدًا.
Transcribing on CPU|در حال تبدیل صدا به متن روی CPU|جارٍ تحويل الصوت إلى نص على المعالج
No speech was recognized.|گفتاری تشخیص داده نشد.|لم يتم التعرف على كلام.
Transcription failed.|تبدیل صدا به متن ناموفق بود.|تعذّر تحويل الصوت إلى نص.
The transcript is too long for Quick Input.|متن تشخیص‌داده‌شده برای ورودی سریع بیش از حد طولانی است.|النص المستخرج أطول مما يدعمه الإدخال السريع.
Compatibility profile|پروفایل سازگاری|ملف التوافق
Agents|ایجنت‌ها|الوكلاء
Refresh installation|بازخوانی نصب|تحديث معلومات التثبيت
Read local paths, versions and installation methods again.|مسیرها نسخه‌ها و روش نصب را دوباره از سیستم بخوان|إعادة قراءة المسارات والإصدارات وطرق التثبيت المحلية
Checked|بررسی شد|تم التحقق
Copy path|کپی مسیر|نسخ المسار
More|بیشتر|المزيد
Automatic updates are not supported in this WSL environment.|آپدیت خودکار در این محیط WSL پشتیبانی نمی‌شود|التحديث غير مدعوم في بيئة WSL هذه
The new version has not been confirmed in the WinGet channel.|نسخهٔ جدید هنوز در کانال WinGet تأیید نشده است|لم يتم تأكيد الإصدار الجديد في قناة WinGet
MiMo's upgrade command could not be verified. Refresh installation or follow the official instructions.|فرمان ارتقای MiMo تأیید نشد نصب را بازخوانی کنید یا راهنمای رسمی را ببینید|تعذر التحقق من أمر ترقية MiMo حدّث معلومات التثبيت أو اتبع التعليمات الرسمية
Update available, but this installation method has no verified updater. See Details.|آپدیت موجود است اما برای این روش نصب آپدیت‌کنندهٔ تأییدشده نداریم جزئیات را ببینید|يتوفر تحديث لكن لا توجد طريقة تحديث موثقة لهذا التثبيت راجع التفاصيل
Update available|به‌روزرسانی موجود است|يتوفر تحديث
Already up to date or update information is unavailable.|نسخه به‌روز است یا اطلاعات به‌روزرسانی در دسترس نیست|الإصدار محدث أو معلومات التحديث غير متاحة
Google's agentic coding terminal|ترمینال کدنویسی ایجنتی گوگل|طرفية البرمجة بالوكلاء من Google
Installed|نصب‌شده|مثبت
Installing|در حال نصب|جارٍ التثبيت
Updating|در حال به‌روزرسانی|جارٍ التحديث
Uninstalling|در حال حذف نصب|جارٍ إلغاء التثبيت
Verifying|در حال تأیید|جارٍ التحقق
Failed|ناموفق|فشلت
Cancelled|لغوشده|أُلغيت
Coding assistance in your terminal|دستیار کدنویسی در ترمینال|مساعدة برمجية في الطرفية
An agent for coding and development workflows|ایجنت کدنویسی و فرایندهای توسعه|وكيل للبرمجة وسير عمل التطوير
An open source coding agent for multiple models|ایجنت متن‌باز کدنویسی برای مدل‌های مختلف|وكيل برمجة مفتوح المصدر لعدة نماذج
An open source agent powered by Gemini|ایجنت متن‌باز مبتنی بر Gemini|وكيل مفتوح المصدر يعمل بواسطة Gemini
A terminal coding agent built on OpenCode|ایجنت کدنویسی ترمینال مبتنی بر OpenCode|وكيل برمجة للطرفية مبني على OpenCode
AI Agents|ایجنت‌های هوش مصنوعی|وكلاء الذكاء الاصطناعي
Manage coding agents. Commands run in real terminal tabs; no credentials are read.|مدیریت ایجنت‌های کدنویسی فرمان‌ها در تب واقعی ترمینال اجرا می‌شوند و اطلاعات ورود خوانده نمی‌شود|إدارة وكلاء البرمجة تنفذ الأوامر في علامات تبويب الطرفية دون قراءة بيانات الاعتماد
Detect in WSL|شناسایی در WSL|اكتشاف في WSL
Detecting agents...|در حال شناسایی ایجنت‌ها|جارٍ اكتشاف الوكلاء
Enter a valid WSL distribution name.|نام معتبر توزیع WSL را وارد کنید|أدخل اسم توزيعة WSL صالحاً
Ready. Green means the executable was verified, not that authentication is configured.|آماده رنگ سبز نشان‌دهندهٔ اجرای تأییدشده است و به معنی تنظیم ورود نیست|جاهز يشير اللون الأخضر إلى التحقق من التنفيذ وليس إعداد المصادقة
NotInstalled|نصب نشده|غير مثبت
UpdateAvailable|نسخهٔ جدید موجود است|تحديث متاح
Unavailable|در دسترس نیست|غير متاح
Install|نصب|تثبيت
Update|به‌روزرسانی|تحديث
Launch|اجرا|تشغيل
Uninstall|حذف نصب|إلغاء التثبيت
Reinstall|نصب مجدد|إعادة التثبيت
Run Command|اجرای فرمان|تنفيذ الأمر
Check updates|بررسی به‌روزرسانی|التحقق من التحديثات
Locate executable|انتخاب فایل اجرایی|تحديد الملف التنفيذي
Version unavailable|نسخه قابل تشخیص نیست|الإصدار غير متاح
This operation requires a verified installation method and supported environment. See Details.|این عملیات به روش نصب تأییدشده و محیط پشتیبانی‌شده نیاز دارد جزئیات را ببینید|تتطلب العملية طريقة تثبيت موثقة وبيئة مدعومة راجع التفاصيل
Unknown installation methods are launch-only. WSL detection starts only when explicitly requested.|برای روش‌های نصب نامشخص فقط اجرا مجاز است شناسایی WSL فقط با درخواست شما آغاز می‌شود|طرق التثبيت غير المعروفة تسمح بالتشغيل فقط يبدأ اكتشاف WSL عند الطلب فقط
Operation verified.|عملیات تأیید شد|تم التحقق من العملية
Cancelled. Installation state was refreshed.|لغو شد وضعیت نصب دوباره بررسی شد|أُلغيت العملية وتم تحديث حالة التثبيت
Operation failed or could not be verified. Review the terminal output.|عملیات ناموفق بود یا قابل تأیید نیست خروجی ترمینال را بررسی کنید|فشلت العملية أو تعذر التحقق منها راجع خرج الطرفية
AI Agents encountered an error. Refresh or reopen this tab.|خطایی در بخش ایجنت‌ها رخ داد این تب را بازخوانی یا دوباره باز کنید|حدث خطأ في صفحة الوكلاء حدّث علامة التبويب أو أعد فتحها
AI Agents could not be opened. Other terminals are unaffected.|بازکردن ایجنت‌ها ممکن نشد سایر ترمینال‌ها فعال می‌مانند|تعذر فتح الوكلاء ولا تتأثر الطرفيات الأخرى
Stop the running operation and close this tab?|عملیات در حال اجرا متوقف و این تب بسته شود؟|هل تريد إيقاف العملية وإغلاق علامة التبويب؟
Update information unavailable. Existing installation state was preserved.|اطلاعات به‌روزرسانی در دسترس نیست وضعیت نصب قبلی حفظ شد|معلومات التحديث غير متاحة تم الاحتفاظ بحالة التثبيت
Voice mode|حالت صوتی|الوضع الصوتي
Show the microphone and enable voice typing|نمایش میکروفون و فعال‌کردن تایپ صوتی|إظهار الميكروفون وتفعيل الكتابة الصوتية
Open recent directories|بازکردن پوشه‌های اخیر|فتح المجلدات الأخيرة
Smart mode|حالت هوشمند|الوضع الذكي
Always open a new tab|همیشه تب جدید بساز|فتح علامة تبويب جديدة دائماً
Always use the current tab|همیشه در تب فعلی|استخدام علامة التبويب الحالية دائماً
Smart mode reuses an untouched tab. After any terminal input, it opens a new tab. In a split tab, only the active pane is replaced.|حالت هوشمند از تب استفاده‌نشده استفاده می‌کند و پس از هر ورودی تب جدید باز می‌کند در حالت اسپلیت فقط پنل فعال جایگزین می‌شود|يستخدم الوضع الذكي علامة التبويب غير المستخدمة ويفتح علامة جديدة بعد أي إدخال في الطرفية وفي العرض المقسّم يُستبدل الجزء النشط فقط
Replace the current terminal?|آیا ترمینال فعلی جایگزین شود؟|هل تريد استبدال الطرفية الحالية؟
This tab has received input. Replacing the active pane closes its running session.|در این تب ورودی ثبت شده است جایگزینی پنل فعال نشست در حال اجرای آن را می‌بندد|تلقّت علامة التبويب إدخالاً استبدال الجزء النشط يغلق جلسته الحالية
No|خیر|لا
New tab|تب جدید|علامة تبويب جديدة
Move tab|انتقال تب|نقل علامة التبويب
Stop macro recording or playback before replacing this terminal.|پیش از جایگزینی ترمینال ضبط یا اجرای ماکرو را متوقف کنید|أوقف تسجيل الماكرو أو تشغيله قبل استبدال الطرفية
Stop macro recording or playback before moving this tab.|پیش از انتقال تب ضبط یا اجرای ماکرو را متوقف کنید|أوقف تسجيل الماكرو أو تشغيله قبل نقل علامة التبويب
Terminal bell|زنگ ترمینال|جرس الطرفية
Play a sound|پخش صدا|تشغيل صوت
Only when the window is inactive|فقط وقتی پنجره فعال نیست|فقط عندما تكون النافذة غير نشطة
Bell sound|صدای زنگ|صوت الجرس
Notification sound|صدای اعلان|صوت الإشعار
Information sound|صدای اطلاعات|صوت المعلومات
Warning sound|صدای هشدار|صوت التحذير
Error sound|صدای خطا|صوت الخطأ
Test sound|تست صدا|اختبار الصوت
Scroll tabs left|پیمایش تب‌ها به چپ|تمرير علامات التبويب لليسار
Scroll tabs right|پیمایش تب‌ها به راست|تمرير علامات التبويب لليمين
Close terminal|بستن ترمینال|إغلاق الطرفية
Do you want to close all tabs?|آیا می‌خواهید همهٔ تب‌ها را ببندید؟|هل تريد إغلاق جميع علامات التبويب؟
{0} tabs will be closed.|{0} تب بسته خواهد شد.|سيتم إغلاق {0} علامات تبويب.
Yes|بله|نعم
_File|_فایل|_ملف
_Edit|_ویرایش|_تحرير
_View|_نمایش|_عرض
_Tools|_ابزارها|_أدوات
_Help|_راهنما|_مساعدة
LANGUAGE|زبان|اللغة
_Guide|_راهنما|_الدليل
Keyboard shortcuts|کلیدهای میانبر|اختصارات لوحة المفاتيح
_About Rtl Terminal|_دربارهٔ Rtl Terminal|_حول Rtl Terminal
Check for _updates...|بررسی _به‌روزرسانی…|التحقق من _التحديثات…
Checking for updates...|در حال بررسی به‌روزرسانی…|جارٍ التحقق من التحديثات…
Check for updates|بررسی به‌روزرسانی|التحقق من التحديثات
_Open current directory in Explorer|_بازکردن پوشهٔ فعلی در اکسپلورر|_فتح المجلد الحالي في المستكشف
Open _directory...|بازکردن _پوشه…|فتح _مجلد…
Browse for a directory...|انتخاب پوشه از این کامپیوتر…|استعراض مجلد...
Browse...|مرور…|استعراض…
_Last directories|_پوشه‌های اخیر|_المجلدات الأخيرة
_Export session...|_خروجی‌گرفتن از جلسه…|_تصدير الجلسة…
E_xit|_خروج|_خروج
_Settings...|_تنظیمات…|_الإعدادات…
_Split pane|_تقسیم پنل|_تقسيم الجزء
Show _tab side by side|نمایش _تب در کنار تب فعلی|عرض _علامة تبويب بجوار الحالية
_Move pane to a new tab|_انتقال پنل به تب جدید|_نقل الجزء إلى علامة جديدة
Close _pane|_بستن پنل|_إغلاق الجزء
_Smart RTL|_راست‌به‌چپ هوشمند|_اتجاه RTL الذكي
Row RTL|سطر راست‌به‌چپ|اتجاه السطر RTL
_Theme...|_تم…|_المظهر…
_Macros|_ماکروها|_وحدات الماكرو
_Start recording|_شروع ضبط|_بدء التسجيل
_Stop recording...|_پایان ضبط…|_إيقاف التسجيل…
Stop playback|پایان اجرا|إنهاء التشغيل
_Run|_اجرا|_تشغيل
_Manage recorded macros...|_مدیریت ماکروهای ضبط‌شده…|_إدارة الماكرو المسجّل…
Macro _settings...|_تنظیمات ماکرو…|_إعدادات الماكرو…
Add _Open in RtlTerminal|افزودن «_بازکردن در RtlTerminal»|إضافة «_فتح في RtlTerminal»
Remove _Open in RtlTerminal|حذف «_بازکردن در RtlTerminal»|إزالة «_فتح في RtlTerminal»
_Copy|_کپی|_نسخ
_Paste|_چسباندن|_لصق
Select _all|انتخاب _همه|تحديد _الكل
Split pane|تقسیم پنل|تقسيم الجزء
Split tab|تقسیم تب|تقسيم علامة التبويب
Close pane|بستن پنل|إغلاق الجزء
Close tab|بستن تب|إغلاق علامة التبويب
Move pane to a new tab|انتقال پنل به تب جدید|نقل الجزء إلى علامة جديدة
Show side by side with the current tab|نمایش در کنار تب فعلی|العرض بجوار علامة التبويب الحالية
Color...|رنگ…|اللون…
Custom color...|رنگ دلخواه…|لون مخصص…
Reset color|بازنشانی رنگ|إعادة تعيين اللون
No other tabs|تب دیگری وجود ندارد|لا توجد علامات أخرى
No recent directories|پوشهٔ اخیری وجود ندارد|لا توجد مجلدات حديثة
Manage history…|مدیریت تاریخچه…|إدارة السجل…
More… ({0} directories)|بیشتر… ({0} پوشه)|المزيد… ({0} مجلد)
Settings|تنظیمات|الإعدادات
General|عمومی|عام
Automatically hide the menu bar|مخفی شدن خودکار منو|إخفاء شريط القوائم تلقائيًا
Hide the tab bar with the menu|مخفی شدن نوار تب‌ها همراه منو|إخفاء شريط علامات التبويب مع القائمة
Show menu bar|نمایش نوار منو|إظهار شريط القوائم
Show menu bar (Left Alt)|نمایش نوار منو (Alt چپ)|إظهار شريط القوائم (Alt الأيسر)
Startup directory|پوشهٔ شروع|مجلد بدء التشغيل
User folder only|فقط پوشهٔ کاربر|مجلد المستخدم فقط
Last visited directory|آخرین مسیر بازدیدشده|آخر مجلد تمت زيارته
Choose a directory at startup|انتخاب مسیر هنگام شروع|اختر مجلدًا عند بدء التشغيل
Show folder chooser only at startup|نمایش انتخاب پوشه فقط هنگام شروع برنامه|عرض اختيار المجلد عند بدء التشغيل فقط
Applies when you launch Rtl Terminal without a specific folder.|برای اجرای RTL Terminal بدون تعیین پوشهٔ مشخص اعمال می‌شود.|يُطبّق عند تشغيل RTL Terminal دون تحديد مجلد.
Which directory would you like to open?|کدام مسیر را می‌خواهید باز کنید؟|أي مجلد تريد فتحه؟
Stay in the user folder|در پوشهٔ کاربر بمان|البقاء في مجلد المستخدم
Close directory suggestions|بستن پیشنهادهای مسیر|إغلاق اقتراحات المجلدات
Press Alt or hover at the top edge of the terminal to show the menu.|برای نمایش منو، Alt را بزنید یا نشانگر را روی لبهٔ بالای ترمینال نگه دارید.|اضغط على Alt أو مرّر المؤشر فوق الحافة العلوية للطرفية لعرض القائمة.
Theme|تم|المظهر
History|تاریخچه|السجل
Macros|ماکروها|الماكرو
Standard fonts|فونت‌های پیشنهادی|الخطوط المقترحة
Built-in and recommended terminal fonts.|فونت‌های داخلی و پیشنهادی ترمینال.|خطوط الطرفية المضمّنة والمقترحة.
All fonts|همهٔ فونت‌ها|كل الخطوط
All installed fonts|همهٔ فونت‌های نصب‌شده|كل الخطوط المثبتة
Recommended fonts for CMD, PowerShell, terminals and coding that are installed on this Windows.|فونت‌های پیشنهادی نصب‌شده برای ترمینال و برنامه‌نویسی.|خطوط الطرفية والبرمجة المقترحة المثبتة على Windows.
Size|اندازه|الحجم
Bold|ضخیم|عريض
Italic|ایتالیک|مائل
History lines|تعداد سطرهای سابقه|عدد أسطر السجل
Fonts|فونت‌ها|الخطوط
Enter 0 to 50,000 lines. 0 disables scrollback.|عددی از ۰ تا ۵۰٬۰۰۰ وارد کنید. ۰ نگهداری سابقه را غیرفعال می‌کند.|أدخل عدداً من ٠ إلى ٥٠٬٠٠٠. القيمة ٠ تعطّل سجل التمرير.
Maximum number of previous terminal lines kept in memory|حداکثر سطرهای قبلی نگه‌داری‌شده در حافظه|الحد الأقصى لأسطر الطرفية السابقة في الذاكرة
Larger history uses more memory and may make scrolling slower.|سابقهٔ بزرگ‌تر حافظهٔ بیشتری مصرف می‌کند و ممکن است اسکرول را کند کند.|السجل الأكبر يستهلك ذاكرة أكثر وقد يبطئ التمرير.
HTML preview range|محدودهٔ پیش‌نمایش HTML|نطاق معاينة HTML
Current page only|فقط صفحهٔ فعلی|الصفحة الحالية فقط
Two pages before the current view through the end|از دو صفحه قبل از نمای فعلی تا انتها|من صفحتين قبل العرض الحالي حتى النهاية
Entire available history|تمام سابقهٔ موجود|كل السجل المتاح
Pane keyboard shortcuts|میان‌برهای پنل|اختصارات الأجزاء
Ctrl+Shift+D — Open a new pane|Ctrl+Shift+D — بازکردن پنل جدید|Ctrl+Shift+D — فتح جزء جديد
Ctrl+Shift+Left / Right — Switch panes|Ctrl+Shift+Left / Right — جابه‌جایی بین پنل‌ها|Ctrl+Shift+Left / Right — التنقل بين الأجزاء
Ctrl+Shift+W — Close the active pane (or its last tab)|Ctrl+Shift+W — بستن پنل فعال یا آخرین تب آن|Ctrl+Shift+W — إغلاق الجزء النشط أو علامته الأخيرة
Disabled shortcuts are passed to the terminal. Ctrl+W is always passed through.|میان‌برهای غیرفعال به ترمینال ارسال می‌شوند. Ctrl+W همیشه ارسال می‌شود.|تُرسل الاختصارات المعطّلة إلى الطرفية. يُرسل Ctrl+W دائماً.
Apply|اعمال|تطبيق
Cancel|لغو|إلغاء
Save|ذخیره|حفظ
Close|بستن|إغلاق
Continue|ادامه|متابعة
Name|نام|الاسم
Preview|پیش‌نمایش|معاينة
Choose your theme|تم را انتخاب کنید|اختر المظهر
Use ↑ and ↓ to preview. Changes apply to all terminals only when you choose Apply.|برای پیش‌نمایش از ↑ و ↓ استفاده کنید. با «اعمال»، تم در همهٔ ترمینال‌ها اعمال می‌شود.|استخدم ↑ و↓ للمعاينة. تُطبّق التغييرات على كل الطرفيات عند اختيار «تطبيق».
Your tabs, panes and terminal output stay unchanged while you preview.|هنگام پیش‌نمایش، تب‌ها، پنل‌ها و خروجی ترمینال تغییر نمی‌کنند.|تبقى علامات التبويب والأجزاء ومخرجات الطرفية كما هي أثناء المعاينة.
Color themes|تم‌های رنگی|المظاهر اللونية
Directory history|تاریخچهٔ پوشه‌ها|سجل المجلدات
Search directories or shells|جست‌وجوی پوشه یا شل|البحث عن مجلد أو صدفة
Search directories or shell names|جست‌وجوی مسیر یا نام شل|البحث في المسارات وأسماء الصدفات
Search directory history|جست‌وجوی تاریخچهٔ پوشه‌ها|البحث في سجل المجلدات
Last visited|آخرین ورود|آخر زيارة
First visit|اولین ورود|أول زيارة
Last visit|آخرین ورود|آخر زيارة
History is on|ثبت تاریخچه فعال است|تسجيل السجل مفعّل
History is off|ثبت تاریخچه غیرفعال است|تسجيل السجل معطّل
No directories recorded yet.|هنوز پوشه‌ای ثبت نشده است.|لم تُسجّل مجلدات بعد.
No matching directories.|پوشه‌ای مطابق جست‌وجو پیدا نشد.|لا توجد مجلدات مطابقة.
Clear history|پاک‌سازی تاریخچه|مسح السجل
Open terminal|بازکردن ترمینال|فتح الطرفية
Remember visited directories|ثبت پوشه‌های بازدیدشده|تذكّر المجلدات التي تمت زيارتها
Time unavailable (imported)|زمان ثبت نشده (منتقل‌شده)|الوقت غير متاح (مستورد)
Unknown|نامشخص|غير معروف
Clear all recorded directories? New visits will still be recorded while history is enabled.|همهٔ مسیرهای ثبت‌شده پاک شوند؟ تا زمانی که ثبت فعال است، ورودهای جدید ثبت می‌شوند.|هل تريد مسح كل المجلدات المسجّلة؟ ستُسجّل الزيارات الجديدة ما دام التسجيل مفعّلاً.
Clear directory history|پاک‌سازی تاریخچهٔ پوشه‌ها|مسح سجل المجلدات
Unable to clear directory history. Please try again.|پاک‌سازی تاریخچه ممکن نشد. دوباره تلاش کنید.|تعذّر مسح السجل. حاول مرة أخرى.
This directory is currently unavailable.|این پوشه اکنون در دسترس نیست.|هذا المجلد غير متاح حالياً.
Default recording mode|حالت پیش‌فرض ضبط|وضع التسجيل الافتراضي
Interactive — wait for terminal prompts|تعاملی — انتظار برای اعلان ترمینال|تفاعلي — انتظار مطالبات الطرفية
Timed — reproduce recorded delays|زمانی — اجرای فاصله‌های زمانی ضبط‌شده|زمني — إعادة التأخيرات المسجّلة
Prompt timeout in seconds (5–600)|مهلت انتظار اعلان به ثانیه (۵ تا ۶۰۰)|مهلة انتظار المطالبة بالثواني (5–600)
Enable macro shortcuts (Ctrl+Shift+Alt+1–9)|فعال‌کردن میان‌برهای ماکرو (Ctrl+Shift+Alt+1–9)|تفعيل اختصارات الماكرو (Ctrl+Shift+Alt+1–9)
Playback shortcuts: Ctrl+Shift+Alt+P (pause), Ctrl+Shift+Alt+End (stop)|میان‌بر اجرا: Ctrl+Shift+Alt+P برای مکث، Ctrl+Shift+Alt+End برای پایان|اختصارات التشغيل: Ctrl+Shift+Alt+P للإيقاف المؤقت، Ctrl+Shift+Alt+End للإنهاء
Record terminal keys|ضبط کلیدهای ترمینال|تسجيل مفاتيح الطرفية
Control combinations, including Ctrl+C / Ctrl+D / Ctrl+Z|ترکیب‌های کنترلی، شامل Ctrl+C / Ctrl+D / Ctrl+Z|تركيبات التحكم، ومنها Ctrl+C / Ctrl+D / Ctrl+Z
Navigation and editing keys (arrows, Tab, Escape, Backspace…)|کلیدهای جابه‌جایی و ویرایش (جهت‌ها، Tab، Escape، Backspace…)|مفاتيح التنقل والتحرير (الأسهم، Tab، Escape، Backspace…)
Function keys F1–F12|کلیدهای تابع F1–F12|مفاتيح الوظائف F1–F12
Exclude combinations (separate with ;), for example: Ctrl+L; F5|استثناها (جداسازی با ;)؛ مانند Ctrl+L; F5|الاستثناءات (افصل بـ ;)؛ مثال: Ctrl+L; F5
Sensitive inputs|ورودی‌های حساس|المدخلات الحساسة
Detect password prompts, masked input and unconfirmed input echo|تشخیص اعلان رمز، ورودی پوشیده و بازتاب تأییدنشده|اكتشاف مطالبات كلمات المرور والإدخال المخفي والصدى غير المؤكد
Do not store sensitive values; ask when running the macro|مقادیر حساس ذخیره نشوند؛ هنگام اجرا پرسیده شوند|عدم تخزين القيم الحساسة؛ طلبها عند تشغيل الماكرو
Prompt timeout must be between 5 and 600 seconds.|مهلت انتظار باید بین ۵ و ۶۰۰ ثانیه باشد.|يجب أن تكون المهلة بين 5 و600 ثانية.
Use key names such as Ctrl+L; Shift+Tab; F5. Separate combinations with semicolons.|از نام‌هایی مانند Ctrl+L; Shift+Tab; F5 استفاده کنید و با ; جدا کنید.|استخدم أسماء مثل Ctrl+L; Shift+Tab; F5 وافصل بينها بفاصلة منقوطة.
Macro|ماکرو|الماكرو
Edit macro|ویرایش ماکرو|تحرير الماكرو
Recorded macros|ماکروهای ضبط‌شده|وحدات الماكرو المسجّلة
Search by name|جست‌وجو با نام|البحث بالاسم
Run|اجرا|تشغيل
Step through|اجرای مرحله‌ای|التنفيذ خطوة بخطوة
Edit / password…|ویرایش / رمز…|تحرير / كلمة المرور…
Delete|حذف|حذف
No recorded macros|ماکرویی ضبط نشده است|لا توجد وحدات ماكرو مسجّلة
Unable to read macros — open Manage|خواندن ماکروها ممکن نیست — مدیریت را باز کنید|تعذّرت قراءة الماكرو — افتح الإدارة
Macro protection and shortcut|حفاظت و میان‌بر ماکرو|حماية الماكرو واختصاره
Independent file password (optional)|رمز مستقل فایل (اختیاری)|كلمة مرور مستقلة للملف (اختيارية)
Confirm password|تکرار رمز|تأكيد كلمة المرور
Ctrl+Shift+Alt + number|Ctrl+Shift+Alt + عدد|Ctrl+Shift+Alt + رقم
Input (hidden until you choose to edit)|ورودی (تا زمان انتخاب ویرایش پوشیده است)|الإدخال (مخفي حتى تختار تحريره)
Reveal / edit input|نمایش / ویرایش ورودی|إظهار / تحرير الإدخال
Run this step|شرط اجرای این مرحله|شرط تشغيل هذه الخطوة
Expected prompt (logical terminal text)|اعلان مورد انتظار (متن منطقی ترمینال)|المطالبة المتوقعة (النص المنطقي للطرفية)
Delay in milliseconds|تأخیر به میلی‌ثانیه|التأخير بالمللي ثانية
Sensitivity|حساس‌بودن ورودی|حساسية الإدخال
Auto|خودکار|تلقائي
Sensitive|حساس|حساس
Normal|معمولی|عادي
Advanced: runtime input / variable|پیشرفته: ورودی زمان اجرا / متغیر|متقدم: إدخال وقت التشغيل / متغير
Ask for a value when this step runs|هنگام اجرای این مرحله، مقدار پرسیده شود|طلب قيمة عند تشغيل هذه الخطوة
Optional variable / input label|نام متغیر / ورودی (اختیاری)|اسم المتغير / الإدخال (اختياري)
Send Enter after the runtime answer|پس از پاسخ زمان اجرا، Enter ارسال شود|إرسال Enter بعد إجابة وقت التشغيل
The whole input of this step becomes the variable. Other text is never interpreted as a template.|کل ورودی این مرحله متغیر می‌شود. متن‌های دیگر به‌عنوان الگو تفسیر نمی‌شوند.|يصبح إدخال هذه الخطوة بالكامل متغيراً. لا تُفسّر النصوص الأخرى كقالب.
Sensitive values will be removed on save and requested when running.|مقادیر حساس هنگام ذخیره حذف و هنگام اجرا پرسیده می‌شوند.|تُحذف القيم الحساسة عند الحفظ وتُطلب أثناء التشغيل.
Sensitive values are stored encrypted. Enable asking at runtime to avoid storing this value.|مقادیر حساس رمزگذاری‌شده ذخیره می‌شوند. برای ذخیره‌نشدن، پرسش هنگام اجرا را فعال کنید.|تُخزّن القيم الحساسة مشفّرة. فعّل طلبها وقت التشغيل لمنع تخزينها.
No automatic sensitivity signal. You can mark this input manually.|نشانهٔ خودکاری یافت نشد. می‌توانید ورودی را دستی حساس علامت بزنید.|لم تُكتشف إشارة تلقائية. يمكنك تحديد حساسية الإدخال يدوياً.
Original recording behavior|رفتار ضبط اصلی|سلوك التسجيل الأصلي
Wait for prompt|انتظار برای اعلان|انتظار المطالبة
After a delay|پس از تأخیر|بعد تأخير
Immediately|بلافاصله|فوراً
+ Text|+ متن|+ نص
+ Key|+ کلید|+ مفتاح
Duplicate|تکثیر|تكرار
None|هیچ‌کدام|بلا
Input|ورودی|إدخال
Key|کلید|مفتاح
Ask when running|پرسیدن هنگام اجرا|الطلب عند التشغيل
{0} characters (hidden)|{0} نویسه (پوشیده)|{0} حرف (مخفي)
Step {0} · {1}|مرحلهٔ {0} · {1}|الخطوة {0} · {1}
Step {0} needs review|مرحلهٔ {0} نیاز به بررسی دارد|الخطوة {0} تحتاج إلى مراجعة
Delay must be a number between 0 and 86400000.|تأخیر باید عددی بین ۰ و ۸۶۴۰۰۰۰۰ باشد.|يجب أن يكون التأخير رقماً بين 0 و86400000.
Choose a valid terminal key combination.|ترکیب کلید معتبر انتخاب کنید.|اختر تركيبة مفاتيح صالحة للطرفية.
Enter a name.|نام را وارد کنید.|أدخل اسماً.
Passwords do not match.|رمزها یکسان نیستند.|كلمتا المرور غير متطابقتين.
This shortcut belongs to another macro.|این میان‌بر متعلق به ماکروی دیگری است.|هذا الاختصار مخصص لماكرو آخر.
Input for this step|ورودی این مرحله|إدخال هذه الخطوة
Sensitive input|ورودی حساس|إدخال حساس
Macro input|ورودی ماکرو|إدخال الماكرو
Used only for this run. Cancel stops the macro.|فقط در همین اجرا استفاده می‌شود. لغو، اجرا را پایان می‌دهد.|يُستخدم لهذا التشغيل فقط. الإلغاء ينهي الماكرو.
The expected prompt did not arrive. No further input was sent. The server may still be running.|اعلان مورد انتظار نرسید. ورودی دیگری ارسال نشد. ممکن است سرور همچنان در حال اجرا باشد.|لم تصل المطالبة المتوقعة. لم يُرسل إدخال آخر. قد يظل الخادم يعمل.
Expected prompt (edit for this run only)|اعلان مورد انتظار (ویرایش فقط برای همین اجرا)|المطالبة المتوقعة (تحرير لهذا التشغيل فقط)
Wait again|انتظار مجدد|الانتظار مجدداً
End run|پایان اجرا|إنهاء التشغيل
Enter a prompt to wait for.|اعلان مورد انتظار را وارد کنید.|أدخل مطالبة لانتظارها.
Macro recording|ضبط ماکرو|تسجيل الماكرو
Save macro|ذخیرهٔ ماکرو|حفظ الماكرو
Could not encrypt the macro.|رمزگذاری ماکرو ممکن نشد.|تعذّر تشفير الماكرو.
Incorrect password or damaged macro file.|رمز نادرست است یا فایل ماکرو آسیب دیده است.|كلمة المرور غير صحيحة أو ملف الماكرو تالف.
Macro stopped|اجرای ماکرو متوقف شد|توقف الماكرو
Unlocking macro…|در حال بازکردن ماکرو…|جارٍ فتح الماكرو…
▶ Running|▶ در حال اجرا|▶ قيد التشغيل
Ⅱ Paused|Ⅱ مکث‌شده|Ⅱ متوقف مؤقتاً
▶ One step|▶ اجرای یک مرحله|▶ تشغيل خطوة واحدة
● Recording · pane {0}|● در حال ضبط · پنل {0}|● جارٍ التسجيل · الجزء {0}
▶ Running · pane {0}|▶ در حال اجرا · پنل {0}|▶ قيد التشغيل · الجزء {0}
! Step {0} needs review|! مرحلهٔ {0} نیاز به بررسی دارد|! الخطوة {0} تحتاج إلى مراجعة
Ⅱ Paused · {0}|Ⅱ مکث‌شده · {0}|Ⅱ متوقف مؤقتاً · {0}
Delete '{0}'?|«{0}» حذف شود؟|حذف «{0}»؟
Delete macro|حذف ماکرو|حذف الماكرو
Recording stopped at its limit. Terminal input was still sent. You can save the captured steps.|ضبط به محدودیت رسید و متوقف شد. ورودی به ترمینال ارسال شد. می‌توانید مراحل ثبت‌شده را ذخیره کنید.|توقف التسجيل لبلوغ الحد. أُرسل الإدخال إلى الطرفية. يمكنك حفظ الخطوات المسجّلة.
Unable to read macro storage. A file may be damaged or belong to another Windows account.|خواندن ماکروها ممکن نیست. ممکن است فایل آسیب دیده یا متعلق به حساب دیگری باشد.|تعذّرت قراءة ملفات الماكرو. قد يكون ملف تالفاً أو تابعاً لحساب آخر.
A new update is available|به‌روزرسانی جدیدی موجود است|يتوفر تحديث جديد
Rtl Terminal update|به‌روزرسانی Rtl Terminal|تحديث Rtl Terminal
Open the official GitHub release page to download and install the update.|برای دریافت و نصب به‌روزرسانی، صفحهٔ رسمی انتشار گیت‌هاب را باز کنید.|افتح صفحة الإصدار الرسمية على GitHub لتنزيل التحديث وتثبيته.
Don't show this update again|این به‌روزرسانی دوباره نشان داده نشود|عدم إظهار هذا التحديث مجدداً
Not now|فعلاً نه|ليس الآن
Open update page|بازکردن صفحهٔ به‌روزرسانی|فتح صفحة التحديث
Installed: {0}    Available: {1}|نصب‌شده: {0}    موجود: {1}|المثبّت: {0}    المتاح: {1}
An update check is already in progress.|بررسی به‌روزرسانی در حال انجام است.|التحقق من التحديث جارٍ بالفعل.
Rtl Terminal {0} is up to date.|Rtl Terminal {0} به‌روز است.|Rtl Terminal {0} محدّث.
The clipboard is busy. Please try copying again.|کلیپ‌بورد مشغول است. دوباره کپی کنید.|الحافظة مشغولة. حاول النسخ مجدداً.
The clipboard is busy. Please try pasting again.|کلیپ‌بورد مشغول است. دوباره بچسبانید.|الحافظة مشغولة. حاول اللصق مجدداً.
Clipboard|کلیپ‌بورد|الحافظة
Paste|چسباندن|لصق
Drop|رهاکردن فایل|إفلات الملفات
Open link|بازکردن لینک|فتح الرابط
Open directory|بازکردن پوشه|فتح المجلد
HTML preview|پیش‌نمایش HTML|معاينة HTML
Preview this page in your browser|پیش‌نمایش این صفحه در مرورگر|معاينة هذه الصفحة في المتصفح
Dark mode|حالت تیره|الوضع الداكن
Switch to dark mode|تغییر به حالت تیره|التبديل إلى الوضع الداكن
Switch to Gruvbox Light|تغییر به Gruvbox Light|التبديل إلى Gruvbox Light
New terminal|ترمینال جدید|طرفية جديدة
New terminal (Ctrl+Shift+T)|ترمینال جدید (Ctrl+Shift+T)|طرفية جديدة (Ctrl+Shift+T)
Terminal profiles|پروفایل‌های ترمینال|ملفات تعريف الطرفية
Minimize|کوچک‌کردن|تصغير
Maximize / Restore|بزرگ‌کردن / بازگردانی|تكبير / استعادة
Maximize or restore|بزرگ‌کردن یا بازگردانی|تكبير أو استعادة
Close window|بستن پنجره|إغلاق النافذة
Macro status|وضعیت ماکرو|حالة الماكرو
Stop macro|پایان ماکرو|إنهاء الماكرو
Pause or resume macro|مکث یا ادامهٔ ماکرو|إيقاف الماكرو مؤقتاً أو متابعته
Run one macro step|اجرای یک مرحلهٔ ماکرو|تشغيل خطوة ماكرو واحدة
Run one step, then pause|اجرای یک مرحله و سپس مکث|تشغيل خطوة واحدة ثم الإيقاف المؤقت
Stop recording / pause playback|پایان ضبط / مکث اجرا|إنهاء التسجيل / إيقاف التشغيل مؤقتاً
Stop playback (Ctrl+Shift+Alt+End)|پایان اجرا (Ctrl+Shift+Alt+End)|إنهاء التشغيل (Ctrl+Shift+Alt+End)
Pause / resume (Ctrl+Shift+Alt+P)|مکث / ادامه (Ctrl+Shift+Alt+P)|إيقاف مؤقت / متابعة (Ctrl+Shift+Alt+P)
Smart RTL automatically handles Persian and mixed-direction text|راست‌به‌چپ هوشمند متن فارسی و ترکیبی را خودکار پردازش می‌کند|يعالج RTL الذكي النصوص الفارسية والمختلطة تلقائياً
Use right-to-left layout only for lines containing RTL letters|چیدمان راست‌به‌چپ فقط برای سطرهای دارای حروف راست‌به‌چپ|تطبيق اتجاه RTL فقط على الأسطر التي تحتوي حروفه
Force right-to-left direction and right alignment for every row, including full-screen applications. This may move application borders.|اعمال جهت و تراز راست‌به‌چپ به همهٔ سطرها، حتی برنامه‌های تمام‌صفحه؛ ممکن است کادرها جابه‌جا شوند.|فرض اتجاه ومحاذاة RTL على كل الأسطر، بما فيها تطبيقات ملء الشاشة؛ قد تتغير مواضع الحدود.
Export terminal session|خروجی‌گرفتن از جلسهٔ ترمینال|تصدير جلسة الطرفية
Please select a font.|یک فونت انتخاب کنید.|اختر خطاً.
There is not enough room for all panes. Enlarge the window and try again.|فضای کافی برای پنل‌ها وجود ندارد. پنجره را بزرگ‌تر کنید.|لا توجد مساحة كافية لكل الأجزاء. كبّر النافذة وحاول مجدداً.
{0} of {1} recent directories · {2}. Hover a row to see its first visit.|{0} از {1} پوشهٔ اخیر · {2}. زمان اولین ورود در راهنمای ردیف است.|{0} من {1} مجلد حديث · {2}. تظهر أول زيارة في تلميح الصف.
Keep up to 200 recently visited directories across tabs and split panes. File → Last directories shows the most recent 20. More opens the searchable history with visit dates.|تا ۲۰۰ پوشهٔ اخیر تب‌ها و اسپلیت‌ها نگه داشته می‌شود. File → Last directories بیست مسیر اخیر را نشان می‌دهد. «بیشتر» تاریخچهٔ قابل جست‌وجو همراه با زمان ورود را باز می‌کند.|يُحفظ حتى 200 مجلد حديث عبر علامات التبويب والأجزاء. تعرض File → Last directories آخر 20. يفتح «المزيد» سجلاً قابلاً للبحث مع أوقات الزيارة.
Turning history off stops recording new visits and keeps existing entries. Clear history from the directory history window to remove saved entries. Apply saves this preference.|غیرفعال‌کردن ثبت، ورودهای جدید را ثبت نمی‌کند و سابقهٔ موجود را نگه می‌دارد. برای حذف سابقه از پنجرهٔ تاریخچه استفاده کنید. «اعمال» این انتخاب را ذخیره می‌کند.|تعطيل التسجيل يوقف تسجيل الزيارات الجديدة ويحفظ السجل الحالي. امسح السجل من نافذة سجل المجلدات. يحفظ «تطبيق» هذا الخيار.
Applies when saving. Existing stored values are removed when you open and save that macro again. Detection is conservative, not guaranteed; review each step's sensitivity.|هنگام ذخیره اعمال می‌شود. مقادیر قدیمی با بازکردن و ذخیرهٔ مجدد همان ماکرو حذف می‌شوند. تشخیص محافظه‌کارانه و غیرقطعی است؛ حساس‌بودن مراحل را بررسی کنید.|يُطبّق عند الحفظ. تُحذف القيم القديمة عند فتح الماكرو وحفظه مجدداً. الاكتشاف احترازي وغير مضمون؛ راجع حساسية كل خطوة.
Files are encrypted for your Windows account. An independent macro password adds protection from other apps using that account. Runtime answers are never saved.|فایل‌ها برای حساب ویندوز شما رمزگذاری می‌شوند. رمز مستقل ماکرو حفاظت بیشتری در برابر برنامه‌های همان حساب ایجاد می‌کند. پاسخ‌های زمان اجرا ذخیره نمی‌شوند.|تُشفّر الملفات لحساب Windows. تضيف كلمة مرور مستقلة حماية من برامج الحساب نفسه. لا تُحفظ إجابات وقت التشغيل.
Interactive text waits for prompts; independent keys use their recorded delay. The editor lets you change either condition. A missing prompt pauses for review without repeating the previous command.|متن تعاملی منتظر اعلان می‌ماند؛ کلید مستقل از تأخیر ضبط‌شده استفاده می‌کند. شرط‌ها در ویرایشگر قابل تغییرند. نرسیدن اعلان باعث مکث برای بررسی می‌شود و فرمان قبلی تکرار نمی‌شود.|ينتظر النص التفاعلي المطالبة؛ تستخدم المفاتيح المستقلة التأخير المسجّل. يمكن تعديل الشرطين بالمحرر. غياب المطالبة يوقف التنفيذ للمراجعة دون تكرار الأمر السابق.
{0} · Select a numbered step to review its input and condition.|{0} · یک مرحله را برای بررسی ورودی و شرط اجرا انتخاب کنید.|{0} · اختر خطوة مرقّمة لمراجعة إدخالها وشرطها.
Interactive|تعاملی|تفاعلي
Timed|زمانی|زمني
Automatic detection: {0}|تشخیص خودکار: {0}|الاكتشاف التلقائي: {0}
Password or secret prompt|اعلان رمز یا اطلاعات محرمانه|مطالبة كلمة مرور أو بيانات سرية
Masked input detected|ورودی پوشیده تشخیص داده شد|اكتُشف إدخال مخفي
Input echo not confirmed — treated as sensitive|بازتاب ورودی تأیید نشد — حساس در نظر گرفته شد|لم يُؤكد صدى الإدخال — عومل كحساس
Windows protected|حفاظت حساب ویندوز|محمي بحساب Windows
Password protected|محافظت‌شده با رمز|محمي بكلمة مرور
file password|رمز فایل|كلمة مرور الملف
About Rtl Terminal|دربارهٔ Rtl Terminal|حول Rtl Terminal
Developer|توسعه‌دهنده|المطوّر
Add 'Open in RtlTerminal' to the folder context menu?|گزینهٔ «Open in RtlTerminal» به منوی راست‌کلیک پوشه‌ها اضافه شود؟|إضافة «Open in RtlTerminal» إلى قائمة سياق المجلدات؟
Could not change the folder context menu.|تغییر منوی راست‌کلیک انجام نشد.|تعذّر تغيير قائمة سياق المجلدات.
Could not add the folder context menu.|افزودن منوی راست‌کلیک انجام نشد.|تعذّرت إضافة قائمة سياق المجلدات.
Rtl Terminal could not check GitHub for updates.|بررسی به‌روزرسانی گیت‌هاب ممکن نشد.|تعذّر التحقق من تحديثات GitHub.
The update page could not be opened.|بازکردن صفحهٔ به‌روزرسانی ممکن نشد.|تعذّر فتح صفحة التحديث.
Export session|خروجی‌گرفتن از جلسه|تصدير الجلسة
There is no active terminal session to export.|جلسهٔ فعالی برای خروجی‌گرفتن وجود ندارد.|لا توجد جلسة نشطة لتصديرها.
Split terminals|تقسیم ترمینال‌ها|تقسيم الطرفيات
Invalid macro or recording is too large.|ماکرو نامعتبر است یا حجم ضبط بیش از حد است.|الماكرو غير صالح أو التسجيل كبير جداً.
Invalid macro step.|مرحلهٔ ماکرو نامعتبر است.|خطوة الماكرو غير صالحة.
Invalid macro.|ماکرو نامعتبر است.|الماكرو غير صالح.
Invalid macro file.|فایل ماکرو نامعتبر است.|ملف الماكرو غير صالح.
Unsupported macro file.|قالب فایل ماکرو پشتیبانی نمی‌شود.|ملف الماكرو غير مدعوم.
Invalid macro filename.|نام فایل ماکرو نامعتبر است.|اسم ملف الماكرو غير صالح.
The macro directory cannot be a symbolic link.|پوشهٔ ماکرو نمی‌تواند لینک نمادین باشد.|لا يمكن أن يكون مجلد الماكرو رابطاً رمزياً.
This macro shortcut is already assigned.|این میان‌بر قبلاً اختصاص داده شده است.|اختصار الماكرو مخصص بالفعل.
A password is required.|رمز لازم است.|كلمة المرور مطلوبة.
Macro metadata does not match.|مشخصات فایل ماکرو همخوانی ندارد.|بيانات الماكرو غير متطابقة.
The target terminal has closed.|ترمینال مقصد بسته شده است.|أُغلقت الطرفية المستهدفة.
A prompt is required.|اعلان مورد انتظار لازم است.|المطالبة مطلوبة.
Recording limit reached. Stop and save this recording.|ضبط به محدودیت رسید. ضبط را متوقف و ذخیره کنید.|بلغ التسجيل الحد. أوقف هذا التسجيل واحفظه.
Step {0} needs a prompt to wait for. Edit the prompt before saving.|مرحلهٔ {0} به اعلان مورد انتظار نیاز دارد. پیش از ذخیره، اعلان را ویرایش کنید.|تحتاج الخطوة {0} إلى مطالبة لانتظارها. حرّر المطالبة قبل الحفظ.
Step {0}: prompt was not detected. Nothing further was sent.|مرحلهٔ {0}: اعلان تشخیص داده نشد. ورودی دیگری ارسال نشد.|الخطوة {0}: لم تُكتشف المطالبة. لم يُرسل إدخال آخر.
Running as administrator|در حال اجرا با دسترسی مدیر|يعمل بصلاحيات المسؤول
Open current directory in Explorer|بازکردن پوشهٔ فعلی در اکسپلورر|فتح المجلد الحالي في المستكشف
Current directory is not available yet|پوشهٔ فعلی هنوز مشخص نیست|المجلد الحالي غير متاح بعد
The current directory is unavailable. Return to the shell prompt and try again.|پوشهٔ فعلی در دسترس نیست. به اعلان شل برگردید و دوباره تلاش کنید.|المجلد الحالي غير متاح. ارجع إلى مطالبة الصدفة وحاول مجدداً.
Tab name|نام تب|اسم علامة التبويب
Cancel rename|لغو تغییر نام|إلغاء إعادة التسمية
Find...|جست‌وجو…|بحث…
Previous match|تطابق قبلی|المطابقة السابقة
Next match|تطابق بعدی|المطابقة التالية
Match case|حساس به حروف بزرگ و کوچک|مطابقة حالة الأحرف
Close search|بستن جست‌وجو|إغلاق البحث
{0} of {1}|{0} از {1}|{0} من {1}
No results|نتیجه‌ای یافت نشد|لا توجد نتائج
Full screen|تمام‌صفحه|ملء الشاشة
Zoom in|بزرگ‌نمایی|تكبير
Zoom out|کوچک‌نمایی|تصغير
Reset zoom|بازنشانی بزرگ‌نمایی|إعادة تعيين الحجم
PowerShell 7|پاورشل ۷|PowerShell 7
Git Bash|گیت بش|Git Bash
Remove the selected installation? Settings and conversations will be preserved. Close running agent sessions first. Other installations are kept.|نصب انتخاب‌شده حذف شود؟ تنظیمات و گفتگوها حفظ می‌شوند. ابتدا نشست‌های فعال این ابزار را ببندید. نصب‌های دیگر باقی می‌مانند.|هل تريد إزالة التثبيت المحدد؟ سيتم الاحتفاظ بالإعدادات والمحادثات. أغلق جلسات الأداة النشطة أولاً. ستبقى التثبيتات الأخرى.
Removal requires a verified installation method. Reinstall is supported for npm installations only.|حذف به روش نصب تأییدشده نیاز دارد. نصب مجدد فقط برای نصب‌های npm پشتیبانی می‌شود.|تتطلب الإزالة طريقة تثبيت موثقة. إعادة التثبيت متاحة لتثبيتات npm فقط.
Doctor|عیب‌یابی|التشخيص
Diagnosing|در حال عیب‌یابی|جارٍ التشخيص
Run the agent's own diagnostics in a terminal tab.|اجرای عیب‌یابی خود ابزار در یک تب ترمینال|تشغيل تشخيص الأداة في علامة تبويب طرفية
Runs the agent's diagnostics. Review its output; completion does not mean all checks passed. No automatic fixes are requested.|عیب‌یابی ابزار اجرا می‌شود. خروجی را بررسی کنید؛ پایان اجرا به معنی موفقیت همه بررسی‌ها نیست. اصلاح خودکار درخواست نمی‌شود.|يُشغّل تشخيص الأداة. راجع المخرجات؛ انتهاء التنفيذ لا يعني نجاح جميع الفحوصات. لن تُطلب إصلاحات تلقائية.
Diagnostics cancelled. Review the terminal output.|عیب‌یابی لغو شد. خروجی ترمینال را بررسی کنید.|أُلغي التشخيص. راجع مخرجات الطرفية.
Diagnostics finished with exit code {0}. Review the terminal output for findings.|عیب‌یابی با کد خروج {0} پایان یافت. نتیجه بررسی‌ها را در ترمینال ببینید.|انتهى التشخيص برمز الخروج {0}. راجع نتائج الفحوصات في الطرفية.
Diagnostics could not complete. Review the terminal output.|عیب‌یابی کامل نشد. خروجی ترمینال را بررسی کنید.|تعذر إكمال التشخيص. راجع مخرجات الطرفية.
Launch Agent|اجرای ایجنت|تشغيل الوكيل
Last checked|آخرین بررسی|آخر فحص
Not installed|نصب نشده|غير مثبت
The selected agent installation is no longer available. Open Agents to refresh its installation.|نسخه انتخاب‌شده ابزار دیگر در دسترس نیست. برای بررسی دوباره صفحه ایجنت‌ها را باز کنید.|لم يعد تثبيت الوكيل المحدد متاحاً. افتح صفحة الوكلاء لتحديث معلومات التثبيت.
Agent launch could not be confirmed. Check the current terminal before trying again.|شروع ایجنت قابل تأیید نبود. پیش از تلاش دوباره ترمینال فعلی را بررسی کنید.|تعذر تأكيد تشغيل الوكيل. تحقق من الطرفية الحالية قبل المحاولة مجدداً.
The agent terminal could not be started.|ترمینال ایجنت راه‌اندازی نشد.|تعذر بدء طرفية الوكيل.
The agent could not be launched. Other terminals are unaffected.|ایجنت اجرا نشد. سایر ترمینال‌ها بدون تغییر باقی می‌مانند.|تعذر تشغيل الوكيل. لم تتأثر الطرفيات الأخرى.
AI Setup Doctor|پزشک تنظیمات هوش مصنوعی|فاحص إعداد الذكاء الاصطناعي
Diagnose runtimes, PATH, WSL, proxies, configs, and AI agent readiness|عیب‌یابی زمان‌های اجرا، PATH، WSL، پروکسی، پیکربندی و آمادگی ایجنت‌ها|تشخيص بيئات التشغيل وPATH وWSL والوكلاء والإعدادات وجاهزية أدوات الذكاء الاصطناعي
Quick Scan|اسکن سریع|فحص سريع
Deep Scan|اسکن عمیق|فحص عميق
Stop|توقف|إيقاف
Copy Diagnostic Report|کپی گزارش تشخیصی|نسخ تقرير التشخيص
Diagnostic Report|گزارش تشخیصی|تقرير التشخيص
Diagnostic Report Preview|پیش‌نمایش گزارش تشخیصی|معاينة تقرير التشخيص
Usernames, personal paths, and tokens are automatically redacted before copying.|نام کاربری، مسیرهای شخصی و توکن‌ها پیش از کپی به‌صورت خودکار حذف می‌شوند.|تُزال أسماء المستخدمين والمسارات الشخصية والرموز السرية تلقائياً قبل النسخ.
Diagnostic report copied to clipboard.|گزارش تشخیصی در کلیپ‌بورد کپی شد.|تم نسخ تقرير التشخيص إلى الحافظة.
All|همه|الكل
Issues|مشکلات|المشكلات
Passed|موفق|ناجح
Warning|هشدار|تحذير
Not checked|بررسی‌نشده|لم يُفحص
Not applicable|غیرمرتبط|غير منطبق
Checking|در حال بررسی|جارٍ الفحص
All Categories|همه دسته‌ها|جميع الفئات
System Environment|محیط سیستم‌عامل|بيئة النظام
Shell Environment|محیط شل‌ها|بيئة الأوامر
Development Runtimes|زمان‌های اجرا|بيئات التشغيل
Development Tools|ابزارهای توسعه|أدوات التطوير
Package Managers|مدیران بسته|مديرو الحزم
PATH & Environment|PATH و متغیرهای محیطی|PATH ومتغيرات البيئة
Dependencies|پیش‌نیازها|المتطلبات
Network|شبکه|الشبكة
Permissions|دسترسی‌ها|الأذونات
Configuration|پیکربندی|الإعدادات
RTL Terminal Integration|یکپارچگی RTL Terminal|تكامل RTL Terminal
Run Quick Scan or Deep Scan to inspect your AI environment.|برای بررسی محیط هوش مصنوعی، اسکن سریع یا اسکن عمیق را اجرا کنید.|شغّل الفحص السريع أو الفحص العميق لفحص بيئة الذكاء الاصطناعي.
Running Quick Scan...|در حال اجرای اسکن سریع…|جارٍ تشغيل الفحص السريع…
Running Deep Scan...|در حال اجرای اسکن عمیق…|جارٍ تشغيل الفحص العميق…
Scanning...|در حال اسکن…|جارٍ الفحص…
Quick Scan complete.|اسکن سریع کامل شد.|اكتمل الفحص السريع.
Deep Scan complete.|اسکن عمیق کامل شد.|اكتمل الفحص العميق.
Scan cancelled. Partial results are shown below.|اسکن لغو شد. نتایج جزئی در زیر نمایش داده می‌شوند.|تم إلغاء الفحص. النتائج الجزئية معروضة أدناه.
Scan cancelled.|اسکن لغو شد.|تم إلغاء الفحص.
No diagnostic items match the current filter.|هیچ مورد تشخیصی با فیلتر فعلی مطابقت ندارد.|لا توجد عناصر تشخيصية مطابقة للمرشح الحالي.
cached|از کش|مخزن مؤقتاً
cached · stale|از کش · قدیمی|مخزن مؤقتاً · قديم
Cached|کش‌شده|مخزن
Stale cache|کش قدیمی|تخزين قديم
Required|ضروری|مطلوب
Recommended|پیشنهادی|موصى به
Affected|تحت‌تأثیر|المتأثر
Impact|تأثیر|الأثر
Problem|مشکل|المشكلة
Solution|راهکار|الحل
Environment|محیط|البيئة
Recheck|بررسی مجدد|إعادة الفحص
Rechecked|بررسی مجدد انجام شد|تمت إعادة الفحص
Running repair command in terminal tab...|در حال اجرای فرمان اصلاحی در تب ترمینال…|جارٍ تشغيل أمر الإصلاح في علامة تبويب طرفية…
Repair command was cancelled. Diagnostics were rechecked.|فرمان اصلاحی لغو شد. بررسی مجدد انجام گردید.|تم إلغاء أمر الإصلاح وأُعيد التحقق.
Repair command finished. Diagnostics were rechecked and verified.|فرمان اصلاحی پایان یافت و بررسی مجدد انجام شد.|انتهى أمر الإصلاح وأُعيد الفحص والتحقق.
Repair command exited with code {0}. Review the terminal tab and diagnostic status.|فرمان اصلاحی با کد خروج {0} پایان یافت. تب ترمینال و وضعیت تشخیصی را بررسی کنید.|انتهى أمر الإصلاح برمز الخروج {0}. راجع علامة التبويب وحالة التشخيص.
Deep Scan will execute lightweight read-only probes inside WSL distribution '{0}', which starts it if currently stopped. Continue?|اسکن عمیق بررسی‌های سبک و فقط‌خواندنی را در توزیع WSL «{0}» اجرا می‌کند که در صورت خاموش‌بودن آن را روشن خواهد کرد. ادامه می‌دهید؟|سيُنفّذ الفحص العميق فحوصات خفيفة للقراءة فقط داخل توزيعة WSL «{0}» مما سيؤدي إلى تشغيلها إن كانت متوقفة. هل تريد المتابعة؟
Note: This action may require Administrator privileges if targeting protected system directories.|توجه: اگر مسیر هدف سیستمی و محافظت‌شده باشد، این عملیات ممکن است به دسترسی مدیر نیاز داشته باشد.|ملاحظة: قد يتطلب هذا الإجراء صلاحيات المسؤول إذا كان يستهدف مجلدات نظام محمية.
AI Setup Doctor could not be opened. Other terminals are unaffected.|بازکردن پزشک تنظیمات هوش مصنوعی ممکن نشد. سایر ترمینال‌ها بدون تغییر باقی می‌مانند.|تعذر فتح فاحص إعداد الذكاء الاصطناعي. لم تتأثر الطرفيات الأخرى.
AI Setup Doctor encountered an error. Refresh or reopen this tab.|پزشک تنظیمات هوش مصنوعی با خطا مواجه شد. صفحه را بازخوانی یا دوباره باز کنید.|واجه فاحص إعداد الذكاء الاصطناعي خطأً. أعد التحميل أو افتح علامة التبويب مجدداً.
Search...|جست‌وجو…|بحث…
""";
}
