# Cell renderer

The WPF window now hosts `TerminalView`, a drawing surface inside a scroll viewer.
It consumes the existing immutable `TerminalSnapshot`; ConPTY and the VT parser
remain responsible for process input/output and terminal protocol semantics.

Only visible rows are laid out. Visible layouts and shaped text are cached;
scrollback does not create a document tree or a WPF element for every cell.
Recently visited rows retain both shaped layouts and their WPF drawing visuals
within a bounded margin around the viewport. Small scroll reversals reuse these
visuals; resizing, font changes and theme changes invalidate them. Removed
snapshot rows are evicted immediately. The scroll gutter is a fixed 10 DIPs,
including while hovered, so its indicator can expand without resizing the text.
Mouse-wheel input follows the Windows lines-per-notch setting (including page
scrolling), applies partial deltas immediately to the target, and coalesces input.
Visible views animate the movement over 120 ms when Windows client-area animation
is enabled. The animation stops on completion, unloading or explicit positioning.
History navigation releases output-follow mode before the first animation frame.
Direct thumb dragging remains pixel-based. Parent
Ctrl+wheel zoom and application mouse reporting retain priority over history scrolling.

Cell metrics preserve the selected font's fractional advance and use its own
line spacing. The text surface uses grayscale antialiasing and ideal formatting.
Single emoji with COLR v0 layers in the Windows Segoe UI Emoji font are composed
from the font's palette and glyph outlines. Text presentation selectors and
symbols provided by the selected Nerd Font keep that font's appearance. Unsupported
color formats and joined sequences use ordinary WPF shaping. The palette is
loaded on the first eligible emoji and drawings have a bounded per-view cache.

Uniform Persian/Arabic words share formatted text and relative character-hit
bounds across rows in a bounded, per-view cache. Mixed ANSI formatting and links
are kept separate; font, DPI and theme changes invalidate cached shaping.

OSC 8 hyperlinks retain a hidden destination on each written cell. Both BEL and
ESC-backslash terminators work across split reads, and optional parameters such
as `id` are accepted. SGR resets do not close a link; an empty OSC 8 destination
does. Hyperlinks survive scrollback, automatic wrapping and zoom reflow, and are
exported as labelled anchors in HTML previews. Ctrl+click opens HTTP, HTTPS and
mailto destinations; other schemes and control characters remain inert. Explicit
destinations take precedence over URL detection within the label.
Hovering a link shows its full destination in a wrapping, left-to-right tooltip
alongside the Ctrl+click hint; leaving the link or scrolling dismisses it.
Erased cells do not acquire links, and hidden text is never exported as a clickable anchor.
Applications must emit OSC 8 sequences to use labelled links; plain Markdown or
an application's textual URL fallback is not rewritten into a hidden link.

HTTP/HTTPS and www links are detected across automatic line wraps, with each
visible fragment opening the complete address in both the terminal and HTML
preview. Explicit newlines remain boundaries. Concealed URL portions are not
exposed through a clickable visible prefix. Visible-row link maps are cached
and refreshed when output changes.

Zoom changes the font immediately and waits 180 ms after the last zoom action
before resizing the shell grid. Normal-screen resizing joins soft wraps and
reflows text into the new columns, moving overflow into retained history instead
of cropping it. Explicit newlines, styles and grapheme cells are preserved.
Alternate-screen applications keep a fixed grid; their saved main screen is
reflowed separately. The configured history limit still applies after reflow.
Common box-drawing characters are drawn geometrically to join across cells.
Block elements U+2580–U+259F use cell-relative rectangles (shades use blended
foreground/background colors). Graphics have hard edges and font metrics are
rounded to physical pixels. The themed scroll gutter remains allocated when empty,
so history growth does not change the PTY's column count.
Other characters use WPF text shaping and font fallback. Emoji use Segoe UI Emoji;
color emoji and flag appearance depend on the platform's text renderer.

Smart RTL preserves the existing directional-span policy. Normal RTL lines are
right aligned. Alternate-screen lines retain their terminal-grid origin while
RTL spans are shaped together. Selection and copying use logical Unicode offsets,
so copied Persian is not visually reversed. Cursor and hit testing use the same
cell placements. The renderer does not implement a new Unicode bidi algorithm.

Existing keyboard sequences, bracketed paste, clipboard files/images, mouse and
focus reporting, session export, tabs, history limits, font settings, and update
checks remain in the window/backend. Ctrl+click opens links; Ctrl+Shift+A selects
all retained text. Scroll offset and selection are saved separately for each tab.

Proxy UI, persistence, and process-environment overrides have been removed. Shells
inherit the normal parent process environment; this does not modify Windows proxy
settings or external applications' environment configuration.

Verification on Windows:

```powershell
dotnet build RtlTerminal.sln -c Release
dotnet run --project tests/RtlTerminal.BufferTests -c Release
dotnet run --project tests/RtlTerminal.RenderTests -c Release
```

Render tests create offscreen WPF images under `artifacts/render-checks` for mixed RTL,
block continuity at 96/120/144 DPI, incremental-versus-fresh redraw equality,
stable viewport width and row-cache invalidation, in addition to
ANSI styles, selection, alternate screen, and large scrollback. These smoke tests
do not replace interactive checks with actual OpenCode/Claude/Codex installations,
IME input, clipboard operations, multiple DPI settings, and different fonts.

Buffer regressions cover immediate CR, pending autowrap across SGR, status
redraw split at every input boundary, and wide-character erasure. These catch
specific cursor/redraw defects but do not prove that every observed live duplicate
line has the same cause; that requires reproducing the original output stream.

Theme regressions distinguish indexed ANSI colors from identical explicit RGB
values, including independent SGR resets. Pixel checks exercise light-mode
foreground/background mapping and a dark/light/dark round trip, and verify active
default-color replies to OSC 10/11/12. Palette indexes 16–255 and explicit RGB
colors are preserved; applications that choose their own colors may need their
own light theme.
