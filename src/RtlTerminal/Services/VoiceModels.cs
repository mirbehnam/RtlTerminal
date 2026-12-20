using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Globalization;

namespace RtlTerminal;

internal sealed record VoiceModel(string Id, string Name, string LanguageLabel, string[] LanguageCodes,
    VoiceAsset[] Files, VoiceAsset Runtime, string[] Libraries,
    string[]? RecognitionLanguages = null, bool TinyAsr = false)
{
    internal long DownloadBytes => Files.Sum(file => file.Size) + Runtime.Size + VoiceModels.DesktopRuntime.Size;
    internal string[] RecognitionCodes => RecognitionLanguages ?? LanguageCodes;
}

internal static class VoiceModels
{
    // Unchanged Git blobs retain their hashes and existing installations.
    private const string TinyAsrSource = "https://raw.githubusercontent.com/mirbehnam/tinyasr/fcb04d3b46fde69a6f73461a75567f94d613f0f9/models/";
    // The linked upstream model release publishes each LFS object's SHA-256.
    private const string PublishedModelSource = "https://huggingface.co/TelegramMessenger/TinyASR/resolve/444b8ff30da9237f4b0e9532bf483d158dde40cb/models/";
    internal static readonly VoiceAsset DesktopRuntime = Asset(
        "https://download.microsoft.com/download/4/7/c/47c6134b-d61f-4024-83bd-b9c9ea951c25/",
        "Microsoft.VCLibs.x64.14.00.Desktop.appx", 6764349,
        "b56a9101f706f9d95f815f5b7fa6efbac972e86573d378b96a07cff5540c5961");
    private static readonly string[] DesktopLibraries =
        ["msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"];
    private static readonly (string Name, long Size, string Hash)[] DesktopRuntimeFiles =
    [
        ("msvcp140.dll", 563232, "6FDC2C6FC1362C317ED65AE331DDA329D4D03826FEB8D79D635EAF8BA49764BC"),
        ("msvcp140_1.dll", 25536, "6284349A2262B2329AA75AA8559980F9B2775DC5EC3A9E9ECDF55648AC7F625A"),
        ("vcomp140.dll", 186400, "2500C03A3A53BAA26A441BBD4E3DFEE77A512EAFA6061F3DFDD1CFD8AFD1EC94"),
        ("vcruntime140.dll", 109088, "D5A99B38807C3DF803876CE5F1E71DC43CD7AC2C882582387E550941BC99CD00"),
        ("vcruntime140_1.dll", 39360, "68F948EA61695F85FF24D249077E312ABB23267B3ADC43679D35D781E9AA0244")
    ];
    private static readonly VoiceAsset TinyAsrEngine = new("tinyasr.dll",
        new Uri("https://github.com/mirbehnam/tinyasr"), 1039360,
        "52a2854739c0ae7c0e099c01b3c2b046fd45d2b3b2310b81a2e6a94edec979f0");
    private static readonly VoiceAsset TinyAsrVad = Asset(TinyAsrSource, "silero_vad.onnx.gz", 1936861,
        "4f4fd094f7d05a852d037c5c190c91fd2c0b87047f4f788da63ad7322e7fbc13");
    internal static readonly VoiceAsset TinyLidEngine = new("tinylid.dll",
        new Uri("https://github.com/dkaraush/tinylid"), 167936,
        "f88f06ae703fac4fbd56e293e94f91d47a54a6376d88e1c0d7e07902a9fa0dc4");
    internal static readonly VoiceAsset TinyLidModelFile = Asset(PublishedModelSource, "tinylid.bin.gz", 3877996,
        "40237963d6012b31ac8a62a3efe887f0a1a1a07ed6dd99bf0b3e48b739029876");
    internal static string TinyLidPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RtlTerminal", "Voice", "tinylid", "tinylid.bin.gz");
    internal static readonly VoiceModel Persian = TinyAsrModel("en-fa", "Persian, English", 30111631,
        "026ec5da9f9eede7619f2c18e1fe2766a389dd6368f998572d2edc7cb9e36411", ["en", "fa"]);
    internal static readonly VoiceModel PersianOnly = PublishedTinyAsrModel("fa", "Persian", 35815690,
            "88dce8f9af55e337f325834222808017fe5764a35e5a8ac52375b4779808e71f", ["fa"]);
    internal static readonly VoiceModel Arabic = TinyAsrModel("ar", "Arabic (standard + 11 dialects)", 31288207,
        "5fe1ead077de58c3ad899b9ca8f25bf64797872ca8f8a380d41a8ed927e8cbb4",
        ["ar", "ar-EG", "ar-Levantine", "ar-Gulf", "ar-IQ", "ar-MA", "ar-DZ", "ar-TN", "ar-LY", "ar-SD", "ar-YE", "ar-MR"]);
    internal static readonly VoiceModel EnglishRussianUkrainian = TinyAsrModel("en-ru-uk", "English, Russian, Ukrainian",
        33400935, "5215d4e6c90b9c119f1267862d83833ba5b6ea9c28c5df4ebefe4265e26f2f53", ["en", "ru", "uk"]);
    internal static readonly VoiceModel EnglishSpanishItalianPortuguese = TinyAsrModel("en-es-it-pt",
        "English, Spanish, Italian, Portuguese", 32201841,
        "7f2dcfcf16abd076769291aff538afa48ae08697c1ec69b90c7b9896f28b2e20", ["en", "es", "it", "pt"]);
    internal static readonly VoiceModel EnglishKhmer = TinyAsrModel("en-km", "English, Khmer", 30127841,
        "3c967ecf85208ef859f8610084df306b844f01a82f072aeda1413f960774d590", ["en", "km"]);
    internal static readonly VoiceModel FrenchGerman = TinyAsrModel("fr-de", "French, German", 32274593,
        "bad824503ae2250abab9004e36e863746e540209e01200a2294314e185a6b226", ["fr", "de"]);
    internal static readonly VoiceModel Chinese = TinyAsrModel("zh", "Chinese (Simplified, Traditional)", 37248441,
        "5c381dab6ed388ac485c957835e3fe0d67edaebf00c98163b0666dabab478eea", ["zh-Hans", "zh-Hant"]);
    internal static readonly VoiceModel TurkishAzerbaijani = TinyAsrModel("tr-az", "Turkish, Azerbaijani", 31313514,
        "84120b4649fa4d0d44888ef149d03cac9e4cdfd895d3dd17739f07cc63c85f67", ["tr", "az"]);
    internal static readonly VoiceModel HindiMarathiUrdu = TinyAsrModel("hi-mr-ur", "Hindi, Marathi, Urdu", 31845599,
        "5f537351717b1770462a9d5b5c073e02a8f861b7610afcf517f7b7127cff3840",
        ["hi", "hi-Deva", "mr", "mr-Deva", "ur"]);
    internal static readonly VoiceModel PolishCzechSlovak = TinyAsrModel("pl-cs-sk", "Polish, Czech, Slovak", 31813790,
        "571550b959e5214de3d8426db75cf108eda63bb532795200c32f0838fbb91849", ["pl", "cs", "sk"]);
    internal static readonly VoiceModel SouthSlavic = TinyAsrModel("bg-sr-hr-bs-sl-mk",
        "Bulgarian, Serbian, Croatian, Bosnian, Slovenian, Macedonian", 36792926,
        "633afa5ce0d5f8395bf340c40d74135e8c688e9039d7a29b2f3793ceb1fe55a9",
        ["bg", "sr", "sr_latn", "hr", "bs", "sl", "mk"]);
    internal static readonly VoiceModel Korean = TinyAsrModel("ko", "Korean", 37771646,
        "90628502ceb88b0d06f7d47a0d01f2a2c5be7ff5df940050c8a58837396a24f0", ["ko"]);
    internal static readonly VoiceModel Vietnamese = TinyAsrModel("vi", "Vietnamese", 36794081,
        "3181dd5e2382c447fb09e204b90dd43f5cf93d44dab32ee20bb2b162cee139bb", ["vi"]);
    internal static readonly VoiceModel Germanic = TinyAsrModel("nl-sv-no-da-is-af",
        "Dutch, Swedish, Norwegian, Danish, Icelandic, Afrikaans", 38278216,
        "f3953e13b986071c11fc333ae6d9ca973fc0a67e9364fb5203e4ac7082e8d234",
        ["nl", "sv", "no-Bokmål", "no-Nynorsk", "da", "is", "af"]);
    internal static readonly VoiceModel Japanese = TinyAsrModel("ja", "Japanese (Standard, Hiragana, Katakana)", 38764152,
        "a45ae9ceefd835f445129186d305162ee40a2c7603b2c8bd762e4a51cbb303d7", ["ja", "ja-Hira", "ja-Kana"]);
    internal static readonly VoiceModel Hebrew = TinyAsrModel("he", "Hebrew", 37799563,
        "dcda824d137c690816796803af6dfccaab82beb3a1d9387e446803b12aa2d365", ["he"]);
    internal static readonly VoiceModel KazakhKyrgyz = PublishedTinyAsrModel("kk-ky", "Kazakh, Kyrgyz", 37766858,
            "9af0bc3bb49824d7c5e02a9f81118b19d5d8984af75479a8ab18e8e0ccc7bd12", ["kk", "ky"]);
    internal static readonly VoiceModel ThaiLao = TinyAsrModel("th-lo", "Thai, Lao", 36804890,
        "eb8454822468b5d6b84846cd51ad92b1714278d435cefb818f8b43de68916e5c", ["th", "lo"]);
    internal static readonly VoiceModel Burmese = TinyAsrModel("my", "Burmese", 35838550,
        "d0deec7b8c745e5f66424c3b98e745d300b0c5f881372a040216dfcbdffda7ce", ["my"]);
    internal static readonly VoiceModel Uzbek = TinyAsrModel("uz", "Uzbek", 34192850,
        "525696fb30a35ca5adb5615faec55553f451b9c2aa5401b33fa15bec2ae833b6",
        ["uz-Latn", "uz-Latin-Russian", "uz-Cyrl"]);
    internal static readonly VoiceModel IndonesianMalay = TinyAsrModel("id-ms", "Indonesian, Malay", 31307751,
        "6182c427226c7ac59e92690fb86cde8414eba8ecb41af1d048bfb19d0e552756", ["id", "ms"]);
    internal static readonly VoiceModel[] All =
    [
        Persian, PersianOnly, Arabic, EnglishRussianUkrainian, EnglishSpanishItalianPortuguese, EnglishKhmer,
        FrenchGerman, Chinese, TurkishAzerbaijani, HindiMarathiUrdu, PolishCzechSlovak, SouthSlavic,
        Korean, Vietnamese, Germanic, Japanese, Hebrew, KazakhKyrgyz, ThaiLao, Burmese, Uzbek,
        IndonesianMalay,
        PublishedTinyAsrModel("am", "Amharic", 36730123,
            "51a75b6df8bdc1b1d220015c5a9849499dfe63b8e1c59b7e9d4fa5777f6bb827", ["am"]),
        PublishedTinyAsrModel("be", "Belarusian", 36771925,
            "550c75a2e67f7d9a8f9a294a30d174ea3d4e6823035ce7905581f034c406f744", ["be"]),
        PublishedTinyAsrModel("bn", "Bengali", 35834382,
            "acf676cdf33b97072f83224a5af7af105f1a4d86d7e448b6a4afc5d387cba791", ["bn"]),
        PublishedTinyAsrModel("el", "Greek", 35845004,
            "d3f8672c1908d2bcc34c92ee33b32ea89deea0c0e94559b923d5b4a7f3cc2361", ["el"]),
        PublishedTinyAsrModel("gu-bn-pa-si-or-as", "Gujarati, Bengali, Punjabi, Sinhala, Odia, Assamese", 38290793,
            "5199fb8981ed019731d7baa1b078043607814b9c10ee76f0ef741a4583d9c83d", ["gu", "bn", "pa", "si", "or", "as"]),
        PublishedTinyAsrModel("hu-fi-et", "Hungarian, Finnish, Estonian", 37774766,
            "1a9748a89206e1dd0d34111d36e9c26e6ce81118da9258287601adcaaebca353", ["hu", "fi", "et"]),
        PublishedTinyAsrModel("ka-hy", "Georgian, Armenian", 36813389,
            "28977ea8f4dae34968e1bc8f717dc8c34773fdbad97e5991c4fa369e22e5d73b", ["ka", "hy"]),
        PublishedTinyAsrModel("ku", "Kurdish (Kurmanji and Sorani)", 36787158,
            "142e1985f19571e75761fecd7d40d27d67f6c21090e4245cdebbb28205b08ae8", ["ku-Kurmanji", "ku-Sorani"]),
        PublishedTinyAsrModel("lt-lv", "Lithuanian, Latvian", 36807639,
            "908d833e27a77289c20ff114b9567e45836d33eb7b79af037df649906b7d6991", ["lt", "lv"]),
        PublishedTinyAsrModel("mn", "Mongolian", 36715471,
            "4ad0c074a4996f2e7de27a96504b5967fb53dc218b1c701c7c7b34d87f50f295", ["mn"]),
        PublishedTinyAsrModel("ro-sq", "Romanian, Albanian", 36809390,
            "3ded1e7a2330cf38ebabbf1521d90f91ab6f3c32fbf01be009910fc190546d91", ["ro", "sq"]),
        PublishedTinyAsrModel("ta-te-kn-ml", "Tamil, Telugu, Kannada, Malayalam", 38749394,
            "650a602c38c3472f0edc7aed79419fa059dc1b8887dc2e49e2333503add04853", ["ta", "te", "kn", "ml"]),
        PublishedTinyAsrModel("tg", "Tajik", 36742394,
            "362f72d70df36b7c7dfeb78b440165d2c3035468dcb39eed0997aa371ebe2f69", ["tg"]),
        PublishedTinyAsrModel("tk", "Turkmen", 36778359,
            "17c8a03f92f6a80f3d20536fea81b685b8fe801f7b2226c767cf0f27fb27c967", ["tk"]),
        PublishedTinyAsrModel("tt-ba", "Tatar, Bashkir", 37754681,
            "3417ec872ce7cd9fff0935534a01d788d05b66d5c3e1b6c84f2b46d020442052", ["tt", "ba"]),
        PublishedTinyAsrModel("yue", "Cantonese", 39728127,
            "8e7cce5aed5c546930259bb7f0eb5073b72194c2a403775b5b30e00c32fec29e", ["yue"]),
    ];
    internal static string NormalizeLanguage(VoiceModel model, string? language)
    {
        if (!model.TinyAsr) return "auto";
        if (language == "auto") return "auto";
        if (language is not null && model.LanguageCodes.Contains(language)) return language;
        return model.LanguageCodes.FirstOrDefault() ?? "auto";
    }
    internal static bool IsRightToLeft(VoiceModel model, string? language = null)
    {
        var selected = NormalizeLanguage(model, language);
        if (selected == "auto") selected = model.LanguageCodes.FirstOrDefault() ?? "en";
        return VoiceLanguages.Get(selected).RightToLeft;
    }
    internal static string RecognitionCodes(VoiceModel model, string? language)
    {
        if (!model.TinyAsr) return "";
        var selected = NormalizeLanguage(model, language);
        if (selected == "auto") return string.Join(',', model.RecognitionCodes);
        var baseCode = VoiceLanguages.BaseCode(selected);
        var codes = model.RecognitionCodes.Where(code => VoiceLanguages.BaseCode(code) == baseCode).ToArray();
        return codes.Length > 0 ? string.Join(',', codes) : string.Join(',', model.RecognitionCodes);
    }
    internal static string BundledRuntimePath => Path.Combine(
        AppContext.BaseDirectory, "Native", "tinyasr", "runtime", "x64", "tinyasr.dll");
    internal static string BundledTinyLidPath => Path.Combine(
        AppContext.BaseDirectory, "Native", "tinylid", "runtime", "x64", "tinylid.dll");
    private static VoiceModel PublishedTinyAsrModel(string stem, string name, long size, string hash, string[] recognition) =>
        TinyAsrModel(stem, name, size, hash, recognition, PublishedModelSource);

    private static VoiceModel TinyAsrModel(string stem, string name, long size, string hash, string[] recognition,
        string source = TinyAsrSource)
    {
        var baseCodes = recognition.Select(VoiceLanguages.BaseCode).Distinct()
            .OrderBy(VoiceLanguages.Rank).ToArray();
        var label = string.Join(", ", baseCodes.Select(code => VoiceLanguages.Get(code).Name));
        return new VoiceModel("tinyasr-" + stem, name, label, baseCodes,
            [Asset(source, stem + ".tzf.gz", size, hash), TinyAsrVad],
            // TinyLID is optional (automatic-language identification only): it must
            // never gate whether an already-installed model counts as installed.
            TinyAsrEngine, ["tinyasr.dll"], recognition, true);
    }
    private static readonly IReadOnlyDictionary<string, string> LanguageAliases = new Dictionary<string, string>
    {
        ["fa"] = "Farsi|فارسی|پارسی|الفارسية",
        ["en"] = "انگلیسی|انگليسي|انگلیش|الإنجليزية|انجليزي",
        ["es"] = "اسپانیایی|الإسبانية", ["fr"] = "فرانسوی|الفرنسية", ["de"] = "آلمانی|الألمانية",
        ["it"] = "ایتالیایی|الإيطالية", ["pt"] = "پرتغالی|البرتغالية", ["nl"] = "هلندی|الهولندية",
        ["pl"] = "لهستانی|البولندية", ["ru"] = "روسی|الروسية", ["uk"] = "اوکراینی|الأوكرانية",
        ["ro"] = "رومانیایی|الرومانية", ["cs"] = "چکی|التشيكية", ["sk"] = "اسلواکی|السلوفاكية",
        ["bg"] = "بلغاری|البلغارية", ["hr"] = "کرواتی|الكرواتية", ["sv"] = "سوئدی|السويدية",
        ["da"] = "دانمارکی|الدنماركية", ["fi"] = "فنلاندی|الفنلندية", ["et"] = "استونیایی|الإستونية",
        ["lv"] = "لتونیایی|اللاتفية", ["lt"] = "لیتوانیایی|الليتوانية", ["hu"] = "مجاری|المجرية",
        ["sl"] = "اسلوونیایی|السلوفينية", ["mt"] = "مالتی|المالطية", ["el"] = "یونانی|اليونانية",
        ["ar"] = "Arabic|عربی|العربية|عربي",
        ["he"] = "Hebrew|عبری|עברית",
        ["ur"] = "Urdu|اردو|الأردية",
        ["hi"] = "Hindi|هندی|हिन्दी|الهندية",
        ["mr"] = "Marathi|مراتی|मराठी|الماراثية",
        ["tr"] = "Turkish|ترکی|Türkçe|التركية",
        ["az"] = "Azerbaijani|آذری|Azərbaycanca|الأذربيجانية",
        ["zh"] = "Chinese|چینی|中文|الصينية",
        ["ja"] = "Japanese|ژاپنی|日本語|اليابانية",
        ["ko"] = "Korean|کره‌ای|한국어|الكورية",
        ["vi"] = "Vietnamese|ویتنامی|Tiếng Việt|الفيتنامية",
        ["th"] = "Thai|تایلندی|ไทย|التايلاندية",
        ["lo"] = "Lao|لائوسی|ລາວ|اللاوية",
        ["my"] = "Burmese|برمه‌ای|မြန်မာ|البورمية",
        ["km"] = "Khmer|خمر|ខ្មែរ|الخميرية",
        ["kk"] = "Kazakh|قزاقی|Қазақша|الكازاخية",
        ["ky"] = "Kyrgyz|قرقیزی|Кыргызча|القرغيزية",
        ["uz"] = "Uzbek|ازبکی|Oʻzbekcha|الأوزبكية",
        ["id"] = "Indonesian|اندونزیایی|Bahasa Indonesia|الإندونيسية",
        ["ms"] = "Malay|مالایی|Bahasa Melayu|الماليزية",
        ["no"] = "Norwegian|نروژی|Norsk|النرويجية",
        ["is"] = "Icelandic|ایسلندی|Íslenska|الأيسلندية",
        ["af"] = "Afrikaans|آفریکانس|الأفريقانية",
        ["bs"] = "Bosnian|بوسنیایی|Bosanski|البوسنية",
        ["sr"] = "Serbian|صربی|Српски|الصربية",
        ["mk"] = "Macedonian|مقدونی|Македонски|المقدونية"
    };

    internal static bool MatchesLanguage(VoiceModel model, string text)
    {
        var query = Normalize(text.Trim());
        if (query.Length == 0 || MatchesName(model.Name) || MatchesName(model.Id)) return true;

        return model.LanguageCodes.Any(code =>
        {
            if (string.Equals(query, code, StringComparison.OrdinalIgnoreCase)) return true;
            CultureInfo culture;
            try { culture = CultureInfo.GetCultureInfo(code); }
            catch (CultureNotFoundException) { culture = CultureInfo.InvariantCulture; }
            var aliases = LanguageAliases.TryGetValue(code, out var alias) ? alias : "";
            return MatchesName(culture.EnglishName) || MatchesName(culture.NativeName) ||
                (aliases.Length > 0 && aliases.Split('|').Any(MatchesName));
        });

        bool MatchesName(string candidate)
        {
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            var compare = CultureInfo.InvariantCulture.CompareInfo;
            return query.Length <= 2 ? compare.IsPrefix(Normalize(candidate), query, options) :
                compare.IndexOf(Normalize(candidate), query, options) >= 0;
        }
        static string Normalize(string value) => value.Replace('ي', 'ی').Replace('ك', 'ک').Replace("\u200c", "");
    }

    internal static string Location(VoiceModel model) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RtlTerminal", "Voice", model.Id);

    internal static bool Installed(VoiceModel model) => Installed(model, Location(model));

    internal static bool Installed(VoiceModel model, string root)
        => RuntimeInstalled(model, root) && ModelSource(model, root) is not null;

    internal static string? LocalSource(VoiceModel model, string root)
    {
        try
        {
            var setting = Path.Combine(root, "local-model.txt");
            if (!File.Exists(setting)) return null;
            var source = File.ReadAllText(setting);
            return Path.IsPathFullyQualified(source) && ModelFilesExist(model, source) ? source : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    internal static string? ModelSource(VoiceModel model, string root)
    {
        var managed = SourceIn(model, root);
        return LocalSource(model, root) ?? (ModelFilesExist(model, managed) ? managed : null);
    }

    internal static long BytesToInstall(VoiceModel model, bool local)
    {
        var root = Location(model);
        return (RuntimeInstalled(model, root) ? 0 : model.Runtime.Size + DesktopRuntime.Size) +
            (!local && ModelSource(model, root) is null ? model.Files.Sum(file => file.Size) : 0);
    }

    private static bool RuntimeInstalled(VoiceModel model, string root) =>
        File.Exists(Path.Combine(root, Marker(model))) &&
        model.Libraries.Concat(DesktopLibraries).All(name => File.Exists(Path.Combine(root, name)));

    private static bool ModelFilesExist(VoiceModel model, string source) =>
        model.Files.All(file => HasExpectedSize(WeightPath(model, source, file), file.Size));

    private static string SourceIn(VoiceModel model, string folder) =>
        model.Files.Length == 1 ? Path.Combine(folder, model.Files[0].Name) : folder;

    private static string WeightPath(VoiceModel model, string source, VoiceAsset asset) =>
        model.Files.Length == 1 ? source : Path.Combine(source, asset.Name);

    internal static async Task RegisterLocalAsync(VoiceModel model, string source, string root, CancellationToken cancellation)
    {
        source = Path.GetFullPath(source);
        await VerifyLocalAsync(model, source, cancellation);
        cancellation.ThrowIfCancellationRequested();
        Directory.CreateDirectory(root);
        var target = Path.Combine(root, "local-model.txt");
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, source, cancellation);
            File.Move(temp, target, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static async Task VerifyLocalAsync(VoiceModel model, string source, CancellationToken cancellation)
    {
        foreach (var asset in model.Files)
        {
            var path = WeightPath(model, source, asset);
            if (!File.Exists(path))
                throw new FileNotFoundException(UiText.Get("Required model file is missing.") + " " + asset.Name);
            if (!await VoiceDownloads.MatchesAsync(asset, path, cancellation))
                throw new InvalidDataException(UiText.Get("The file does not match this model version.") + " " + asset.Name);
        }
    }

    internal static async Task InstallAsync(VoiceModel model, Action<long> report, CancellationToken cancellation,
        string? location = null, string? localSource = null, string? runtimePackages = null, string? bundledRuntime = null,
        string? bundledTinyLidRuntime = null)
    {
        var root = location ?? Location(model);
        Directory.CreateDirectory(root);
        using var installation = new FileStream(Path.Combine(root, ".install.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        if (localSource is not null) await RegisterLocalAsync(model, localSource, root, cancellation);

        if (model.TinyAsr)
        {
            // Optional TinyLID engine/model: stage best-effort even for installs
            // that predate it, without ever failing the model install itself.
            try { await StageBundledAsync(TinyLidEngine, bundledTinyLidRuntime ?? BundledTinyLidPath, root, cancellation); }
            catch (Exception ex) when (!cancellation.IsCancellationRequested &&
                ex is IOException or InvalidDataException or UnauthorizedAccessException) { }
            try { await EnsureTinyLidModelAsync(cancellation); }
            catch (Exception ex) when (!cancellation.IsCancellationRequested &&
                ex is IOException or System.Net.Http.HttpRequestException or InvalidDataException or UnauthorizedAccessException) { }
        }

        bool needsRuntime = !RuntimeInstalled(model, root);
        var needsWeights = ModelSource(model, root) is null;
        if (!needsRuntime && !needsWeights) return;

        var ready = Path.Combine(root, Marker(model));
        long complete = 0;
        if (needsRuntime)
        {
            var archives = new List<string>();
            bool tinyAsr = model.TinyAsr;
            if (tinyAsr)
            {
                await StageBundledAsync(model.Runtime, bundledRuntime ?? BundledRuntimePath, root, cancellation);
                complete += model.Runtime.Size;
                report(complete);
            }

            var reusedDesktop = false;
            if (tinyAsr)
            {
                foreach (var other in All.Where(other => other.TinyAsr && !ReferenceEquals(other, model)))
                {
                    if (await TryReuseLibrariesAsync(Location(other), root, DesktopRuntimeFiles, cancellation))
                    {
                        reusedDesktop = true;
                        break;
                    }
                }
            }
            if (reusedDesktop)
            {
                complete += DesktopRuntime.Size;
                report(complete);
            }
            else
            {
                var desktop = await GetRuntimeAsync(DesktopRuntime);
                archives.Add(desktop);
                ExtractZip(desktop, root, DesktopLibraries, cancellation);
            }
            var readyTemp = ready + ".tmp";
            File.WriteAllText(readyTemp, model.Id);
            File.Move(readyTemp, ready, overwrite: true);
            foreach (var path in archives)
                if (Path.GetDirectoryName(path)?.Equals(root, StringComparison.OrdinalIgnoreCase) == true && runtimePackages is null)
                    File.Delete(path);
        }
        if (needsWeights)
            foreach (var asset in model.Files)
                await FetchAsync(asset, Path.Combine(root, asset.Name));

        async Task FetchAsync(VoiceAsset asset, string target)
        {
            await VoiceDownloads.FetchAsync(asset, target, bytes => report(complete + bytes), cancellation);
            complete += asset.Size;
        }

        async Task<string> GetRuntimeAsync(VoiceAsset asset)
        {
            var cached = Path.Combine(root, asset.Name);
            if (runtimePackages is not null)
            {
                var path = Path.Combine(runtimePackages, asset.Name);
                if (File.Exists(path))
                {
                    if (!await VoiceDownloads.MatchesAsync(asset, path, cancellation))
                        throw new InvalidDataException(UiText.Get("The file does not match this model version.") + " " + asset.Name);
                    complete += asset.Size;
                    report(complete);
                    return path;
                }
            }
            await FetchAsync(asset, cached);
            return cached;
        }
    }

    private static string Marker(VoiceModel model) => "v1-" + model.Runtime.Sha256 + ".ready";

    // One shared TinyLID model for every speech model, downloaded once.
    private static async Task EnsureTinyLidModelAsync(CancellationToken cancellation)
    {
        var target = TinyLidPath;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target) && await VoiceDownloads.MatchesAsync(TinyLidModelFile, target, cancellation)) return;
        await VoiceDownloads.FetchAsync(TinyLidModelFile, target, static _ => { }, cancellation);
    }

    private static async Task StageBundledAsync(VoiceAsset asset, string source, string root,
        CancellationToken cancellation)
    {
        if (!File.Exists(source))
            throw new FileNotFoundException("The bundled speech engine is missing.", source);
        if (!await VoiceDownloads.MatchesAsync(asset, source, cancellation))
            throw new InvalidDataException(UiText.Get("The file does not match this model version.") + " " + asset.Name);
        var target = Path.Combine(root, asset.Name);
        var temp = target + ".stage";
        try
        {
            File.Copy(source, temp, overwrite: true);
            if (!await VoiceDownloads.MatchesAsync(asset, temp, cancellation))
                throw new InvalidDataException(UiText.Get("The file does not match this model version.") + " " + asset.Name);
            File.Move(temp, target, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static async Task<bool> TryReuseLibrariesAsync(string? source, string root,
        (string Name, long Size, string Hash)[] libraries, CancellationToken cancellation)
    {
        if (source is null) return false;
        foreach (var (name, size, hash) in libraries)
        {
            var file = Path.Combine(source, name);
            if (!HasExpectedSize(file, size) || !await VoiceDownloads.MatchesAsync(file, size, hash, cancellation)) return false;
        }
        // Verify staged copies as well so the worker only loads the pinned bytes.
        foreach (var (name, size, hash) in libraries)
        {
            cancellation.ThrowIfCancellationRequested();
            var target = Path.Combine(root, name);
            var temp = target + ".reuse";
            try
            {
                File.Copy(Path.Combine(source, name), temp, overwrite: true);
                if (!await VoiceDownloads.MatchesAsync(temp, size, hash, cancellation))
                    throw new InvalidDataException(UiText.Get("The file does not match this model version.") + " " + name);
                File.Move(temp, target, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        return true;
    }

    private static void ExtractZip(string path, string root, IEnumerable<string> libraries, CancellationToken cancellation)
    {
        using var archive = ZipFile.OpenRead(path);
        foreach (var name in libraries)
        {
            cancellation.ThrowIfCancellationRequested();
            var entry = archive.Entries.SingleOrDefault(entry => name.Equals(entry.Name, StringComparison.OrdinalIgnoreCase)) ??
                throw new InvalidDataException("The CPU runtime package is missing " + name);
            var temp = Path.Combine(root, name + ".tmp");
            entry.ExtractToFile(temp, overwrite: true);
            File.Move(temp, Path.Combine(root, name), overwrite: true);
        }
    }

    private static VoiceAsset Asset(string root, string name, long size, string hash, string? mirror = null) =>
        new(name, new Uri(root + name), size, hash, mirror is null ? null : new Uri(mirror + name));

    private static bool HasExpectedSize(string path, long size)
    {
        try { return new FileInfo(path).Length == size; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }
}
