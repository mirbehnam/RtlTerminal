# Virtualized renderer experiment

## Integration status

This document records the historical August 2026 experiment. Its branch was
merged into the current source tree in December 2026 without restoring the
obsolete root-level window or `TerminalViewport` files. The maintained
implementations are `src/RtlTerminal/Controls/TerminalView.cs`,
`src/RtlTerminal/Terminal/TerminalBuffer.cs`, and
`src/RtlTerminal/Terminal/ConPtySession.cs`.

The current renderer already virtualizes row drawings and supports the terminal
protocols listed below. Merge conflicts retain the current parser, session
lifecycle, synchronized input writes, and newer RTL/TUI behavior. The original
experiment remains available in Git history at `6f060b0`.

The architecture and manual checklist below describe the original experiment,
including its former project paths; they are not current build instructions.

## Original experiment

This branch replaces the `RichTextBox`/`FlowDocument` terminal surface with a
purpose-built `TerminalViewport` control. The main branch is intentionally not
modified, so the renderer can be evaluated before merging.

## Architecture

- The terminal parser owns the screen and scrollback buffer.
- ConPTY output is parsed continuously on the reader thread.
- Immutable snapshots are created at most once per 50 ms paint tick, rather
  than once for every output chunk.
- The viewport draws only the visible rows plus two guard rows with
  `DrawingContext` and `FormattedText`; it never creates one WPF paragraph per
  history row.
- Smart RTL is decided per line. WPF's Unicode BiDi shaping is used only for
  the visible text, while terminal cursor, selection, colors, bold, italic,
  dim, and cell backgrounds stay cell-based.

This follows the same separation of concerns used by Windows Terminal: the
terminal core owns state, while the renderer consumes invalidated state and
paints a viewport. It is an original implementation and does not copy the
Windows Terminal renderer source.

## TUI compatibility added

- primary and secondary device attributes
- cursor-position and terminal-status reports
- window size reports
- OSC foreground/background/cursor color queries
- alternate-screen isolation
- synchronized-output suppression
- focus reporting
- SGR and legacy mouse reporting (hold Shift to select text)
- bracketed paste
- Kitty keyboard-protocol capability query
- DEC private-mode reports used during OpenCode startup
- safe handling of xterm `modifyOtherKeys`

## Manual test checklist

1. Run `dotnet run --project RtlTerminal.csproj`.
2. Start `opencode`, resize the window, switch screens, and use its mouse UI.
3. Hold Shift while dragging to select and copy terminal text.
4. Paste multiline text and verify that OpenCode receives one bracketed paste.
5. Produce several thousand history lines and scroll quickly in both LTR and
   Smart RTL modes.
6. Verify mixed Persian/English text, parentheses, colors, bold, italic, and
   the cursor position.

