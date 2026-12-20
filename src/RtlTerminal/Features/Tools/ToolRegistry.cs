using System.Runtime.InteropServices;

namespace RtlTerminal.Tools;

internal enum ToolKind { Cli, Runtime, PythonApplication, NodeApplication, PackageManager }
internal enum ToolInstallMethod { Manual, WinGet, Npm, FfmpegPortable }
internal sealed record ToolPackage(string Id, ToolInstallMethod Method, string? PackageId, string[] Components, string[] Prerequisites, string Scope);
internal sealed record ToolDefinition(string Id, string Name, string Category, string Description, string Publisher,
    string Website, string Repository, string License, string[] Executables, string[] VersionArguments,
    ToolPackage Package, string[] DependencyIds, bool Suggested = true, ToolKind Kind = ToolKind.Cli,
    string Notes = "", string[]? Architectures = null, string? MinimumNodeVersion = null)
{
    internal string Evidence => Package.Method == ToolInstallMethod.WinGet
        ? "https://github.com/microsoft/winget-pkgs/tree/master/manifests/" + Package.PackageId![0].ToString().ToLowerInvariant() + "/" + Package.PackageId.Replace('.', '/')
        : Website;
    internal string VerifiedOn => "2026-12-11";
    internal bool CanInstallOnWindows => ToolInstallationPolicy.IsHelper(this) && Package.Method != ToolInstallMethod.Manual &&
        (Architectures is null || Architectures.Contains(RuntimeInformation.OSArchitecture.ToString(), StringComparer.OrdinalIgnoreCase));
}
internal static class ToolActivity
{
    internal static int RegistryBuilds, DetectionReads, DetectionProbes, DownloadServices, DownloadRequests, DownloadDiskReads;
}

/// <summary>Reviewed local definitions only. Remote Skill metadata cannot register executables or commands.</summary>
internal static partial class ToolRegistry
{
    internal const string NodeLtsId = "OpenJS.NodeJS.LTS";
    private static readonly Lazy<ToolDefinition[]> definitions = new(Build);
    internal static IReadOnlyList<ToolDefinition> All => definitions.Value;
    internal static IEnumerable<ToolDefinition> Suggested => All.Where(t => t.Suggested);
    internal static ToolDefinition? Find(string id) => All.FirstOrDefault(t => t.Id == id || t.Executables.Contains(id, StringComparer.Ordinal));
    internal static ToolDefinition? ForDependency(string id) => All.FirstOrDefault(t => t.DependencyIds.Contains(id, StringComparer.Ordinal));
    private static ToolDefinition[] Build()
    {
        Interlocked.Increment(ref ToolActivity.RegistryBuilds);
        const string video = "Video & Multimedia", image = "Image Processing", documents = "Documents & PDF",
            browser = "Browser & Desktop Automation", audio = "Audio & Speech", data = "Data & Analysis", dev = "Developer Utilities";
        var ffmpeg = new ToolPackage("ffmpeg-distribution", ToolInstallMethod.WinGet, "Gyan.FFmpeg", ["ffmpeg", "ffprobe"], ["winget"], "Package default");
        var uv = new ToolPackage("uv-distribution", ToolInstallMethod.WinGet, "astral-sh.uv", ["uv", "uvx"], ["winget"], "Package default");
        ToolDefinition T(string id, string name, string category, string command, string version, string description,
            string publisher, string website, string repository, string license, string? winget = null,
            string? npm = null, string[]? dependencies = null, string notes = "", ToolKind kind = ToolKind.Cli) =>
            new(id, name, category, description, publisher, website, repository, license, [command], id == "markitdown" ? ["--help"] : version.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                new(id, winget is not null ? ToolInstallMethod.WinGet : npm is not null ? ToolInstallMethod.Npm : ToolInstallMethod.Manual,
                    winget ?? npm, [id], winget is not null ? ["winget"] : npm is not null ? ["node", "npm"] : [], npm is not null ? "Global npm prefix" : "Package default"),
                dependencies ?? [], Kind: kind, Notes: notes, MinimumNodeVersion: npm switch
                { "agent-browser" => "22.0.0", "agent-desktop" => "18.0.0", "@playwright/cli" => "20.0.0", "pnpm" => "18.0.0", _ => null });
        return
        [
            T("clang", "Clang C++", dev, "clang++", "--version", "C++ compiler. C++20 recipe builds require independent verification.", "LLVM Project", "https://clang.llvm.org/docs/UsersManual.html", "https://github.com/llvm/llvm-project", "Apache-2.0 WITH LLVM-exception", dependencies: ["system-tool/clang"], notes: "Manual setup. Detecting clang++ does not verify C++20 compilation or recipe compatibility. g++ and Visual Studio builds are unverified."),
            T("clang-c", "Clang C", dev, "clang", "--version", "Compile C sources with LLVM.", "LLVM Project", "https://clang.llvm.org/docs/UsersManual.html", "https://github.com/llvm/llvm-project", "Apache-2.0 WITH LLVM-exception"),
            T("gpp", "GNU C++ (g++)", dev, "g++", "--version", "Compile C++ sources with GCC. Skill-specific compiler compatibility requires review.", "GNU Project", "https://gcc.gnu.org/onlinedocs/", "https://gcc.gnu.org/git.html", "GPL-3.0-or-later WITH GCC-exception-3.1", notes: "Not an automatic substitute for recipes requiring clang++."),
            T("gcc", "GNU C (gcc)", dev, "gcc", "--version", "Compile C sources with GCC.", "GNU Project", "https://gcc.gnu.org/onlinedocs/", "https://gcc.gnu.org/git.html", "GPL-3.0-or-later WITH GCC-exception-3.1"),
            T("cmake", "CMake", dev, "cmake", "--version", "Configure native C and C++ builds.", "Kitware", "https://cmake.org/documentation/", "https://github.com/Kitware/CMake", "BSD-3-Clause"),
            T("ninja", "Ninja", dev, "ninja", "--version", "Run generated native build plans.", "Ninja contributors", "https://ninja-build.org/manual.html", "https://github.com/ninja-build/ninja", "Apache-2.0"),
            T("gitbash", "Bash", dev, "bash", "--version", "Shell required by selected local build recipes.", "GNU Project", "https://www.gnu.org/software/bash/manual/", "https://git.savannah.gnu.org/cgit/bash.git", "GPL-3.0-or-later", dependencies: ["system-tool/bash"], notes: "Manual setup. Windows uses the existing Git Bash locator; a WSL launcher is not proof that Bash is available in this environment."),
            T("blender", "Blender", "3D & Animation", "blender", "--version", "Create and render local 3D scenes.", "Blender Foundation", "https://www.blender.org/download/", "https://projects.blender.org/blender/blender", "GPL-3.0-or-later", dependencies: ["system-tool/blender"], notes: "User-managed runtime. Match the version reviewed by the skill."),
            T("godot", "Godot", dev, "godot", "--version", "Build and test local game projects.", "Godot contributors", "https://godotengine.org/download/windows/", "https://github.com/godotengine/godot", "MIT", dependencies: ["system-tool/godot"], notes: "User-managed runtime. Match the version reviewed by the skill."),
            T("gitleaks", "Gitleaks", dev, "gitleaks", "version", "Scan local source files for exposed secrets.", "Gitleaks contributors", "https://github.com/gitleaks/gitleaks", "https://github.com/gitleaks/gitleaks", "MIT", dependencies: ["system-tool/gitleaks"]),
            T("ffmpeg", "FFmpeg", video, "ffmpeg", "-version", "Convert audio and video, extract frames and prepare media for AI workflows.", "FFmpeg / Gyan builds", "https://ffmpeg.org/download.html", "https://github.com/FFmpeg/FFmpeg", "LGPL-2.1-or-later / GPL-3.0-or-later (build dependent)", dependencies: ["system-tool/ffmpeg"]) with { Package = ffmpeg, Architectures = ["X64"], Notes = "FFmpeg Distribution includes independently verified FFmpeg and FFprobe. Gyan builds are linked by ffmpeg.org." },
            T("ffprobe", "FFprobe", video, "ffprobe", "-version", "Inspect audio and video streams without transcoding.", "FFmpeg / Gyan builds", "https://ffmpeg.org/ffprobe.html", "https://github.com/FFmpeg/FFmpeg", "Build dependent", dependencies: ["system-tool/ffprobe"]) with { Package = ffmpeg, Architectures = ["X64"], Notes = "Installing this capability installs FFmpeg Distribution. A missing FFprobe is never inferred from FFmpeg status." },
            T("hyperframes", "HyperFrames", video, "hyperframes", "--version", "Create video compositions with HTML and agent workflows.", "HeyGen", "https://github.com/heygen-com/hyperframes", "https://github.com/heygen-com/hyperframes", "Apache-2.0", dependencies: ["cli/hyperframes"], notes: "Manual setup; browser, rendering dependencies and optional external services require separate review.", kind: ToolKind.NodeApplication),
            T("mediainfo", "MediaInfo", video, "mediainfo", "--Version", "Read detailed media format and codec metadata.", "MediaArea", "https://mediaarea.net/en/MediaInfo/Download/Windows", "https://github.com/MediaArea/MediaInfo", "BSD-2-Clause", notes: "Select the CLI distribution rather than the graphical application."),
            T("imagemagick", "ImageMagick", image, "magick", "-version", "Resize, crop, convert and prepare images from agent commands.", "ImageMagick Studio", "https://imagemagick.org/script/download.php", "https://github.com/ImageMagick/ImageMagick", "ImageMagick", "ImageMagick.Q16-HDRI", dependencies: ["system-tool/imagemagick"]),
            T("libvips", "libvips", image, "vips", "--version", "Process large images with low memory usage.", "libvips contributors", "https://www.libvips.org/install.html", "https://github.com/libvips/libvips", "LGPL-2.1-or-later"),
            T("exiftool", "ExifTool", image, "exiftool", "-ver", "Inspect and edit image and document metadata.", "Phil Harvey", "https://exiftool.org/", "https://github.com/exiftool/exiftool", "Artistic-1.0 / GPL-1.0-or-later"),
            T("markitdown", "MarkItDown", documents, "markitdown", "--version", "Convert common document formats into Markdown.", "Microsoft", "https://github.com/microsoft/markitdown", "https://github.com/microsoft/markitdown", "MIT", notes: "Python application; optional extras, LLM integrations and paid services are not installed or configured automatically.", kind: ToolKind.PythonApplication),
            T("pandoc", "Pandoc", documents, "pandoc", "--version", "Convert structured documents between markup formats.", "John MacFarlane", "https://pandoc.org/installing.html", "https://github.com/jgm/pandoc", "GPL-2.0-or-later", "JohnMacFarlane.Pandoc", dependencies: ["system-tool/pandoc"]),
            T("poppler", "Poppler", documents, "pdftoppm", "-v", "Render PDF pages; verify the PDF conversion utilities.", "Poppler contributors", "https://poppler.freedesktop.org/", "https://gitlab.freedesktop.org/poppler/poppler", "GPL-2.0-or-later", dependencies: ["system-tool/poppler"], notes: "Windows binary distribution requires manual review; pdftoppm and pdftotext are distinct components.") with { Package = new("poppler-utilities", ToolInstallMethod.Manual, null, ["poppler", "pdftotext"], [], "Manual") },
            T("pdftotext", "Poppler pdftotext", documents, "pdftotext", "-v", "Extract text from PDF documents.", "Poppler contributors", "https://poppler.freedesktop.org/", "https://gitlab.freedesktop.org/poppler/poppler", "GPL-2.0-or-later") with { Suggested = false, Package = new("poppler-utilities", ToolInstallMethod.Manual, null, ["poppler", "pdftotext"], [], "Manual") },
            T("libreoffice", "LibreOffice", documents, "soffice", "--version", "Convert office documents with the native office suite.", "The Document Foundation", "https://www.libreoffice.org/download/", "https://git.libreoffice.org/core", "MPL-2.0", dependencies: ["system-tool/libreoffice"], notes: "User-managed application. Install manually from the official website."),
            T("typst", "Typst", documents, "typst", "--version", "Compile structured documents to PDF.", "Typst", "https://typst.app/open-source/", "https://github.com/typst/typst", "Apache-2.0", "Typst.Typst"),
            T("docling", "Docling", documents, "docling", "--version", "Extract structured content from complex documents.", "Docling project", "https://docling-project.github.io/docling/getting_started/installation/", "https://github.com/docling-project/docling", "MIT", notes: "Python application. Model weights may be downloaded when processing documents; model licenses are separate.", kind: ToolKind.PythonApplication),
            T("tesseract", "Tesseract OCR", documents, "tesseract", "--version", "Recognize text in images with local language data.", "Tesseract contributors", "https://tesseract-ocr.github.io/tessdoc/Installation.html", "https://github.com/tesseract-ocr/tesseract", "Apache-2.0", notes: "Language data is separate. Windows third-party builds require manual review."),
            T("agent-browser", "Agent Browser", browser, "agent-browser", "--version", "Control a browser from an agent through structured page references.", "Vercel Labs", "https://agent-browser.dev/installation", "https://github.com/vercel-labs/agent-browser", "Apache-2.0", npm: "agent-browser", dependencies: ["cli/agent-browser"], notes: "CLI only. Downloading a browser with agent-browser install is a separate explicit action.", kind: ToolKind.NodeApplication),
            T("agent-desktop", "Agent Desktop", browser, "agent-desktop", "version", "Inspect desktop accessibility trees and automate supported applications.", "Vercel Labs", "https://github.com/vercel-labs/agent-desktop/blob/main/docs/install.md", "https://github.com/vercel-labs/agent-desktop", "Apache-2.0", npm: "agent-desktop", dependencies: ["cli/agent-desktop"], notes: "Desktop permissions and platform helpers are managed by upstream. No security bypass is applied.", kind: ToolKind.NodeApplication),
            T("playwright-cli", "Playwright CLI", browser, "playwright-cli", "--version", "Automate browser tasks from coding agents.", "Microsoft", "https://playwright.dev/agent-cli/installation", "https://github.com/microsoft/playwright-cli", "Apache-2.0", npm: "@playwright/cli", dependencies: ["cli/playwright-cli"], notes: "Browser installation is separate. This is the agent CLI, not an MCP server.", kind: ToolKind.NodeApplication),
            T("whisper-cpp", "Whisper.cpp", audio, "whisper-cli", "--help", "Transcribe audio locally with separately downloaded speech models.", "ggml-org", "https://github.com/ggml-org/whisper.cpp", "https://github.com/ggml-org/whisper.cpp", "MIT", notes: "Manual CPU/backend setup and model selection. Help may not expose a version; models are not bundled."),
            T("sox", "SoX", audio, "sox", "--version", "Transform and analyze audio files.", "SoX contributors", "https://sourceforge.net/projects/sox/", "https://sourceforge.net/p/sox/code/", "GPL-2.0-or-later / LGPL-2.1-or-later", notes: "Review the age and codec support of the chosen Windows build."),
            T("duckdb", "DuckDB", data, "duckdb", "--version", "Query local data files with an analytical SQL engine.", "DuckDB Foundation", "https://duckdb.org/docs/installation/", "https://github.com/duckdb/duckdb", "MIT"),
            T("jq", "jq", data, "jq", "--version", "Filter and transform JSON data.", "jq contributors", "https://jqlang.org/download/", "https://github.com/jqlang/jq", "MIT", "jqlang.jq"),
            T("yq", "yq", data, "yq", "--version", "Query YAML, JSON, XML and other structured data.", "Mike Farah", "https://github.com/mikefarah/yq#install", "https://github.com/mikefarah/yq", "MIT", "MikeFarah.yq", notes: "This definition is Mike Farah's yq, not the unrelated Python package."),
            T("magika", "Magika", data, "magika", "--version", "Identify file types from their contents.", "Google", "https://github.com/google/magika", "https://github.com/google/magika", "Apache-2.0", notes: "Python and Rust implementations exist. Review environment and bundled model licensing.", kind: ToolKind.PythonApplication),
            T("ripgrep", "ripgrep", dev, "rg", "--version", "Search project files quickly with regular expressions.", "Andrew Gallant", "https://github.com/BurntSushi/ripgrep#installation", "https://github.com/BurntSushi/ripgrep", "MIT / Unlicense", "BurntSushi.ripgrep.MSVC"),
            T("fd", "fd", dev, "fd", "--version", "Find files using concise search patterns.", "sharkdp", "https://github.com/sharkdp/fd#installation", "https://github.com/sharkdp/fd", "MIT / Apache-2.0", "sharkdp.fd"),
            T("ast-grep", "ast-grep", dev, "ast-grep", "--version", "Search and rewrite source code using syntax trees.", "ast-grep contributors", "https://ast-grep.github.io/guide/quick-start.html", "https://github.com/ast-grep/ast-grep", "MIT", notes: "The ambiguous sg executable alias is not automatically probed."),
            T("gh", "GitHub CLI", dev, "gh", "--version", "Manage repository issues, pull requests and workflows.", "GitHub", "https://cli.github.com/", "https://github.com/cli/cli", "MIT", "GitHub.cli"),
            T("uv", "uv", dev, "uv", "--version", "Manage Python projects and isolated tool environments.", "Astral", "https://docs.astral.sh/uv/getting-started/installation/", "https://github.com/astral-sh/uv", "MIT / Apache-2.0", dependencies: ["runtime/uv"], kind: ToolKind.PackageManager) with { Package = uv },
            T("uvx", "uvx", dev, "uvx", "--version", "Run Python tools in isolated environments.", "Astral", "https://docs.astral.sh/uv/guides/tools/", "https://github.com/astral-sh/uv", "MIT / Apache-2.0") with { Package = uv },
            T("pnpm", "pnpm", dev, "pnpm", "--version", "Manage JavaScript dependencies and workspaces.", "pnpm contributors", "https://pnpm.io/installation", "https://github.com/pnpm/pnpm", "MIT", npm: "pnpm", dependencies: ["runtime/pnpm"], kind: ToolKind.PackageManager),
            T("7zip", "7-Zip", dev, "7z", "i", "Inspect and extract common archive formats.", "Igor Pavlov", "https://www.7-zip.org/download.html", "https://github.com/ip7z/7zip", "LGPL-2.1-or-later / BSD-3-Clause / unRAR restriction", "7zip.7zip"),
            T("sqlite", "SQLite CLI", dev, "sqlite3", "--version", "Inspect and query local SQLite databases.", "SQLite", "https://sqlite.org/download.html", "https://sqlite.org/src/", "Public domain", "SQLite.SQLite"),
            T("python", "Python", dev, "python", "--version", "Python runtime.", "Python Software Foundation", "https://www.python.org/downloads/", "https://github.com/python/cpython", "Python-2.0", "Python.Python.3.13", dependencies: ["runtime/python"], kind: ToolKind.Runtime) with { Suggested = false },
            T("node", "Node.js", dev, "node", "--version", "JavaScript runtime.", "OpenJS Foundation", "https://nodejs.org/", "https://github.com/nodejs/node", "MIT", dependencies: ["runtime/node"], kind: ToolKind.Runtime) with
            {
                Suggested = false,
                Package = new("node-lts", ToolInstallMethod.WinGet, NodeLtsId, ["node", "npm"], ["winget"], "Node.js LTS + npm")
            },
            T("npm", "npm", dev, "npm", "--version", "Node package manager.", "npm", "https://docs.npmjs.com/", "https://github.com/npm/cli", "Artistic-2.0", dependencies: ["runtime/npm"], kind: ToolKind.PackageManager) with { Suggested = false },
            T("git", "Git", dev, "git", "--version", "Distributed source control.", "Git contributors", "https://git-scm.com/", "https://github.com/git/git", "GPL-2.0-only", dependencies: ["runtime/git"]) with { Suggested = false }
        ];
    }
}
