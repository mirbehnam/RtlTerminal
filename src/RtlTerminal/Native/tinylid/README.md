# TinyLID native engine

This directory contains the Rust spoken-language-identification engine used by
RTL Terminal's **Automatic** language mode for TinyASR models.

- Upstream: https://github.com/dkaraush/tinylid
- Pinned source commit: `64739ceb84a49d2b57bf2b017ac5a70cb6659a4f`
- License: GPL-3.0-or-later (see `LICENSE`).
- Model: `tinylid.bin.gz` from the pinned `mirbehnam/tinyasr` models commit,
  downloaded once into `%LOCALAPPDATA%\RtlTerminal\Voice\tinylid` and verified
  with SHA-256. It is not bundled with the application.

Only `runtime/x64/tinylid.dll` ships with the app (about 0.2 MiB). Verdicts use
Telegram-style confidence steps (85% after 1 s of speech, 75% at 2 s, 60% at 5 s)
with an 80% threshold to move away from a confirmed language; the last sure
language is remembered for the next session.

## Rebuilding the DLL

`Cargo.toml` is the upstream file with `[lib] crate-type` changed from
`["rlib"]` to `["cdylib"]`.

```powershell
cargo build --release --features c-api --manifest-path src/RtlTerminal/Native/tinylid/Cargo.toml
Copy-Item src/RtlTerminal/Native/tinylid/target/release/tinylid.dll `
  src/RtlTerminal/Native/tinylid/runtime/x64/tinylid.dll
```

`target/` is ignored by Git.
