# Voice input — TinyASR en-fa

TinyASR en-fa adds a compact, offline Persian/English speech model to
**Voice input**. It is a separate option from Phonon 2.5 ONNX. The upstream
`en-fa` model is bilingual. **Voice input** offers three language modes:

- **Persian** (default): requests `fa` only, so short Persian phrases cannot be
  misread as English.
- **English**: requests `en` only.
- **Automatic**: requests both `fa` and `en`; each pause-delimited segment is
  decoded in each language and the more confident result wins. Very short or
  ambiguous phrases can still be misread, so Persian or English is safer when the
  language is known.

A language still cannot change word-by-word inside one segment.

The transcript merger is adapted from Telegram Android's
`DictationTranscript` (the same dictation package that uses TinyASR): repeated
suffix/prefix text and whole echoes from consecutive segments are removed instead
of being appended twice, and joined text keeps normal spacing and sentence case.

## What ships and what downloads

| Item | Size | Where it lives |
| --- | ---: | --- |
| TinyASR native engine (`tinyasr.dll`) | 1,039,360 bytes (about 1.0 MiB) | Bundled with RTL Terminal under `Native/tinyasr/runtime/x64` |
| Persian/English model (`en-fa.tzf.gz`) | 30,111,631 bytes (about 28.7 MiB) | Downloaded on first use |
| Silero VAD (`silero_vad.onnx.gz`) | 1,936,861 bytes (about 1.8 MiB) | Downloaded on first use |
| Microsoft VC++ desktop runtime | 6,764,349 bytes | Downloaded once if Phonon has not already supplied it |

The model files are **not** part of the installer or the repository. They are
fetched from the pinned upstream commit
`d3834d1ef2eaee087522bed93b2a01e93cf98518` of
[dkaraush/tinyasr](https://github.com/dkaraush/tinyasr), checked against the
published sizes and SHA-256 hashes, and stored next to the engine in
`%LOCALAPPDATA%\RtlTerminal\Voice\tinyasr-en-fa`. The base application grows by
about 1 MiB; the model and VAD are user-initiated downloads.

The engine and models are GPL-3.0-or-later. RTL Terminal is GPL-3.0-only, so the
combined distribution is compatible. The engine source, license and rebuild
instructions are in `src/RtlTerminal/Native/tinyasr`.

## How it works

- `TinyAsrRecognizer` loads the pinned engine from the model folder and checks
  `tinyasr_version()` (currently 9).
- It decompresses both `.gz` files in memory with bounded output, passes them to
  `tinyasr_load`, and keeps the loaded models for the worker's lifetime.
- Recording still uses the existing recorder and pause segmentation (the default
  pause is now 0.5 s). Each finished utterance is sent to the existing
  out-of-process `VoiceWorker`; the `tinyasr_file_*` API runs with the selected
  language mode and beam width 4. Persian and English segments can mix; language
  does not change inside one segment. No network access is used for recognition.
- The native word JSON is joined into the transcript, preserving `join` flags and
  punctuation. Persian cards use right-to-left transcript direction.
- `VoiceTranscript` merges each segment into one committed transcript. It drops a
  whole echo, a repeated suffix of three or more words, a three-or-more-word
  suffix/prefix overlap, and a single repeated word at a segment boundary (when
  the previous text has not ended a sentence). This is the part adapted from
  Telegram's `DictationTranscript`.
- Installation accepts either the managed download or a user-selected local
  folder containing both `.gz` files. Local files are verified and used in place;
  the installer never copies model weights.
- The bundled engine is copied into the model folder and verified again before
  activation. Phonon installations are not modified.
- Nava Q5 has been removed from the model list. Files left by an older install in
  `%LOCALAPPDATA%\RtlTerminal\Voice\nava-q5` are not deleted automatically and can
  be removed manually.

## Validation (2026-12-10)

- Release solution build: 0 warnings, 0 errors.
- Offline voice tests cover the model contract, Persian/English language
  matching, language modes, transcript merging (echo, suffix/prefix overlap and a
  single repeated boundary word), word joining, bounded gzip decoding, the UI
  cards, the 0.5 s default pause and existing download/segmentation regressions.
- The language selector is tested through `VoiceModels.NormalizeLanguage` and
  `VoiceModels.IsRightToLeft`: Persian/Automatic use right-to-left text, English
  uses left-to-right.
- A real installation used the pinned model/VAD from a local folder and the
  bundled engine. A Persian Edge TTS sample (5.21 s) recognized:
  «سلام، این یک آزمایش برای تشخیص گفتار فارسی است.»
  The first request took 0.74 s including model load; the second took 0.19 s.
  Repeating at half amplitude produced the same text.
- Segment-level mixed-language probe through the real worker:
  Persian → «سلام. امروز هوا خوب است.», English → “This is a quick English
  sentence.”, Persian → «دوباره فارسی صحبت می‌کنیم.» Subsequent segments took
  0.12–0.14 s each.
- Calibration with Persian and English TTS segments showed why the default is
  **Persian**, not Automatic: short Persian phrases such as «فایل را باز کن» could
  score higher as English and produce “Fire Boscone” in Automatic mode.
- A single Persian sentence that embedded the words `test`, `config` and
  `settings` without a pause was decoded entirely as Persian and produced
  «تست»، «کنفیگ» و «سرینگ». Word-by-word code-switching inside one segment is not
  provided by this model.
- The installed model folder without model weights measured about 1.9 MiB
  (engine plus VC++ runtime). Model files are additional only when downloaded.

## Limits

- Windows x64 only, matching the existing voice feature.
- The integration still uses the finished-recording API per pause-delimited
  segment, not TinyASR's live streaming session API. The transcript merger fixes
  duplicate/echo text across segments; it cannot recover audio that a segmenter
  cut in the middle of a word.
- The language mode is chosen before a recording; the selector is disabled while
  recording. To mix languages in one recording, choose **Automatic**: a pause
  (0.5 s by default, adjustable in Advanced settings) closes one segment and
  starts another. The chosen mode is remembered.
- Language is chosen once per segment, not per word. An English word or phrase
  spoken without a pause inside a Persian sentence may be transliterated into
  Persian script.
- Automatic mode can misread short or ambiguous phrases. Use Persian or English
  for exact control; the choice is remembered.
- The optional `tinypar` paragraph model is not used. Punctuation comes from the
  ASR model itself.
- Updating the model or engine requires updating the pinned hashes and rerunning
  the real probe. No automatic upstream tracking is performed.
- The model files remain subject to the upstream GPL-3.0-or-later license.
