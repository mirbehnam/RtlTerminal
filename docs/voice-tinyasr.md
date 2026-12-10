# Voice input — TinyASR models

RTL Terminal ships a small native TinyASR engine and lets you download every
TinyASR model from inside the app. Phonon 2.5 ONNX remains available as the
multilingual fallback.

## Models, order and flags

- Source: [mirbehnam/tinyasr](https://github.com/mirbehnam/tinyasr) (a
  GPL-3.0-or-later TinyASR fork), pinned to commit
  `d3834d1ef2eaee087522bed93b2a01e93cf98518`.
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

The engine (`tinyasr.dll`, about 1 MiB) is bundled; each model folder also gets
the Silero VAD file (`silero_vad.onnx.gz`, 1.8 MiB) and the VC++ runtime when
needed. **Advanced settings → use a model already on this computer** accepts a
folder with the model `.tzf.gz` and the VAD; files are verified and used in
place.

## Engines

| Engine | Behavior |
| --- | --- |
| **Streaming mode** (default) | Audio is pushed to a TinyASR *session* in small chunks; committed words stay and the open sentence's partial words are replaced on every update. The Voice input window shows the live text. In a terminal, only finished words confirmed at a pause are typed (the pending last ten words are previewed next to the toolbar microphone), never edited afterwards; editors replace the changed tail programmatically. |
| **Segment by pause** | The previous behavior: the recorder cuts speech at a pause and transcribes each segment with the file API. The pause (0.5 s by default) and minimum speech level apply only here. |

Every microphone icon (toolbar, Voice input window and Quick Input) shows a small
equalizer-style visualizer cluster under the microphone that grows and shrinks
with the input level while recording. The **Quick Input**
window has its own microphone button: clicking it starts or stops voice typing
into the draft at the caret (turning voice mode on if needed), and
`Ctrl+Shift+Alt+H` toggles the same session from the terminal, an editor or
Quick Input.

In **Streaming mode** the pause and minimum speech level are automatic (TinyASR's
own VAD and end-of-turn head) and cannot be changed; switching back to
**Segment by pause** restores the saved values. Streaming is used for TinyASR
models only; Phonon always uses **Segment by pause**.

## Language

- **Automatic** is the default: the engine decodes in every language the selected
  model has and keeps the most confident result.
- The language selector next to the model heading lists the selected model's
  languages (flags and native names) plus **Automatic**. Choosing one passes the
  model's exact codes for that language, including dialects and variants.
- The choice is remembered. Automatic can misread very short or ambiguous
  phrases; pick a single language when it is known.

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
- Real installs from the pinned fork files recognized the Persian and Arabic
  samples exactly; the published build contains the engine and license only.
- The engine version is checked at load time (currently 9).

## Limits

- Windows x64 only, matching the existing voice feature.
- The language and engine are chosen before a recording; the selector is
  disabled while recording.
- Automatic language selection can misread short phrases.
- The optional `tinypar` paragraph model and `tinylid` language identification
  are not used.
- Updating the model list requires updating the pinned sizes and hashes.
- Nava Q5 has been removed. Files left by an older install in
  `%LOCALAPPDATA%\RtlTerminal\Voice\nava-q5` are not deleted automatically and
  can be removed manually.
- Model files remain subject to the upstream GPL-3.0-or-later license.
