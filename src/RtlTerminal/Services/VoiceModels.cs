using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Globalization;

namespace RtlTerminal;

internal sealed record VoiceModel(string Id, string Name, string LanguageLabel, string[] LanguageCodes,
    VoiceAsset[] Files, VoiceAsset Runtime, string[] Libraries)
{
    internal long DownloadBytes => Files.Sum(file => file.Size) + Runtime.Size + VoiceModels.DesktopRuntime.Size;
}

internal static class VoiceModels
{
    private const string NavaSource = "https://huggingface.co/Nimruz/Nava-ggml/resolve/b4cc11c89fe8ec82619c8b4f97d1ea60c40ae6aa/";
    private const string PhononSource = "https://huggingface.co/enriqueag/phonon-2.5-onnx/resolve/5a76001bd8dfc058632290d2ef594236b7ca2bd4/";
    private const string TinyAsrSource = "https://raw.githubusercontent.com/dkaraush/tinyasr/d3834d1ef2eaee087522bed93b2a01e93cf98518/models/";
    private const string OrtArchive = "onnxruntime-win-x64-MD-Release-1.31.0";
    private const string WhisperZip = "whisper-bin-x64.zip";
    internal static readonly VoiceAsset DesktopRuntime = Asset(
        "https://download.microsoft.com/download/4/7/c/47c6134b-d61f-4024-83bd-b9c9ea951c25/",
        "Microsoft.VCLibs.x64.14.00.Desktop.appx", 6764349,
        "b56a9101f706f9d95f815f5b7fa6efbac972e86573d378b96a07cff5540c5961");
    private static readonly string[] DesktopLibraries =
        ["msvcp140.dll", "msvcp140_1.dll", "vcruntime140.dll", "vcruntime140_1.dll", "vcomp140.dll"];
    private static readonly (string Name, long Size, string Hash)[] ShenavaWhisper =
    [
        ("ggml-base.dll", 727552, "DDD610F297B4D8C9BD0144EED5311BC3CBB081A9AB61FC20DA7C85C7715260F7"),
        ("ggml-cpu.dll", 1008128, "804219DC0DC2BA1828A9A4878531EE74B2CE6E72D59DC11EF30D765A2854B8A6"),
        ("ggml.dll", 62464, "1BCD50DFCEE8D84E4BE534D9268FBD95EF0E6C4DA10A039ACAA649897FEA4A84"),
        ("whisper.dll", 1366016, "011521253AF2012942EA357430B9D8B7043D3AFB3A33D0A67012FB06DE1A0F35")
    ];
    private static readonly (string Name, long Size, string Hash)[] DesktopRuntimeFiles =
    [
        ("msvcp140.dll", 563232, "6FDC2C6FC1362C317ED65AE331DDA329D4D03826FEB8D79D635EAF8BA49764BC"),
        ("msvcp140_1.dll", 25536, "6284349A2262B2329AA75AA8559980F9B2775DC5EC3A9E9ECDF55648AC7F625A"),
        ("vcomp140.dll", 186400, "2500C03A3A53BAA26A441BBD4E3DFEE77A512EAFA6061F3DFDD1CFD8AFD1EC94"),
        ("vcruntime140.dll", 109088, "D5A99B38807C3DF803876CE5F1E71DC43CD7AC2C882582387E550941BC99CD00"),
        ("vcruntime140_1.dll", 39360, "68F948EA61695F85FF24D249077E312ABB23267B3ADC43679D35D781E9AA0244")
    ];
    internal static readonly VoiceModel Nava = new("nava-q5", "Nava Q5", "فارسی", ["fa"],
        [Asset(NavaSource, "ggml-nava-q5_0.bin", 574041195, "e788c333480c50fbde2e4c7c145a46f90fed6e055892c9d81582a6d11af84b0f")],
        new VoiceAsset(WhisperZip, new Uri("https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.3/" + WhisperZip),
            3968674, "d824b1e37599f882b396e73f1ee0bfd5d0529f700314c48311dcbd00b803321d",
            new Uri("https://api.github.com/repos/ggml-org/whisper.cpp/releases/assets/341073754")),
        ["whisper.dll", "ggml.dll", "ggml-base.dll", "ggml-cpu.dll"]);
    internal static readonly VoiceModel TinyAsr = new("tinyasr-en-fa", "TinyASR en-fa", "Persian and English", ["fa", "en"],
        // https://github.com/dkaraush/tinyasr — engine and models are GPL-3.0-or-later.
        [
            Asset(TinyAsrSource, "en-fa.tzf.gz", 30111631, "026ec5da9f9eede7619f2c18e1fe2766a389dd6368f998572d2edc7cb9e36411"),
            Asset(TinyAsrSource, "silero_vad.onnx.gz", 1936861, "4f4fd094f7d05a852d037c5c190c91fd2c0b87047f4f788da63ad7322e7fbc13")
        ],
        new VoiceAsset("tinyasr.dll", new Uri("https://github.com/dkaraush/tinyasr"), 1039360,
            "52a2854739c0ae7c0e099c01b3c2b046fd45d2b3b2310b81a2e6a94edec979f0"),
        ["tinyasr.dll"]);
    internal static readonly VoiceModel Phonon = new("phonon-2.5", "Phonon 2.5 ONNX", "25 languages including English",
        // https://www.fermionresearch.com/models/phonon-2-5/
        ["en", "es", "fr", "de", "it", "pt", "nl", "pl", "ru", "uk", "ro", "cs", "sk", "bg", "hr",
         "sv", "da", "fi", "et", "lv", "lt", "hu", "sl", "mt", "el"],
        [
            Asset(PhononSource, "encoder.exact2x2.onnx", 362728506, "786bb68c5489d2b894b4565e1a123f5ad3d2197e84f5e7ffefca63d1ecf82033"),
            Asset(PhononSource, "decoder_joint.int8.onnx", 17644009, "ccfe6ed79343be430a1d706dbfc8dec8b88cd2110bd3a695f8448e10ac34f8c9"),
            Asset(PhononSource, "vocab.txt", 93928, "048eb9ded015a578855d1661c244f4f1101e6d68c82a5c3bce14dff046a11431")
        ],
        Asset("https://huggingface.co/csukuangfj2/onnxruntime-libs/resolve/41fd15f8cef1509cb75e4c462e6834886ffaabf4/1.31.0/",
            OrtArchive + ".tar.bz2", 7193503, "14076e3cfa720b0a43a0afbd848904d3d6d33e0881d2997c7296b47a54f3cd9d",
            "https://github.com/csukuangfj/onnxruntime-libs/releases/download/v1.31.0/"),
        ["onnxruntime.dll"]);
    internal static readonly VoiceModel[] All = [Nava, TinyAsr, Phonon];
    internal static bool IsRightToLeft(VoiceModel model) => model.LanguageCodes.Contains("fa");
    internal static string BundledRuntimePath => Path.Combine(
        AppContext.BaseDirectory, "Native", "tinyasr", "runtime", "x64", "tinyasr.dll");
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
        ["sl"] = "اسلوونیایی|السلوفينية", ["mt"] = "مالتی|المالطية", ["el"] = "یونانی|اليونانية"
    };

    internal static bool MatchesLanguage(VoiceModel model, string text)
    {
        var query = Normalize(text.Trim());
        if (query.Length == 0 || MatchesName(model.Name) || MatchesName(model.Id)) return true;

        return model.LanguageCodes.Any(code =>
        {
            if (string.Equals(query, code, StringComparison.OrdinalIgnoreCase)) return true;
            var culture = CultureInfo.GetCultureInfo(code);
            return MatchesName(culture.EnglishName) || MatchesName(culture.NativeName) ||
                LanguageAliases[code].Split('|').Any(MatchesName);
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
        string? location = null, string? localSource = null, string? runtimePackages = null, string? bundledRuntime = null)
    {
        var root = location ?? Location(model);
        Directory.CreateDirectory(root);
        using var installation = new FileStream(Path.Combine(root, ".install.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        if (localSource is not null) await RegisterLocalAsync(model, localSource, root, cancellation);

        bool needsRuntime = !RuntimeInstalled(model, root);
        var needsWeights = ModelSource(model, root) is null;
        if (!needsRuntime && !needsWeights) return;

        var ready = Path.Combine(root, Marker(model));
        long complete = 0;
        if (needsRuntime)
        {
            var archives = new List<string>();
            var localModel = LocalSource(model, root);
            bool nava = ReferenceEquals(model, Nava);
            bool tinyAsr = ReferenceEquals(model, TinyAsr);
            var shenavaRoot = nava && localModel is not null
                ? Path.GetDirectoryName(Path.GetDirectoryName(localModel)) : null;
            var shenavaRuntime = shenavaRoot is null ? null :
                Path.Combine(shenavaRoot, "dependencies", "whisper.cpp", "build", "bin", "Release");
            if (tinyAsr)
            {
                await StageBundledAsync(model.Runtime, bundledRuntime ?? BundledRuntimePath, root, cancellation);
                complete += model.Runtime.Size;
                report(complete);
            }
            else if (nava && (await TryReuseLibrariesAsync(runtimePackages, root, ShenavaWhisper, cancellation) ||
                              await TryReuseLibrariesAsync(shenavaRuntime, root, ShenavaWhisper, cancellation)))
            {
                complete += model.Runtime.Size;
                report(complete);
            }
            else
            {
                var runtime = await GetRuntimeAsync(model.Runtime);
                archives.Add(runtime);
                if (nava) ExtractZip(runtime, root, model.Libraries, cancellation);
                else await ExtractOrtAsync(runtime, root, cancellation);
            }

            bool reusedDesktop = tinyAsr
                ? await TryReuseLibrariesAsync(Location(Nava), root, DesktopRuntimeFiles, cancellation) ||
                  await TryReuseLibrariesAsync(Location(Phonon), root, DesktopRuntimeFiles, cancellation)
                : nava && await TryReuseLibrariesAsync(Location(Phonon), root, DesktopRuntimeFiles, cancellation);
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
                if (!File.Exists(path) && ReferenceEquals(model, Phonon) && ReferenceEquals(asset, model.Runtime))
                    path = Path.Combine(runtimePackages, "ort.tar.bz2");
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

    private static async Task StageBundledAsync(VoiceAsset asset, string source, string root,
        CancellationToken cancellation)
    {
        if (!File.Exists(source))
            throw new FileNotFoundException("The bundled TinyASR engine is missing.", source);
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

    private static async Task ExtractOrtAsync(string archive, string root, CancellationToken cancellation)
    {
        const string libraryName = "onnxruntime.dll";
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"))
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        start.ArgumentList.Add("-xOf");
        start.ArgumentList.Add(archive);
        start.ArgumentList.Add(OrtArchive + "/lib/" + libraryName);
        using var process = Process.Start(start) ?? throw new IOException("Windows could not extract ONNX Runtime.");
        var errors = process.StandardError.ReadToEndAsync(cancellation);
        var temp = Path.Combine(root, libraryName + ".tmp");
        try
        {
            await using (var output = File.Create(temp))
                await process.StandardOutput.BaseStream.CopyToAsync(output, cancellation);
            await process.WaitForExitAsync(cancellation);
            if (process.ExitCode != 0 || new FileInfo(temp).Length == 0)
                throw new IOException("Windows could not extract ONNX Runtime. " + await errors);
            await errors;
            File.Move(temp, Path.Combine(root, libraryName), overwrite: true);
        }
        finally
        {
            if (!process.HasExited) process.Kill();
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
