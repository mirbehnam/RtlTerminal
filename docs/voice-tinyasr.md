# Voice input — TinyASR en-fa

TinyASR en-fa adds a compact, offline Persian/English speech model to
**Voice input**. It is a separate option from Nava Q5 and Phonon 2.5 ONNX. The
upstream `en-fa` model is bilingual. RTL Terminal sends each pause-delimited
speech segment to the engine with both `fa` and `en`; the engine decodes the
segment in each language and keeps the more confident result. It does not switch
language word-by-word inside one segment.

## What ships and what downloads

| Item | Size | Where it lives |
| --- | ---: | --- |
| TinyASR native engine (`tinyasr.dll`) | 1,039,360 bytes (about 1.0 MiB) | Bundled with RTL Terminal under `Native/tinyasr/runtime/x64` |
| Persian/English model (`en-fa.tzf.gz`) | 30,111,631 bytes (about 28.7 MiB) | Downloaded on first use |
| Silero VAD (`silero_vad.onnx.gz`) | 1,936,861 bytes (about 1.8 MiB) | Downloaded on first use |
| Microsoft VC++ desktop runtime | 6,764,349 bytes | Downloaded once if Nava/Phonon has not already supplied it |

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
- Recording still uses the existing recorder and pause segmentation. Each
  finished utterance is sent to the existing out-of-process `VoiceWorker`; the
  full-context `tinyasr_file_*` API runs with both `fa` and `en` and beam width 4.
  For each pause-delimited segment the engine decodes in both languages and keeps
  the more confident result, so Persian and English sentences can mix across
  segments. Language does not change inside one segment. No network access is used
  for recognition.
- The native word JSON is joined into the transcript, preserving `join` flags and
  punctuation. Persian cards use right-to-left transcript direction.
- Installation accepts either the managed download or a user-selected local
  folder containing both `.gz` files. Local files are verified and used in place;
  the installer never copies model weights.
- The bundled engine is copied into the model folder and verified again before
  activation. Other Nava/Phonon installations are not modified.

## Validation (2026-12-10)

- Release solution build: 0 warnings, 0 errors.
- Offline voice tests cover the model contract, Persian/English language
  matching, word joining, bounded gzip decoding, the UI cards and existing
  download/segmentation regressions.
- A real installation used the pinned model/VAD from a local folder and the
  bundled engine. A Persian Edge TTS sample (5.21 s) recognized:
  «سلام، این یک آزمایش برای تشخیص گفتار فارسی است.»
  The first request took 0.74 s including model load; the second took 0.19 s.
  Repeating at half amplitude produced the same text.
- Segment-level mixed-language probe through the real worker:
  Persian → «سلام. امروز هوا خوب است.», English → “This is a quick English
  sentence.”, Persian → «دوباره فارسی صحبت می‌کنیم.» Subsequent segments took
  0.12–0.14 s each.
- A single Persian sentence that embedded the words `test`, `config` and
  `settings` without a pause was decoded entirely as Persian and produced
  «تست»، «کنفیگ» و «سرینگ». Word-by-word code-switching inside one segment is not
  provided by this model.
- The installed model folder without model weights measured about 1.9 MiB
  (engine plus VC++ runtime). Model files are additional only when downloaded.

## Limits

- Windows x64 only, matching the existing voice feature.
- The integration uses the finished-recording API, not TinyASR's live streaming
  session API; the existing recorder supplies pause-based segments. Changing
  between Persian and English requires a pause long enough to close one segment
  and start another (adjustable in Advanced settings; 1.5 s by default).
- Language is chosen once per segment, not per word. An English word or phrase
  spoken without a pause inside a Persian sentence may be transliterated into
  Persian script.
- If exact control is needed, a Persian/English selector could be added later;
  the engine API already accepts multiple languages, but it still selects per
  segment.
- The optional `tinypar` paragraph model is not used. Punctuation comes from the
  ASR model itself.
- Updating the model or engine requires updating the pinned hashes and rerunning
  the real probe. No automatic upstream tracking is performed.
- The model files remain subject to the upstream GPL-3.0-or-later license.
