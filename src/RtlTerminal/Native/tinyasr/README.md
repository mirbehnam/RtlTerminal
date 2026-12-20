# TinyASR native engine

This directory contains the Rust speech engine used by the optional **TinyASR en-fa**
voice model in RTL Terminal.

- Upstream: https://github.com/dkaraush/tinyasr
- Pinned engine source commit: `d3834d1ef2eaee087522bed93b2a01e93cf98518`
- License: GPL-3.0-or-later (see `LICENSE`). RTL Terminal itself is GPL-3.0-only,
  so the combined distribution is compatible.

Only `runtime/x64/tinyasr.dll` is shipped with the application (about 1 MiB). The
speech model and VAD files are **not** bundled: RTL Terminal downloads them on demand
from the pinned distributions listed in [the model catalog documentation](../../../../docs/voice-tinyasr.md)
and verifies their SHA-256 before use.

## Rebuilding the DLL

The upstream crate is built as a C ABI shared library. `Cargo.toml` is the upstream
file with `[lib] crate-type` changed from `["rlib", "staticlib"]` to `["cdylib"]`.

```powershell
cargo build --release --features c-api --manifest-path src/RtlTerminal/Native/tinyasr/Cargo.toml
Copy-Item src/RtlTerminal/Native/tinyasr/target/release/tinyasr.dll `
  src/RtlTerminal/Native/tinyasr/runtime/x64/tinyasr.dll
```

The app checks `tinyasr_version()` at load time and rejects an engine whose ABI does
not match the model integration. `target/` is ignored by Git.
