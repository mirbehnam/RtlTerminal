using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RtlTerminal;

internal sealed record VoiceLanguageInfo(string Code, string Name, string Country, bool RightToLeft);

internal static class VoiceLanguages
{
    // Native language names and the flag used for it. Flags are bundled so the
    // catalog stays usable offline; country codes without a file fall back to no image.
    private static readonly Dictionary<string, (string Name, string Country, bool Rtl)> Catalog = new()
    {
        ["fa"] = ("فارسی", "ir", true),
        ["ar"] = ("العربية", "sa", true),
        ["en"] = ("English", "gb", false),
        ["he"] = ("עברית", "il", true),
        ["ur"] = ("اردو", "pk", true),
        ["ru"] = ("Русский", "ru", false),
        ["uk"] = ("Українська", "ua", false),
        ["es"] = ("Español", "es", false),
        ["it"] = ("Italiano", "it", false),
        ["pt"] = ("Português", "pt", false),
        ["km"] = ("ខ្មែរ", "kh", false),
        ["fr"] = ("Français", "fr", false),
        ["de"] = ("Deutsch", "de", false),
        ["zh"] = ("中文", "cn", false),
        ["tr"] = ("Türkçe", "tr", false),
        ["az"] = ("Azərbaycanca", "az", false),
        ["hi"] = ("हिन्दी", "in", false),
        ["mr"] = ("मराठी", "in", false),
        ["pl"] = ("Polski", "pl", false),
        ["cs"] = ("Čeština", "cz", false),
        ["sk"] = ("Slovenčina", "sk", false),
        ["bg"] = ("Български", "bg", false),
        ["sr"] = ("Српски", "rs", false),
        ["hr"] = ("Hrvatski", "hr", false),
        ["bs"] = ("Bosanski", "ba", false),
        ["sl"] = ("Slovenščina", "si", false),
        ["mk"] = ("Македонски", "mk", false),
        ["ko"] = ("한국어", "kr", false),
        ["vi"] = ("Tiếng Việt", "vn", false),
        ["nl"] = ("Nederlands", "nl", false),
        ["sv"] = ("Svenska", "se", false),
        ["no"] = ("Norsk", "no", false),
        ["da"] = ("Dansk", "dk", false),
        ["is"] = ("Íslenska", "is", false),
        ["af"] = ("Afrikaans", "za", false),
        ["ja"] = ("日本語", "jp", false),
        ["kk"] = ("Қазақша", "kz", false),
        ["ky"] = ("Кыргызча", "kg", false),
        ["th"] = ("ไทย", "th", false),
        ["lo"] = ("ລາວ", "la", false),
        ["my"] = ("မြန်မာ", "mm", false),
        ["uz"] = ("Oʻzbekcha", "uz", false),
        ["id"] = ("Bahasa Indonesia", "id", false),
        ["ms"] = ("Bahasa Melayu", "my", false),
        ["ro"] = ("Română", "ro", false),
        ["et"] = ("Eesti", "ee", false),
        ["lv"] = ("Latviešu", "lv", false),
        ["lt"] = ("Lietuvių", "lt", false),
        ["hu"] = ("Magyar", "hu", false),
        ["mt"] = ("Malti", "mt", false),
        ["el"] = ("Ελληνικά", "gr", false),
        ["fi"] = ("Suomi", "fi", false),
        ["am"] = ("አማርኛ", "et", false),
        ["be"] = ("Беларуская", "by", false),
        ["bn"] = ("বাংলা", "bd", false),
        ["gu"] = ("ગુજરાતી", "in", false),
        ["pa"] = ("ਪੰਜਾਬੀ", "in", false),
        ["si"] = ("සිංහල", "lk", false),
        ["or"] = ("ଓଡ଼ିଆ", "in", false),
        ["as"] = ("অসমীয়া", "in", false),
        ["ka"] = ("ქართული", "ge", false),
        ["hy"] = ("Հայերեն", "am", false),
        ["ku-Kurmanji"] = ("Kurmancî", "", false),
        ["ku-Sorani"] = ("کوردیی سۆرانی", "", true),
        ["mn"] = ("Монгол", "mn", false),
        ["sq"] = ("Shqip", "al", false),
        ["ta"] = ("தமிழ்", "in", false),
        ["te"] = ("తెలుగు", "in", false),
        ["kn"] = ("ಕನ್ನಡ", "in", false),
        ["ml"] = ("മലയാളം", "in", false),
        ["tg"] = ("Тоҷикӣ", "tj", false),
        ["tk"] = ("Türkmençe", "tm", false),
        ["tt"] = ("Татарча", "ru", false),
        ["ba"] = ("Башҡортса", "ru", false),
        ["yue"] = ("粵語", "hk", false)
    };

    private static readonly Dictionary<string, BitmapImage?> Flags = new(StringComparer.OrdinalIgnoreCase);

    internal static string BaseCode(string code)
    {
        // Kurmanji and Sorani use different writing directions. Keep separate
        // choices and accept the corresponding TinyLID ISO codes.
        switch (code.ToLowerInvariant())
        {
            case "ku-kurmanji":
            case "kmr": return "ku-Kurmanji";
            case "ku-sorani":
            case "ckb": return "ku-Sorani";
        }
        var separator = code.IndexOfAny(['-', '_']);
        return (separator > 0 ? code[..separator] : code).ToLowerInvariant();
    }

    internal static VoiceLanguageInfo Get(string code)
    {
        var baseCode = BaseCode(code);
        if (Catalog.TryGetValue(baseCode, out var value)) return new(baseCode, value.Name, value.Country, value.Rtl);
        try
        {
            var culture = CultureInfo.GetCultureInfo(baseCode);
            return new(baseCode, culture.NativeName, "", false);
        }
        catch (CultureNotFoundException) { return new(baseCode, baseCode, "", false); }
    }

    // Persian, Arabic and English lead; the rest keep the model's own order
    // (LINQ OrderBy is stable, so equal ranks retain their input order).
    internal static int Rank(string code) => BaseCode(code) switch
    {
        "fa" => 0,
        "ar" => 1,
        "en" => 2,
        _ => 3
    };

    internal static VoiceLanguageInfo[] ForModel(VoiceModel model) =>
        model.LanguageCodes.Select(Get).OrderBy(language => Rank(language.Code)).ToArray();

    internal static string[] Countries(VoiceModel model) =>
        ForModel(model).Select(language => language.Country).Where(country => country.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal static ImageSource? Flag(string country)
    {
        if (string.IsNullOrWhiteSpace(country)) return null;
        lock (Flags)
        {
            if (Flags.TryGetValue(country, out var cached)) return cached;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(
                    $"pack://application:,,,/RtlTerminal;component/Assets/Flags/{country}.png", UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                Flags[country] = image;
                return image;
            }
            catch { Flags[country] = null; return null; }
        }
    }
}
