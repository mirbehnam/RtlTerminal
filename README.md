<div align="center">
  <img src="RtlTerminal.png" width="90" height="90" alt="RTL Terminal">
  <h1>RTL Terminal</h1>
  <p dir="ltr"><strong>English</strong> &lrm;·&lrm; <a href="README.fa.md">فارسی</a> &lrm;·&lrm; <a href="README.ar.md">العربية</a> &nbsp;&lrm;·&lrm;&nbsp; <a href="https://mirbehnam.github.io/RtlTerminal/">Website</a></p>
  <h3 dir="ltr">The Open-Source Windows Terminal Alternative for AI Agents</h3>
  <p dir="ltr"><strong>Install agent skills and entire skill packs in one click.</strong><br>
  Run Codex, Claude Code or OpenCode in PowerShell, CMD or WSL.<br>
  Find missing tools, dictate prompts offline and read right-to-left text alongside code.</p>
  <p>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=72efca"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases"><img alt="Total release downloads" src="https://img.shields.io/github/downloads/mirbehnam/RtlTerminal/total?style=flat&amp;labelColor=192336&amp;color=72efca"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal"><img alt="GitHub stars" src="https://img.shields.io/github/stars/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal/forks"><img alt="GitHub forks" src="https://img.shields.io/github/forks/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  <a href="LICENSE"><img alt="GPL-3.0-only" src="https://img.shields.io/github/license/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  </p>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases/latest"><img src="docs/assets/download-button.svg" width="248" alt="Download for Windows"></a>
  <a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-button.svg" width="248" alt="Support RTL Terminal"></a>
  <p dir="ltr"><strong>Windows 10 / 11 · x64</strong> &nbsp;&lrm;·&lrm;&nbsp; Free and open source</p>
</div>

> **One-click skill installation** · Open **AI → Skill Library**, pick a skill or pack and review its dependencies. Choose **Current Project** or **Global**, then click **Install** once for all supported Windows agent folders. [Build from source](docs/project-layout.md)

<p align="center">
  <a href="screenshots/codex.png"><img src="screenshots/codex.png" width="940" alt="OpenAI Codex in RTL Terminal with command search instructions in English, Arabic and Persian"></a><br>
  <sub>Codex in RTL Terminal with a local sample response · <a href="screenshots/README.md">More screenshots</a></sub>
</p>

## Why choose RTL Terminal?

Looking for the best Windows Terminal alternative for your AI coding workflow? Start with a task you already do. Say you need to reproduce a checkout bug in two browsers.

Check npm in **AI Setup Doctor**, then open **Skill Library** to install the **Browser Quality** pack for this project. Launch your preferred agent and keep its test output in a split pane beside your code.

**Less setup. More building.**

## Quick start

1. [Download the latest Windows installer](https://github.com/mirbehnam/RtlTerminal/releases/latest) and run `RtlTerminal-Setup-…-x64.exe`. Windows 10 version 2004 (build 19041) or later, including Windows 11, is required. The installer includes the runtime.
2. Open **AI → Agents**. Check an existing CLI or choose a supported install method. Sign in with your provider if required.
3. Open your project folder and choose **AI → Launch Agent**. Press **Ctrl+Shift+Space** to draft your first prompt.

> Try this in a new repository — “Read the README and test configuration. Which command runs the checkout tests? Explain what it covers before running anything.”

## One-click installation for agent skills and skill packs

**Skill Library** &nbsp; [Browse the catalog](https://github.com/mirbehnam/RtlTerminal-Skills) · [Installation guide](docs/skill-library.md)

A skill gives your agent reusable instructions and files. A pack brings related skills together for a job. Open **AI → Skill Library** to find an individual skill or try a pack.

| What you're working on | Pack to explore |
| --- | --- |
| Test a web app in a browser | **Browser Quality** |
| Refine a layout or design system | **UI/UX Pro Max** |
| Work with PDFs, slides and spreadsheets | **Document Processing** |
| Create images, posters and GIFs | **Image & Graphics Studio** |

**Preview once, install together.** Select **Install pack**, review missing tools and choose **Current Project** or **Global**. One confirmation installs the pack in supported agent folders on Windows. WSL skill installation is unavailable. Verified copies are skipped. Prefer to manage dependencies yourself? Choose **Install skill files only**.

![Searchable packs and featured skills in Skill Library](docs/assets/repository-stats/discover-dark.png)

<p align="center">
  <a href="docs/assets/readme/pack-installed.png"><img src="docs/assets/readme/pack-installed.png" width="404" alt="Full-Stack Developer installer showing two skills, Node.js and the FFmpeg package"></a><br>
  <sub>Full-Stack Developer · Sample installation with one new skill and one verified copy reused.</sub>
</p>

- **Find it again offline.** Search the cached catalog and sort by repository forks, stars, name or date. [See a pack with its own repository](docs/assets/repository-stats/independent-pack-dark.png).
- **Check the source.** [Skill details](docs/assets/readme/skill-details.png) show requirements and provenance. Review the license before installing. RTL Terminal verifies file hashes against the pinned revision.
- **Clean up in one place.** One inventory card groups managed copies across projects and agents. [Uninstall](docs/skill-universal-installation.md) protects modified files and leaves shared tools in place.

## Your AI agents. Your choice.

The **AI Agent Manager** under **AI → Agents** checks versions, locations and installation methods. Inspect Windows and each WSL distribution separately. **AI → Launch Agent** opens a runnable CLI in its environment.

| Agent | Windows setup |
| --- | --- |
| OpenAI Codex CLI, Claude Code, MiMo Code | Install through npm. Updates depend on the detected installation method. |
| Antigravity CLI | Use Google's installer and the CLI's native updater. |
| OpenCode | Install the standalone binary manually. RTL Terminal can detect it or locate an existing executable. |

[Agent setup and update options](docs/ai-agents.md) · [WSL guide](docs/wsl-behavior.md)

## Fix your environment. Get back to work.

**AI → AI Setup Doctor** checks runtimes, PATH and configuration. See why a command is missing, review the proposed repair and recheck the result. Doctor requires administrator access. Windows prompts for approval if needed. [Supported repairs](docs/doctor-repairs.md)

<p align="center">
  <a href="docs/assets/readme/agents.png"><img src="docs/assets/readme/agents.png" width="32%" alt="AI Agents showing five detected CLIs, install methods and an available Codex update"></a>
  <a href="docs/assets/readme/doctor.png"><img src="docs/assets/readme/doctor.png" width="64%" alt="AI Setup Doctor sample scan with separate install actions for missing npm and Git"></a><br>
  <sub>Agent versions and a sample Doctor scan. Select either screenshot to enlarge.</sub>
</p>

### Developer tools, when you need them

Open **Suggested Tools** in Doctor to check individual tools and see available installation options.

- **Install from Doctor on Windows** with a supported provider such as WinGet or npm. Examples include ImageMagick, Pandoc, Typst, GitHub CLI, uv/uvx, pnpm, ripgrep, fd, SQLite, jq, yq, Playwright CLI, Agent Browser and Agent Desktop.
- **One package, two checks.** FFmpeg and FFprobe download together. Doctor verifies each executable independently.
- **Check and install manually.** For tools such as Blender, Godot and Poppler, follow the linked upstream instructions.

[Suggested Tools screenshot](docs/assets/readme/suggested-tools.png) · [Providers and prerequisites](docs/shared-downloads-and-tools.md)

## Speak your prompts

Press **Ctrl+Shift+Alt+H** to toggle offline voice typing. Download the speech files once, then transcribe on your CPU without a cloud speech subscription. Review the text before sending it.

Downloadable [TinyASR](https://github.com/mirbehnam/tinyasr) models cover Persian, Arabic, Hebrew, Urdu, English, Spanish, French, Chinese and [more languages](docs/voice-tinyasr.md). Your agent may still send a submitted prompt to its provider.

### Write better prompts with Quick Input

**Ctrl+Shift+Space** opens a multiline editor with per-session drafts, voice input and mixed-direction text. Paste an image or attach a file to pass its path to the CLI. **Ctrl+Shift+Enter** inserts the draft for review. **Ctrl+Enter** sends it. [Quick Input guide](docs/quick-input.md)

<p align="center">
  <a href="docs/assets/readme/voice.png"><img src="docs/assets/readme/voice.png" width="32%" alt="Downloadable TinyASR speech models by language in the dark theme"></a>
  <a href="docs/assets/readme/quick-input.png"><img src="docs/assets/readme/quick-input.png" width="64%" alt="Quick Input in the light theme with a multiline browser test prompt and Insert and Send shortcuts"></a>
</p>

## A terminal that understands your language

**Smart RTL** keeps Persian and Arabic readable alongside English, file paths, numbers and ANSI colors. Unicode text can wrap naturally. Full-screen CLIs still control their own line breaks and layout, so results vary. [Rendering guide](docs/renderer.md)

[More screenshots · Claude Code & OpenCode](screenshots/README.md)

<details>
<summary>See OpenCode with a local sample response</summary>

![OpenCode displaying Persian, Arabic, English and ANSI colors](screenshots/opencode.png)

</details>

## A terminal for everyday work

- **Shells and panes** — Run PowerShell, Command Prompt and WSL in tabs. Split with **Ctrl+Shift+D**, revisit [recent folders](docs/directory-history.md), drop files into a pane and export a session as UTF-8 text. [Shortcuts](docs/keyboard-shortcuts.md)
- **[Terminal macros](docs/macros.md)** — Record an interactive workflow, edit its steps and replay it one prompt at a time.
- **[Proxy Manager](docs/proxy-manager.md)** — Inspect existing proxy settings, choose which scope to change and restore saved configurations.
- **[Make it yours](docs/fonts.md)** — Switch between [light](screenshots/rtl-terminal-light.png) and [dark](screenshots/rtl-terminal-dark-palette.png) themes, choose a font, color your tabs and [change the interface language](docs/ui-language.md).

## Free. Open source. Built independently.

Read the [privacy policy](https://mirbehnam.github.io/RtlTerminal/privacy.html) for local storage, downloads, third-party agents and deletion controls.

RTL Terminal is free under [GPL-3.0-only](LICENSE). It requires no subscription. You choose your own agents, models and accounts. External providers may charge separately.

A green check verifies installed files. [Free and Hybrid profiles](docs/free-local-mode.md) describe reviewed capabilities. RTL Terminal cannot isolate commands that an agent runs directly or guarantee offline or cost-free execution.

## Code signing policy

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- **Committers and reviewers:** [Behnam Tajadini (`@mirbehnam`)](https://github.com/mirbehnam)
- **Approvers:** [Behnam Tajadini (`@mirbehnam`)](https://github.com/mirbehnam)
- **Build and approval process:** Signed releases are built from public source code on GitHub Actions, and every signing request requires manual approval. External pull requests are reviewed before merging.
- **Privacy policy:** See the [RTL Terminal Privacy Policy](https://mirbehnam.github.io/RtlTerminal/privacy.html) (source: [PRIVACY.md](PRIVACY.md)) for details on local storage, update checks, optional downloads, and third-party tools and AI agents.
- **Security policy:** See [SECURITY.md](SECURITY.md) for reporting vulnerabilities.

See also the [web version of this code signing policy](https://mirbehnam.github.io/RtlTerminal/code-signing.html).

## Support independent development

If RTL Terminal saves you setup time or makes it easier to work in your language, you can help me spend more time on bug fixes, performance, documentation and new features. Support is entirely optional.

<p align="center">
  <a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-button.svg" width="248" alt="Support RTL Terminal"></a>
</p>

Starring or sharing the project helps other developers find it. You can also [report a bug or suggest a feature](https://github.com/mirbehnam/RtlTerminal/issues), improve the [guides](docs/), translate a page, [send a pull request](https://github.com/mirbehnam/RtlTerminal/pulls) or [recommend a skill](https://github.com/mirbehnam/RtlTerminal-Skills/issues). Thank you for helping keep RTL Terminal free.

## Right-to-left typing in Windows

<p dir="rtl" lang="fa"><strong>فارسی</strong> · در ترمینال ویندوز فارسی تایپ کنید، پرامپت را با صدا بنویسید و نتیجه را کنار کد انگلیسی بخوانید. <a href="README.fa.md">راهنمای فارسی</a></p>
<p dir="rtl" lang="ar"><strong>العربية</strong> · اكتب بالعربية في طرفية ويندوز واقرأ مخرجات الأوامر بجوار الشيفرة الإنجليزية. يمكنك أيضًا إملاء النص دون اتصال. <a href="README.ar.md">الدليل العربي</a></p>
<p dir="rtl" lang="he"><strong>עברית</strong> · אפשר להקליד בעברית בטרמינל של Windows ולקרוא טקסט מימין לשמאל לצד פקודות, קוד ושמות קבצים באנגלית.</p>
<p dir="rtl" lang="ur"><strong>اردو</strong> · ونڈوز ٹرمینل میں اردو ٹائپ کریں، انگریزی کمانڈز کے ساتھ اردو متن دائیں سے بائیں پڑھیں اور اپنی آواز سے پرامپٹ لکھیں۔</p>
<p dir="rtl" lang="ps"><strong>پښتو</strong> · د وینډوز په ټرمینل کې پښتو ولیکئ او د انګلیسي کوډ تر څنګ یې له ښي لوري کیڼ لوري ته ولولئ.</p>
