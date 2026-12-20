# Voice input — TinyASR models

RTL Terminal ships a small native TinyASR engine. Speech models are available
for on-demand download from Voice Input.

## Models, order and flags

- Unchanged assets use [the TinyASR fork at `fcb04d3`](https://github.com/mirbehnam/tinyasr/tree/fcb04d3b46fde69a6f73461a75567f94d613f0f9/models).
  The new models, revised Kazakh/Kyrgyz and updated TinyLID use
  [TelegramMessenger/TinyASR at `444b8ff`](https://huggingface.co/TelegramMessenger/TinyASR/tree/444b8ff30da9237f4b0e9532bf483d158dde40cb/models)
  and its published LFS sizes and SHA-256 checksums.
- Every model is downloaded on demand, checked against its published size and
  SHA-256, and stored in `%LOCALAPPDATA%\RtlTerminal\Voice\<model>`.
- The list is ordered **Persian → Arabic → English → the rest**, and each card
  shows a flag for every language the model supports (one flag per country, so
  Hindi and Marathi share India's flag and the twelve Arabic dialects share one).
- The model list scrolls; **Advanced settings** scrolls as well.
- Flag images are bundled (public-domain flags from flagcdn.com) so the list works offline.

| Model | Languages | Size (MiB) |
| --- | --- | ---: |
| `en-fa` | Persian, English | 28.7 |
| `fa` | Persian | 34.2 |
| `ar` | Arabic (standard + 11 dialects) | 29.8 |
| `en-ru-uk` | English, Russian, Ukrainian | 31.9 |
| `en-es-it-pt` | English, Spanish, Italian, Portuguese | 30.7 |
| `en-km` | English, Khmer | 28.7 |
| `fr-de` | French, German | 30.8 |
| `zh` | Chinese (Simplified, Traditional) | 35.5 |
| `tr-az` | Turkish, Azerbaijani | 29.9 |
| `hi-mr-ur` | Hindi, Marathi, Urdu | 30.4 |
| `pl-cs-sk` | Polish, Czech, Slovak | 30.3 |
| `bg-sr-hr-bs-sl-mk` | Bulgarian, Serbian, Croatian, Bosnian, Slovenian, Macedonian | 35.1 |
| `ko` | Korean | 36.0 |
| `vi` | Vietnamese | 35.1 |
| `nl-sv-no-da-is-af` | Dutch, Swedish, Norwegian, Danish, Icelandic, Afrikaans | 36.5 |
| `ja` | Japanese (Standard, Hiragana, Katakana) | 37.0 |
| `he` | Hebrew | 36.1 |
| `kk-ky` | Kazakh, Kyrgyz | 36.0 |
| `th-lo` | Thai, Lao | 35.1 |
| `my` | Burmese | 34.2 |
| `uz` | Uzbek (Latin, Mixed, Cyrillic) | 32.6 |
| `id-ms` | Indonesian, Malay | 29.9 |
| `am` | Amharic | 35.0 |
| `be` | Belarusian | 35.1 |
| `bn` | Bengali | 34.2 |
| `el` | Greek | 34.2 |
| `gu-bn-pa-si-or-as` | Gujarati, Bengali, Punjabi, Sinhala, Odia, Assamese | 36.5 |
| `hu-fi-et` | Hungarian, Finnish, Estonian | 36.0 |
| `ka-hy` | Georgian, Armenian | 35.1 |
| `ku` | Kurdish (Kurmanji and Sorani) | 35.1 |
| `lt-lv` | Lithuanian, Latvian | 35.1 |
| `mn` | Mongolian | 35.0 |
| `ro-sq` | Romanian, Albanian | 35.1 |
| `ta-te-kn-ml` | Tamil, Telugu, Kannada, Malayalam | 37.0 |
| `tg` | Tajik | 35.0 |
| `tk` | Turkmen | 35.1 |
| `tt-ba` | Tatar, Bashkir | 36.0 |
| `yue` | Cantonese | 37.9 |

The engines (`tinyasr.dll`, about 1 MiB, and `tinylid.dll`, about 0.2 MiB) are
bundled; each model folder also gets the Silero VAD file
(`silero_vad.onnx.gz`, 1.8 MiB) and the VC++ runtime when needed, and the shared
TinyLID model (`tinylid.bin.gz`, 3.7 MiB) is downloaded once globally.
**Advanced settings → use a model already on this computer** accepts a
folder with the model `.tzf.gz` and the VAD; files are verified and used in
place.

## Engines

| Engine | Behavior |
| --- | --- |
| **Streaming mode** (default) | Audio is pushed to a TinyASR *session* in small chunks; committed words stay and the open sentence's partial words are replaced on every update. The Voice input window shows the live text. In a terminal, only finished words confirmed at a pause are typed (the pending last ten words are previewed next to the toolbar microphone), never edited afterwards; editors replace the changed tail programmatically. |
| **Segment by pause** | The previous behavior: the recorder cuts speech at a pause and transcribes each segment with the file API. The pause (0.5 s by default) and minimum speech level apply only here. |

Every microphone icon (toolbar, Voice input window and Quick Input) shows a small
equalizer-style visualizer cluster under the microphone that grows and shrinks
with the input level while recording. **Tools → Voice input** opens the Voice
input dialog. The toolbar microphone opens that dialog only the first time it is
ever clicked; afterwards a click toggles dictation into the active pane
immediately. While recording, a language combo appears immediately left of the
toolbar microphone, listing the selected model's languages (plus Automatic)
with the current one preselected; changing it applies to the next segment or,
in Streaming mode, to the audio from that moment on as a new segment. Voice
mode is enabled by default. The **Quick Input**
window has its own microphone button: clicking it starts or stops voice typing
into the draft at the caret (turning voice mode on if needed), and
`Ctrl+Shift+Alt+H` toggles the same session from the terminal, an editor or
Quick Input.

In **Streaming mode** the pause and minimum speech level are automatic (the
engine's own VAD and end-of-turn head) and cannot be changed; switching back to
**Segment by pause** restores the saved values.

## Language

- **Automatic** is an explicit choice (the default is the model's first
  language). In **Streaming mode** it no longer trusts the ASR
  decoder to pick between scripts: the separate **TinyLID** language identifier
  (58 languages, about 0.2 MiB engine bundled, a 3.9 MiB model downloaded once
  into `%LOCALAPPDATA%\RtlTerminal\Voice\tinylid` and SHA-256-verified) judges
  the speech itself, following Telegram's dictation rules:
  - the session starts in the last language TinyLID was sure of (otherwise the
    selected model's first language — Persian for the Persian model);
  - verdicts are taken at 1, 2, 5, 10 and 20 s of speech (pauses cut out) and
    after pauses, sure at 85% / 75% / 60% / 50% respectively;
  - a sure different language restarts the session and replays the buffered
    audio in that language; once a language is confirmed, moving away needs 80%;
  - at stop, an unconfirmed recording gets one final verdict on all the speech
    (unsure: the languages TinyLID rates at least 10% are replayed together).
  If the TinyLID model is unavailable (for example offline during setup),
  Automatic falls back to the engine picking between the model's languages.
- In **Segment by pause**, Automatic uses the same sticky TinyLID logic per
  segment (starting from the model's primary language, since inserted segments
  cannot be replayed), so short segments no longer flip between languages.
- The default language when none was ever chosen is the selected model's first
  language — Persian when the model has it — not Automatic.
- The language selector next to the model heading lists the selected model's
  languages (flags and native names) plus **Automatic**. Choosing one pins the
  session to that language (exact codes, including dialects and variants) and
  disables identification. The choice is remembered.

## Transcript handling

- In **Segment by pause**, `VoiceTranscript` merges each segment into one
  committed transcript and drops a whole echo, a repeated suffix, a three-word
  overlap and a single repeated word at a segment boundary, so a pause does not
  write the same words twice.
- In **Streaming mode** the engine's own committed/partial split is used; the
  dialog replaces the partial text on each update. Voice typing is target-aware:
  editors receive full tail replacements, while a terminal receives only
  committed words, released after the next snapshot confirms them unchanged (or
  at finish) — typed text is never erased there, so PowerShell, CMD and TUI
  editors such as Codex cannot be corrupted by a correction. The not-yet-typed
  words are previewed next to the toolbar microphone, capped at the last ten.
  **Advanced settings → Replace partial words in terminal** (off by default)
  opts into live corrections in terminals too, bounded to small local changes
  (at most two words, no sentence end crossed, throttled); anything larger is
  held until it commits.

## Validation (2026-12-10)

- Release build: 0 warnings, 0 errors.
- Offline voice tests cover the 21-model catalog, order, flags, language
  normalization and exact recognition codes, defaults (Automatic language,
  Streaming engine), the transcript merger, the UI cards and the scrollable
  model list.
- Real streaming probe through the live worker: Persian, English and Automatic
  sessions returned the expected committed text with partial text before the
  final pass.
- TinyLID regression probes: the short Persian phrases «سلام، خوبی؟» and
  «فایل را باز کن» (previously decoded as English in Automatic) now stay Persian;
  an English sample on the Persian model switches and replays correctly, and a
  following Persian sample switches back.
- Segmented regression probe (0.5 s pause, Automatic, through the real worker):
  all seven segments of a Persian paragraph now decode as Persian, including
  the first short one and the previously garbled fifth; an English-first
  recording switches before its first segment is decoded. A manual mid-stream
  language switch (`LANG`) starts a new segment in the chosen language.
- Real installs from the pinned fork files recognized the Persian and Arabic
  samples exactly; the published build contains the engines and licenses only,
  no model files.
- The engine version is checked at load time (currently 9).

## Limits

- Windows x64 only, matching the existing voice feature.
- The engine is chosen before a recording. The dialog's language selector is
  disabled while recording; the toolbar combo switches the language of the
  following audio/segments.
- Automatic language selection can still misread very short or ambiguous
  phrases; pick a single language when it is known.
- The optional `tinypar` paragraph model is not used.
- Updating the model list requires updating the pinned sizes and hashes.
- Nava Q5 and Phonon have been removed. Files left by older installs in
  `%LOCALAPPDATA%\RtlTerminal\Voice\nava-q5` and `phonon-2.5` are not deleted
  automatically and can be removed manually.
- Model files remain subject to the upstream GPL-3.0-or-later license.
