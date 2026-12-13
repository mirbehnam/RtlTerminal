<div align="center">
  <img src="RtlTerminal.png" width="90" height="90" alt="RTL Terminal">
  <h1>RTL Terminal</h1>
  <p dir="ltr"><strong>English</strong> &lrm;·&lrm; <a href="README.fa.md">فارسی</a> &lrm;·&lrm; <a href="README.ar.md">العربية</a> &nbsp;&lrm;·&lrm;&nbsp; <a href="https://mirbehnam.github.io/RtlTerminal/">Website</a></p>
  <h3 dir="ltr">The Open-Source Windows Terminal Built for AI Agents</h3>
  <p dir="ltr"><strong>Your AI Agents. Your Tools. One Terminal.</strong><br>
  Manage coding agents, find missing tools and dictate prompts offline.<br>Write in English, Persian or Arabic. Explore one-click skill packs on <code>main</code>.</p>
  <p>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=72efca"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases"><img alt="Total release downloads" src="https://img.shields.io/github/downloads/mirbehnam/RtlTerminal/total?style=flat&amp;labelColor=192336&amp;color=72efca"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal"><img alt="GitHub stars" src="https://img.shields.io/github/stars/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  <a href="https://github.com/mirbehnam/RtlTerminal/forks"><img alt="GitHub forks" src="https://img.shields.io/github/forks/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  <a href="LICENSE"><img alt="GPL-3.0-only" src="https://img.shields.io/github/license/mirbehnam/RtlTerminal?style=flat&amp;labelColor=192336&amp;color=a5c9f5"></a>
  </p>
  <a href="https://github.com/mirbehnam/RtlTerminal/releases/latest"><img src="docs/assets/download-button.svg" width="248" alt="Download for Windows"></a>
  <a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-button.svg" width="232" alt="Support RTL Terminal"></a>
  <p dir="ltr"><strong>Windows 10 / 11 · x64</strong> &nbsp;&lrm;·&lrm;&nbsp; Free and open source</p>
</div>

> **Which version should I use?** The [v1.1.12 release](https://github.com/mirbehnam/RtlTerminal/releases/tag/v1.1.12) includes AI Agents, AI Setup Doctor and offline voice typing. For **Skill Library, one-click skill packs, the expanded tool catalog and TinyASR**, [build `main` on Windows](docs/project-layout.md).

<p align="center">
  <a href="docs/assets/repository-stats/discover-dark.png"><img src="docs/assets/repository-stats/discover-dark.png" width="940" alt="Skill Library on main showing searchable packs, sources and featured agent skills"></a><br>
  <sub>Skill Library · Development preview from <code>main</code></sub>
</p>

## Why RTL Terminal?

You open a project to fix a checkout bug. Before you can ask an agent to reproduce it, you need to find the right CLI, get npm on your PATH and set up browser testing.

RTL Terminal puts those steps in the **AI** menu. Check your environment, launch the agent you prefer and keep the test output beside your prompt. On `main`, add the **Browser Quality** pack to just that project.

**Less setup. More building.**

## Quick start

1. [Download the latest Windows installer](https://github.com/mirbehnam/RtlTerminal/releases/latest) and run `RtlTerminal-Setup-…-x64.exe`. Windows 10 version 2004 (build 19041) or later, including Windows 11, is required. The installer includes the runtime.
2. Open **AI → Agents**. Check an existing CLI or choose a supported install method. Sign in with your provider if required.
3. Open your project folder and choose **AI → Launch Agent**. Press **Ctrl+Shift+Space** to draft your first prompt.\n\n> Try this in a new repository — “Read the README and test configuration. Which command runs the checkout tests? Explain what it covers before running anything.”

## Turn your AI agent into a specialist

**Skill Library · `main` preview** &nbsp; [Browse the catalog](https://github.com/mirbehnam/RtlTerminal-Skills) · [Installation guide](docs/skill-library.md)

A skill gives your agent reusable instructions and files. A pack brings related skills together for a job. Open **AI → Skill Library** to find an individual skill or try a pack.

| What you're working on | Pack to explore |
| --- | --- |
| Test a web app in a browser | **Browser Quality** |
| Refine a layout or design system | **UI/UX Pro Max** |
| Work with PDFs, slides and spreadsheets | **Document Processing** |
| Create images, posters and GIFs | **Image & Graphics Studio** |

**Preview once, install together.** Select **Install pack**, review missing tools and choose **Current Project** or **Global**. One confirmation installs the pack in supported agent folders on Windows. WSL skill installation is unavailable. Verified copies are skipped. Prefer to manage dependencies yourself? Choose **Install skill files only**.

<p align="center">
  <a href="docs/assets/image-graphics/global-installed.png"><img src="docs/assets/image-graphics/global-installed.png" width="404" alt="Image and Graphics Studio pack installer showing Image installed, two existing skills reused and ImageMagick installed"></a><br>
  <sub>One new skill, two reused. ImageMagick is ready.</sub>
</p>

- **Find it again offline.** Search the cached catalog and sort by repository forks, stars, name or date. [See a pack with its own repository](docs/assets/repository-stats/independent-pack-dark.png).
- **Check the source.** [Skill details](docs/assets/profiles/details-dark.png) show requirements and provenance. Review the license before installing. RTL Terminal verifies file hashes against the pinned revision.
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

The release includes optional media tools. The expanded **Suggested Tools** view on `main` checks each tool on demand.

- **Install from Doctor on Windows** with a supported provider such as WinGet or npm. Examples include ImageMagick, Pandoc, Typst, GitHub CLI, uv/uvx, pnpm, ripgrep, fd, SQLite, jq, yq, Playwright CLI, Agent Browser and Agent Desktop.
- **One package, two checks.** FFmpeg and FFprobe download together. Doctor verifies each executable independently.
- **Check and install manually.** For tools such as Blender, Godot and Poppler, follow the linked upstream instructions.

[Suggested Tools screenshot](docs/assets/profiles/suggested-dark.png) · [Providers and prerequisites](docs/shared-downloads-and-tools.md)

## Speak your prompts

Press **Ctrl+Shift+Alt+H** to toggle offline voice typing. Download the speech files once, then transcribe on your CPU without a cloud speech subscription. Review the text before sending it.

On `main`, downloadable [TinyASR](https://github.com/mirbehnam/tinyasr) models cover Persian, Arabic, English, Spanish, French, Chinese and [more languages](docs/voice-tinyasr.md). Your agent may still send a submitted prompt to its provider.

### Write better prompts with Quick Input

**Ctrl+Shift+Space** opens a multiline editor with per-session drafts, voice input and mixed-direction text. Paste an image or attach a file to pass its path to the CLI. **Ctrl+Shift+Enter** inserts the draft for review. **Ctrl+Enter** sends it. [Quick Input guide](docs/quick-input.md)

<p align="center">
  <a href="docs/assets/readme/voice.png"><img src="docs/assets/readme/voice.png" width="32%" alt="Downloadable TinyASR speech models by language in the dark theme on main"></a>
  <a href="docs/assets/readme/quick-input.png"><img src="docs/assets/readme/quick-input.png" width="64%" alt="Quick Input in the light theme with a multiline browser test prompt and Insert and Send shortcuts"></a>
</p>

## A terminal that understands your language

**Smart RTL** keeps Persian and Arabic readable alongside English, file paths, numbers and ANSI colors. Unicode text can wrap naturally. Full-screen CLIs still control their own line breaks and layout, so results vary. [Rendering guide](docs/renderer.md)

![An unsent Codex draft mixing Persian, Arabic, English and a source file path](screenshots/codex.png)

<details>
<summary>See Claude Code and OpenCode with local sample responses</summary>

![Claude Code displaying mixed-direction output and a test command](screenshots/claude-code.png)
![OpenCode displaying Persian, Arabic, English and ANSI colors](screenshots/opencode.png)

</details>

## A terminal for everyday work

- **Shells and panes** — Run PowerShell, Command Prompt and WSL in tabs. Split with **Ctrl+Shift+D**, revisit [recent folders](docs/directory-history.md), drop files into a pane and export a session as UTF-8 text. [Shortcuts](docs/keyboard-shortcuts.md)
- **[Terminal macros](docs/macros.md)** — Record an interactive workflow, edit its steps and replay it one prompt at a time.
- **[Proxy Manager](docs/proxy-manager.md)** — Inspect existing proxy settings, choose which scope to change and restore saved configurations.
- **[Make it yours](docs/fonts.md)** — Switch between light and dark themes, choose a font, color your tabs and [change the interface language](docs/ui-language.md).

## Free. Open source. Built independently.

RTL Terminal is free under [GPL-3.0-only](LICENSE). It requires no subscription. You choose your own agents, models and accounts. External providers may charge separately.

A green check verifies installed files. [Free and Hybrid profiles](docs/free-local-mode.md) describe reviewed capabilities. RTL Terminal cannot isolate commands that an agent runs directly or guarantee offline or cost-free execution.

## Support independent development

If RTL Terminal saves you setup time or makes it easier to work in your language, you can help me spend more time on bug fixes, performance, documentation and new features. Support is entirely optional.

<p align="center">
  <a href="https://reymit.ir/mirbehnam?int"><img src="docs/assets/support-button.svg" width="232" alt="Support RTL Terminal"></a>
</p>

Starring or sharing the project helps other developers find it. You can also [report a bug or suggest a feature](https://github.com/mirbehnam/RtlTerminal/issues), improve the [guides](docs/), translate a page, [send a pull request](https://github.com/mirbehnam/RtlTerminal/pulls) or [recommend a skill](https://github.com/mirbehnam/RtlTerminal-Skills/issues). Thank you for helping keep RTL Terminal free.
