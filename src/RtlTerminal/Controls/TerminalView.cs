using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace RtlTerminal;

/// <summary>A cell-based terminal surface. Only visible rows are shaped and drawn.</summary>
public sealed class TerminalView : ContentControl
{
    private readonly ScrollViewer _scroll;
    private readonly Surface _surface;
    private readonly TextBlock _linkAddress = new()
    {
        MaxWidth = 600,
        TextWrapping = TextWrapping.Wrap,
        FlowDirection = FlowDirection.LeftToRight
    };
    private readonly ToolTip _linkToolTip = new();
    private Uri? _hoveredLink;
    private TerminalSnapshot? _snapshot;
    private long _sourceScrollbackStart;
    private bool _smartRtl;
    private bool _rowRtl;
    private double _cellWidth = 8.5, _lineHeight = 18;
    private (int Row, int Offset)? _anchor, _end;
    private bool _dragging;
    private readonly Dictionary<int, RowLayout> _layouts = [];
    private readonly Dictionary<TerminalColor, Brush> _brushes = [];
    private string _fontKey = string.Empty;
    private readonly Dictionary<(string Text, TerminalStyle Style, bool Link), FormattedText> _glyphCache = [];
    private readonly Dictionary<(string Text, TerminalStyle Style), ShapedWord> _wordCache = [];
    private readonly TerminalColorGlyphs _colorGlyphs = new();
    private double _pendingWheelPixels;
    private System.Windows.Threading.DispatcherOperation? _wheelOperation;
    private System.Windows.Threading.DispatcherTimer? _wheelAnimation;
    private double _wheelStartOffset, _wheelTargetOffset;
    private long _wheelStartedAt;
    private readonly Dictionary<int, IReadOnlyList<TerminalLinkSpan>> _rowLinks = [];
    public event Action<Uri>? LinkRequested;
    public event Action? HistoryScrollRequested;
    public bool HasSelection => _anchor is not null && _end is not null && _anchor != _end;
    public bool IsSelecting => _dragging;
    public double VerticalOffset => _scroll.VerticalOffset;
    public double ViewportWidth => _scroll.ViewportWidth;
    public double ViewportHeight => _scroll.ViewportHeight;
    public bool IsUpdatingScroll { get; private set; }
    public double LineHeight => _lineHeight;
    public ((int Row, int Offset)? Anchor, (int Row, int Offset)? End) SelectionState
    {
        get => (_anchor, _end);
        set { (_anchor, _end) = value; _surface.InvalidateVisual(); }
    }

    public TerminalView()
    {
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/RtlTerminal;component/Controls/TerminalScrollBar.xaml", UriKind.Relative)
        });
        ApplyScrollBarColors();
        Focusable = true;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        FocusVisualStyle = null;
        _surface = new Surface(this) { VerticalAlignment = VerticalAlignment.Top };
        _linkToolTip.Content = _linkAddress;
        ToolTipService.SetInitialShowDelay(_surface, 350);
        ToolTipService.SetShowDuration(_surface, 30000);
        _scroll = new ScrollViewer
        {
            Content = _surface,
            // Reserve a stable gutter: history appearing must not resize the PTY.
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false,
            VerticalContentAlignment = VerticalAlignment.Top,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Focusable = false
        };
        Content = _scroll;
        // Window-level Ctrl+wheel and application mouse reporting get first refusal
        // during tunneling, before the event reaches this ScrollViewer.
        _scroll.PreviewMouseWheel += (_, e) =>
        {
            if (e.Handled || (Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
            QueueWheelScroll(e.Delta, SystemParameters.WheelScrollLines);
            e.Handled = true;
        };
        _scroll.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent,
            new System.Windows.Controls.Primitives.DragStartedEventHandler((_, _) => CancelWheelScroll()));
        Unloaded += (_, _) => { CancelWheelScroll(); UpdateLinkHover(null); };
        _scroll.SetBinding(MarginProperty, new System.Windows.Data.Binding(nameof(Padding)) { Source = this });
        _scroll.ScrollChanged += (_, e) =>
        {
            if (e.VerticalChange != 0 || e.ViewportWidthChange != 0) UpdateLinkHover(null);
            // Scrolling and history growth do not change existing row geometry.
            if (e.ViewportWidthChange != 0) { _layouts.Clear(); _surface.RetainRows(0, 0); }
            _surface.InvalidateVisual();
        };
        SizeChanged += (_, _) => { _layouts.Clear(); _surface.RetainRows(0, 0); _surface.InvalidateVisual(); };
        _surface.MouseLeftButtonDown += BeginSelection;
        _surface.MouseMove += ExtendSelection;
        _surface.AddHandler(Mouse.MouseMoveEvent, new MouseEventHandler((_, e) =>
        {
            UpdateLinkHover(LinkAt(e.GetPosition(_surface)));
        }), true);
        _surface.ToolTipOpening += (_, e) =>
        {
            UpdateLinkHover(LinkAt(Mouse.GetPosition(_surface)));
            if (_hoveredLink is null) e.Handled = true;
        };
        _surface.MouseLeave += (_, _) => UpdateLinkHover(null);
        _surface.MouseLeftButtonUp += (_, e) =>
        {
            if (!_dragging) return;
            _dragging = false;
            _surface.ReleaseMouseCapture();
            e.Handled = true;
        };
    }

    public void Present(TerminalSnapshot snapshot, bool smartRtl, double cellWidth,
        double lineHeight, bool followOutput, bool rowRtl = false)
    {
        // Reflow the presentation only; application cursor commands still target the VT grid.
        var sourceStart = snapshot.ScrollbackStartIndex;
        var visualOrder = snapshot.ClaudeLayout ? TuiCompatibility.ReadClaudeVisualOrder(snapshot) ?? _claudeVisualOrder : _claudeVisualOrder;
        var compatibilityChanged = _snapshot?.PreserveTuiGrid != snapshot.PreserveTuiGrid || _snapshot?.ClaudeLayout != snapshot.ClaudeLayout || visualOrder != _claudeVisualOrder;
        _claudeVisualOrder = visualOrder;
        if (sourceStart != _sourceScrollbackStart || lineHeight != _lineHeight ||
            _snapshot?.Modes.AlternateScreen != snapshot.Modes.AlternateScreen) CancelWheelScroll();
        if (sourceStart != _sourceScrollbackStart) ClearSelection();
        _sourceScrollbackStart = sourceStart;
        // Claude's visual-order output is already wrapped by its own bidi renderer.
        // Reflowing those cells as logical paragraphs would reorder wrapped responses.
        if (smartRtl && !(snapshot.ClaudeLayout && visualOrder && !rowRtl)) snapshot = TerminalWordWrap.Reflow(snapshot);
        IsUpdatingScroll = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
            () => IsUpdatingScroll = false);
        var trimmed = _snapshot is null ? 0 : snapshot.ScrollbackStartIndex - _snapshot.ScrollbackStartIndex;
        if (_snapshot?.Modes.AlternateScreen != snapshot.Modes.AlternateScreen)
            ClearSelection();
        else if (trimmed > 0)
        {
            if (_anchor is { } a && _end is { } b && a.Row >= trimmed && b.Row >= trimmed)
            { _anchor = (a.Row - (int)trimmed, a.Offset); _end = (b.Row - (int)trimmed, b.Offset); }
            else ClearSelection();
        }
        var fontKey = $"{FontFamily.Source}|{FontSize}|{FontWeight}|{FontStyle}|{VisualTreeHelper.GetDpi(this).PixelsPerDip}";
        var sameFrame = _snapshot is { } previous && trimmed == 0 &&
            _smartRtl == smartRtl && _rowRtl == rowRtl && _cellWidth == cellWidth &&
            _lineHeight == lineHeight && _fontKey == fontKey && previous.Modes == snapshot.Modes &&
            previous.CursorVisible == snapshot.CursorVisible && previous.CursorRow == snapshot.CursorRow &&
            previous.CursorColumn == snapshot.CursorColumn && previous.Lines.Count == snapshot.Lines.Count &&
            previous.Lines.Zip(snapshot.Lines).All(pair => ReferenceEquals(pair.First, pair.Second) ||
                pair.First.CellLength == pair.Second.CellLength && pair.First.WrappedFromPrevious == pair.Second.WrappedFromPrevious && pair.First.Runs.SequenceEqual(pair.Second.Runs));
        sameFrame &= !compatibilityChanged;
        if (!sameFrame) _rowLinks.Clear();
        if (compatibilityChanged || trimmed != 0 || _smartRtl != smartRtl || _rowRtl != rowRtl || _cellWidth != cellWidth ||
            _lineHeight != lineHeight || _fontKey != fontKey ||
            _snapshot?.Modes.AlternateScreen != snapshot.Modes.AlternateScreen)
        {
            _layouts.Clear();
            _surface.RetainRows(0, 0);
        }
        if (_fontKey != fontKey) { _glyphCache.Clear(); _wordCache.Clear(); }
        _fontKey = fontKey;
        _snapshot = snapshot;
        _smartRtl = smartRtl;
        _rowRtl = rowRtl;
        _cellWidth = cellWidth;
        _lineHeight = lineHeight;
        _surface.Height = Math.Max(lineHeight, snapshot.Lines.Count * lineHeight);
        if (!sameFrame) _surface.InvalidateVisual();
        if (followOutput) { CancelWheelScroll(); _scroll.ScrollToEnd(); }
        else if (trimmed > 0) _scroll.ScrollToVerticalOffset(Math.Max(0, VerticalOffset - trimmed * lineHeight));
    }

    public string CreateHtmlPreview(HtmlPreviewScope scope = HtmlPreviewScope.CurrentPage)
    {
        if (_snapshot is null) return TerminalHtmlExporter.Create([], BundledFonts.DisplayName(FontFamily), FontSize, _lineHeight);
        var first = Math.Max(0, (int)Math.Floor(VerticalOffset / _lineHeight));
        var last = Math.Min(_snapshot.Lines.Count, (int)Math.Ceiling((VerticalOffset + ViewportHeight) / _lineHeight));
        if (scope == HtmlPreviewScope.EntireHistory) { first = 0; last = _snapshot.Lines.Count; }
        else if (scope == HtmlPreviewScope.RecentToEnd)
        {
            first = Math.Max(0, (int)Math.Floor((VerticalOffset - 2 * ViewportHeight) / _lineHeight));
            last = _snapshot.Lines.Count;
        }
        return TerminalHtmlExporter.Create(_snapshot.Lines.Skip(first).Take(Math.Max(0, last - first)).ToArray(),
            BundledFonts.DisplayName(FontFamily), FontSize, _lineHeight, FontWeight.ToOpenTypeWeight() >= 600, FontStyle != FontStyles.Normal);
    }

    public void RefreshTheme()
    {
        ApplyScrollBarColors();
        _layouts.Clear();
        _surface.RetainRows(0, 0);
        _glyphCache.Clear();
        _wordCache.Clear();
        _surface.InvalidateVisual();
    }

    // Kept on the view itself so the scrollbar is themed without application resources.
    private void ApplyScrollBarColors()
    {
        Resources["ScrollTrackBrush"] = new SolidColorBrush(AppTheme.ScrollTrack);
        Resources["ScrollThumbBrush"] = new SolidColorBrush(AppTheme.ScrollThumb);
        Resources["ScrollThumbHoverBrush"] = new SolidColorBrush(AppTheme.ScrollThumbHover);
        Resources["ScrollThumbPressedBrush"] = new SolidColorBrush(AppTheme.ScrollThumbPressed);
    }

    public void Clear()
    {
        UpdateLinkHover(null);
        CancelWheelScroll();
        _snapshot = null;
        _rowLinks.Clear();
        _layouts.Clear();
        _surface.Height = _lineHeight;
        ClearSelection();
        _surface.InvalidateVisual();
    }

    public void ScrollToVerticalOffset(double offset)
    {
        CancelWheelScroll();
        _scroll.ScrollToVerticalOffset(offset);
    }

    private void CancelWheelScroll()
    {
        _wheelOperation?.Abort();
        _wheelOperation = null;
        _wheelAnimation?.Stop();
        _pendingWheelPixels = 0;
    }

    private void QueueWheelScroll(int delta, int wheelLines)
    {
        if (wheelLines == 0) { CancelWheelScroll(); return; }
        var lines = wheelLines < 0 ? Math.Max(1, (int)Math.Floor(ViewportHeight / _lineHeight)) : wheelLines;
        _pendingWheelPixels -= (double)delta / Mouse.MouseWheelDeltaForOneLine * lines * _lineHeight;
        if (delta == 0 || _wheelOperation is not null) return;
        _wheelOperation = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            _wheelOperation = null;
            var pixels = _pendingWheelPixels;
            _pendingWheelPixels = 0;
            if (pixels == 0) return;
            // This is deliberate user navigation, even if an output frame has
            // not yet reached its idle callback. Let the pane leave follow mode.
            IsUpdatingScroll = false;
            var previous = _wheelAnimation?.IsEnabled == true ? _wheelTargetOffset : VerticalOffset;
            _wheelTargetOffset = Math.Clamp(previous + pixels, 0, _scroll.ScrollableHeight);
            if (_wheelTargetOffset < _scroll.ScrollableHeight - 2) HistoryScrollRequested?.Invoke();
            _wheelStartOffset = VerticalOffset;
            _wheelStartedAt = Environment.TickCount64;
            if (!SystemParameters.ClientAreaAnimation || !IsLoaded)
            {
                _wheelAnimation?.Stop();
                _scroll.ScrollToVerticalOffset(_wheelTargetOffset);
                return;
            }
            if (_wheelAnimation is null)
            {
                _wheelAnimation = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
                _wheelAnimation.Tick += AdvanceWheelScroll;
            }
            _wheelAnimation.Start();
        });
    }

    private void AdvanceWheelScroll(object? sender, EventArgs e)
    {
        var elapsed = Math.Clamp((Environment.TickCount64 - _wheelStartedAt) / 120.0, 0, 1);
        var ease = 1 - Math.Pow(1 - elapsed, 3);
        IsUpdatingScroll = false;
        _scroll.ScrollToVerticalOffset(_wheelStartOffset + (_wheelTargetOffset - _wheelStartOffset) * ease);
        if (elapsed >= 1) _wheelAnimation?.Stop();
    }
    public bool TryGetGridCell(MouseEventArgs e, out int x, out int y)
    {
        var point = e.GetPosition(_surface);
        x = GetLogicalColumn((int)Math.Floor(point.Y / _lineHeight), point.X) + 1;
        y = (int)Math.Floor(point.Y / _lineHeight) - (_snapshot?.ScrollbackCount ?? 0) + 1;
        return point.X >= 0 && point.X < ViewportWidth && point.Y >= VerticalOffset &&
            point.Y < VerticalOffset + ViewportHeight && y > 0;
    }

    private int GetLogicalColumn(int row, double visualX)
    {
        var physicalColumn = (int)Math.Floor(visualX / _cellWidth);
        if (_snapshot is null || row < 0 || row >= _snapshot.Lines.Count ||
            (!_snapshot.Lines[row].ContainsRightToLeft && !_rowRtl))
            return physicalColumn;

        // TUI applications receive logical terminal columns, not the positions
        // after bidi layout. Use the same shaped cells as local selection.
        var layout = Layout(row);
        var hit = layout.Cells.FirstOrDefault(cell => cell.Width > 0 &&
            visualX >= cell.X && visualX < cell.X + cell.Width);
        if (hit is null) return physicalColumn;
        var column = 0;
        foreach (var cell in layout.Cells.OrderBy(cell => cell.Start))
        {
            var columns = (int)Math.Round(cell.GridWidth / _cellWidth);
            if (ReferenceEquals(cell, hit))
            {
                var fraction = (visualX - cell.X) / cell.Width;
                if (cell.Rtl) fraction = 1 - fraction;
                return column + Math.Clamp((int)(fraction * columns), 0, Math.Max(0, columns - 1));
            }
            column += columns;
        }
        return physicalColumn;
    }
    public void ClearSelection() { _anchor = _end = null; _surface.InvalidateVisual(); }
    public void SelectAll()
    {
        if (_snapshot is not { Lines.Count: > 0 } snapshot) return;
        _anchor = (0, 0);
        _end = (snapshot.Lines.Count - 1, Text(snapshot.Lines[^1]).Length);
        _surface.InvalidateVisual();
    }

    public void CopySelection()
    {
        if (!HasSelection || _snapshot is null) return;
        Clipboard.SetDataObject(GetSelectedText(), true);
        ClearSelection();
    }

    public string GetSelectedText()
    {
        if (!HasSelection || _snapshot is null) return string.Empty;
        var (start, end) = SelectionRange();
        var result = new StringBuilder();
        for (var row = start.Row; row <= end.Row && row < _snapshot.Lines.Count; row++)
        {
            var text = Text(_snapshot.Lines[row]);
            var from = row == start.Row ? Math.Min(start.Offset, text.Length) : 0;
            var to = row == end.Row ? Math.Min(end.Offset, text.Length) : text.Length;
            if (row > start.Row && !_snapshot.Lines[row].WrappedFromPrevious) result.AppendLine();
            result.Append(text[from..Math.Max(from, to)]);
        }
        return result.ToString();
    }

    private ((int Row, int Offset) Start, (int Row, int Offset) End) SelectionRange()
    {
        var a = _anchor!.Value; var b = _end!.Value;
        return a.Row < b.Row || a.Row == b.Row && a.Offset <= b.Offset ? (a, b) : (b, a);
    }

    public bool IsLinkAt(MouseEventArgs e) => LinkAt(e.GetPosition(_surface)) is not null;

    private void UpdateLinkHover(Uri? link)
    {
        if (link is null)
        {
            _linkToolTip.IsOpen = false;
            _surface.ToolTip = null;
            _surface.ClearValue(CursorProperty);
        }
        else
        {
            if (_hoveredLink?.AbsoluteUri != link.AbsoluteUri)
                _linkAddress.Text = link.AbsoluteUri + "\nCtrl + Left Click to open link";
            _surface.ToolTip = _linkToolTip;
            _surface.Cursor = Cursors.Hand;
        }
        _hoveredLink = link;
    }

    private Uri? LinkAt(Point point)
    {
        if (_snapshot is null || point.Y < VerticalOffset || point.Y >= VerticalOffset + ViewportHeight ||
            point.X < 0 || point.X >= ViewportWidth) return null;
        var row = (int)(point.Y / _lineHeight);
        if (row < 0 || row >= _snapshot.Lines.Count) return null;
        var layout = Layout(row);
        var cell = layout.Cells.FirstOrDefault(cell => point.X >= cell.X && point.X < cell.X + cell.Width);
        if (cell is null || cell.Style.Hidden) return null;
        foreach (var link in GetRowLinks(row))
        {
            if (cell.Start >= link.Start && cell.Start < link.Start + link.Length) return link.Uri;
        }
        return null;
    }

    private IReadOnlyList<TerminalLinkSpan> GetRowLinks(int row)
    {
        if (_rowLinks.TryGetValue(row, out var cached)) return cached;
        var lines = _snapshot!.Lines;
        var first = row;
        while (first > 0 && lines[first].WrappedFromPrevious) first--;
        var end = row + 1;
        while (end < lines.Count && lines[end].WrappedFromPrevious) end++;
        var links = TerminalLinks.ForParagraph(lines, first, end);
        // Keep only a bounded neighbourhood when a single paragraph is very long.
        for (var r = Math.Max(first, row - 128); r < Math.Min(end, row + 129); r++)
            _rowLinks[r] = links.TryGetValue(r, out var spans) ? spans : [];
        return _rowLinks[row];
    }

    private void BeginSelection(object sender, MouseButtonEventArgs e)
    {
        Focus();
        var hit = Hit(e.GetPosition(_surface));
        if (hit is null) return;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && LinkAt(e.GetPosition(_surface)) is { } uri)
        {
            LinkRequested?.Invoke(uri);
            e.Handled = true;
            return;
        }
        _anchor = _end = hit;
        if (e.ClickCount == 2 && _snapshot is not null)
        {
            var text = Text(_snapshot.Lines[hit.Value.Row]);
            var start = Math.Min(hit.Value.Offset, text.Length); var end = start;
            while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
            while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
            _anchor = (hit.Value.Row, start); _end = (hit.Value.Row, end);
        }
        _dragging = true;
        _surface.CaptureMouse();
        _surface.InvalidateVisual();
        e.Handled = true;
    }

    private void ExtendSelection(object sender, MouseEventArgs e)
    {
        if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
        var point = e.GetPosition(_surface);
        if (point.Y < VerticalOffset) _scroll.ScrollToVerticalOffset(VerticalOffset - _lineHeight);
        if (point.Y > VerticalOffset + _scroll.ViewportHeight) _scroll.ScrollToVerticalOffset(VerticalOffset + _lineHeight);
        _end = Hit(point);
        _surface.InvalidateVisual();
        e.Handled = true;
    }

    private (int Row, int Offset)? Hit(Point point)
    {
        if (_snapshot is not { Lines.Count: > 0 }) return null;
        var row = Math.Clamp((int)(point.Y / _lineHeight), 0, _snapshot.Lines.Count - 1);
        var layout = Layout(row);
        var closest = layout.Cells.FirstOrDefault(cell => point.X >= cell.X && point.X < cell.X + cell.Width)
            ?? layout.Cells.MinBy(cell => Math.Abs(cell.X + cell.Width / 2 - point.X));
        if (closest is null) return (row, 0);
        var after = point.X >= closest.X + closest.Width / 2;
        return (row, (after != closest.Rtl) ? closest.Start + closest.Length : closest.Start);
    }

    private bool _claudeVisualOrder;

    private RowLayout Layout(int row)
    {
        var line = _snapshot!.Lines[row];
        var visualOrder = _snapshot.ClaudeLayout && _claudeVisualOrder && !_rowRtl;
        // Screen snapshots recreate line objects even when their contents are unchanged.
        if (_layouts.TryGetValue(row, out var cached) && cached.VisualOrder == visualOrder &&
            (ReferenceEquals(cached.Source, line) ||
             cached.Source.CellLength == line.CellLength && cached.Source.Runs.SequenceEqual(line.Runs)))
            return cached;
        var text = Text(line);
        var claude = _snapshot.ClaudeLayout && _smartRtl && !_rowRtl && line.ContainsRightToLeft;
        var claudeCode = claude && SmartRtl.IsClaudeCodeLine(text);
        var claudeGrid = claude && (_snapshot.Modes.AlternateScreen || text.Any(c => c is >= '\u2500' and <= '\u257f'));
        var claudeRtl = claude && !claudeCode && !claudeGrid && SmartRtl.FirstStrongRtl(text);
        var rightAlign = !visualOrder && (_rowRtl || (claude ? claudeRtl : SmartRtl.ShouldRightAlign(line, _smartRtl, _snapshot.Modes.AlternateScreen)));
        // Paragraph direction is independent of screen-grid alignment. Shaping
        // Arabic/Persian spans remains active even when Smart RTL is disabled.
        // A TUI owns absolute screen columns: Persian text must not reverse the
        // surrounding padding, borders, status labels or neighboring widgets.
        // Keep local RTL shaping, but only reverse a whole row when explicitly requested.
        var baseRtl = !visualOrder && (_rowRtl || (claude ? claudeRtl : _smartRtl && !(_snapshot.Modes.AlternateScreen && _snapshot.PreserveTuiGrid) && line.ContainsRightToLeft));
        var spans = visualOrder ? SmartRtl.GetVisualOrderSpans(text)
            : claudeCode ? SmartRtl.GetCodeSpans(text)
            : claudeGrid ? SmartRtl.GetFixedGridSpans(text)
            : line.ContainsRightToLeft && _smartRtl && !_rowRtl && _snapshot.Modes.AlternateScreen && _snapshot.PreserveTuiGrid
            ? SmartRtl.GetFixedGridSpans(text)
            : line.ContainsRightToLeft
            ? SmartRtl.GetDirectionalSpans(text, baseRtl)
            : text.Length == 0 ? [] : new[] { new DirectionalSpan(0, text.Length, false) };
        var cells = new List<DrawCell>();
        var glyphs = new List<DrawGlyph>();
        var widths = new List<(int Start, int Length, int Width)>();
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            var element = enumerator.GetTextElement();
            widths.Add((enumerator.ElementIndex, element.Length,
                element.EnumerateRunes().Max(TerminalBuffer.GetCellWidth)));
        }
        var totalWidth = widths.Sum(item => item.Width) * _cellWidth;
        var x = rightAlign ? Math.Max(0, _scroll.ViewportWidth - totalWidth) : 0;
        var orderedSpans = baseRtl ? spans.Reverse() : spans;
        foreach (var span in orderedSpans)
        {
            var members = widths.Where(item => item.Start >= span.Start && item.Start < span.Start + span.Length).ToArray();
            var spanWidth = members.Sum(item => item.Width) * _cellWidth;
            var advance = 0.0;
            foreach (var member in members)
            {
                var width = member.Width * _cellWidth;
                var cellX = x + (span.IsRightToLeft && !visualOrder ? spanWidth - advance - width : advance);
                var style = StyleAt(line, member.Start);
                cells.Add(new DrawCell(member.Start, member.Length, cellX, width, span.IsRightToLeft && !visualOrder, style));
                advance += width;
                // Latin and box-drawing glyphs are positioned at exact cell boundaries.
                if (!span.IsRightToLeft && width > 0)
                    glyphs.Add(new DrawGlyph(text.Substring(member.Start, member.Length), cellX, width, false, member.Start, style));
            }
            // Keep word separators at terminal-cell width. Shaping an entire padded
            // row scales its spaces along with proportional Arabic fallback glyphs.
            // Words still span ANSI style boundaries, preserving Arabic joining.
            if (span.IsRightToLeft && members.Length > 0)
            {
                for (var i = 0; i < members.Length;)
                {
                    var start = i++;
                    var whitespace = char.IsWhiteSpace(text[members[start].Start]);
                    while (i < members.Length && char.IsWhiteSpace(text[members[i].Start]) == whitespace) i++;
                    var firstOffset = members[start].Start;
                    var endOffset = members[i - 1].Start + members[i - 1].Length;
                    var segment = cells.Where(cell => cell.Start >= firstOffset && cell.Start < endOffset).ToArray();
                    var glyph = new DrawGlyph(text.Substring(firstOffset, endOffset - firstOffset),
                        segment.Min(cell => cell.X), segment.Sum(cell => cell.Width), true,
                        firstOffset, StyleAt(line, firstOffset));
                    if (visualOrder && !whitespace)
                    {
                        // Claude already chose visual cell order. Reverse only the shaping
                        // input, retaining an exact map to original VT cells and styles.
                        var offsets = new List<int>();
                        foreach (var member in members[start..i].Reverse())
                            for (var offset = member.Start; offset < member.Start + member.Length; offset++) offsets.Add(offset);
                        glyph = glyph with { Text = string.Concat(offsets.Select(offset => text[offset])), SourceOffsets = offsets.ToArray() };
                    }
                    glyphs.Add(glyph);
                }
            }
            x += spanWidth;
        }
        var result = new RowLayout(line, text, cells, glyphs) { VisualOrder = visualOrder };
        _layouts[row] = result;
        return result;
    }

    private static TerminalStyle StyleAt(TerminalLine line, int offset)
    {
        foreach (var run in line.Runs) { if (offset < run.Text.Length) return run.Style; offset -= run.Text.Length; }
        return default;
    }
    private static bool HasUniformStyle(TerminalLine line, int start, int length, TerminalStyle style)
    {
        var offset = 0;
        foreach (var run in line.Runs)
        {
            var end = offset + run.Text.Length;
            if (end > start && offset < start + length && run.Style != style) return false;
            if (end >= start + length) return true;
            offset = end;
        }
        return false;
    }
    private static string Text(TerminalLine line) => string.Concat(line.Runs.Select(run => run.Text));
    private Brush BrushFor(TerminalColor color)
    {
        if (_brushes.TryGetValue(color, out var cached)) return cached;
        if (_brushes.Count >= 1024) _brushes.Clear();
        var brush = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
        brush.Freeze();
        _brushes[color] = brush;
        return brush;
    }
    internal static (TerminalColor Foreground, TerminalColor Background) Colors(TerminalStyle style)
    {
        var fg = style.Foreground is { } foreground ? AppTheme.MapForeground(foreground, style.ForegroundPaletteIndex) : AppTheme.DefaultForeground;
        var bg = style.Background is { } background ? AppTheme.MapBackground(background, style.BackgroundPaletteIndex) : AppTheme.DefaultBackground;
        if (style.Inverse) (fg, bg) = (bg, fg);
        if (style.Dim) fg = new((byte)(fg.Red * .55 + bg.Red * .45), (byte)(fg.Green * .55 + bg.Green * .45), (byte)(fg.Blue * .55 + bg.Blue * .45));
        if (style.Hidden) fg = bg;
        return (fg, bg);
    }

    private void Draw(DrawingContext dc)
    {
        if (_snapshot is null) { _surface.RetainRows(0, 0); return; }
        var top = VerticalOffset;
        _surface.SetViewport(new Rect(0, top, Math.Max(0, _scroll.ViewportWidth), Math.Max(0, _scroll.ViewportHeight)), Background);
        dc.PushClip(new RectangleGeometry(new Rect(0, top, Math.Max(0, _scroll.ViewportWidth), Math.Max(0, _scroll.ViewportHeight))));
        var first = Math.Max(0, (int)(top / _lineHeight));
        var last = Math.Min(_snapshot.Lines.Count, (int)Math.Ceiling((top + _scroll.ViewportHeight) / _lineHeight) + 1);
        // Keep recently shaped rows around the viewport, without shaping unseen rows.
        // The bounded cache avoids repeating Persian shaping on small scroll reversals.
        var cacheMargin = Math.Max(64, 3 * (last - first));
        foreach (var key in _layouts.Keys.Where(key => key < first - cacheMargin || key >= last + cacheMargin).ToArray()) _layouts.Remove(key);
        foreach (var key in _rowLinks.Keys.Where(key => key < first - cacheMargin || key >= last + cacheMargin).ToArray()) _rowLinks.Remove(key);
        // Preserve the already-recorded WPF visuals too. Removing them at every
        // viewport edge makes small scroll reversals allocate and record rows again.
        // Only visited rows are cached, and the same bounded margin evicts both caches.
        _surface.RetainRows(Math.Max(0, first - cacheMargin), Math.Min(_snapshot.Lines.Count, last + cacheMargin));
        for (var row = first; row < last; row++)
        {
            var layout = Layout(row); var y = row * _lineHeight;
            var links = GetRowLinks(row);
            if (!layout.Links.SequenceEqual(links))
            {
                layout.Links = links;
                layout.Drawing = null;
                foreach (var glyph in layout.Glyphs) { glyph.Formatted = null; glyph.HighlightBounds = null; }
            }
            if (layout.Drawing is null)
            {
                var drawing = new DrawingGroup();
                // Graphics use hard, adjoining cell edges; text keeps its own antialiasing.
                RenderOptions.SetEdgeMode(drawing, EdgeMode.Aliased);
                using (var rowContext = drawing.Open()) DrawRow(rowContext, layout);
                if (drawing.CanFreeze) drawing.Freeze();
                layout.Drawing = drawing;
            }
            _surface.SetRow(row, layout.Drawing, y);
            if (HasSelection)
            {
                var (start, end) = SelectionRange();
                if (row >= start.Row && row <= end.Row)
                    foreach (var cell in layout.Cells.Where(cell => (row != start.Row || cell.Start + cell.Length > start.Offset) && (row != end.Row || cell.Start < end.Offset)))
                        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(100, 70, 125, 200)), null, new Rect(cell.X, y, cell.Width, _lineHeight));
            }
            if (_snapshot.CursorVisible && row == _snapshot.CursorRow)
            {
                var column = 0; DrawCell? cursor = null;
                foreach (var cell in layout.Cells.OrderBy(cell => cell.Start))
                { if (_snapshot.CursorColumn >= column && _snapshot.CursorColumn < column + cell.GridWidth / _cellWidth) { cursor = cell; break; } column += (int)Math.Round(cell.GridWidth / _cellWidth); }
                var rect = new Rect(cursor?.X ?? _snapshot.CursorColumn * _cellWidth, y, Math.Max(_cellWidth, cursor?.Width ?? _cellWidth), _lineHeight);
                if (_snapshot.PreserveTuiGrid && _snapshot.Modes.AlternateScreen && _smartRtl && !_rowRtl &&
                    cursor is not null && char.IsWhiteSpace(layout.Text[cursor.Start]))
                {
                    var previousCell = layout.Cells.FirstOrDefault(c => c.Start + c.Length == cursor.Start);
                    if (previousCell is not null && !char.IsWhiteSpace(layout.Text[previousCell.Start]))
                        rect.X = previousCell.Rtl ? previousCell.X - _cellWidth : previousCell.X + previousCell.Width;
                }
                dc.DrawRectangle(new SolidColorBrush(AppTheme.CursorFill), new Pen(new SolidColorBrush(AppTheme.CursorBorder), 1), rect);
            }
        }
        dc.Pop();
    }
    private void DrawRow(DrawingContext dc, RowLayout layout)
    {
        const double y = 0;
        // Merge adjacent backgrounds: fewer draw calls and no fractional-cell seams.
        var ordered = layout.Cells.OrderBy(cell => cell.X).ToArray();
        for (var index = 0; index < ordered.Length;)
        {
            var cell = ordered[index++];
            var color = Colors(cell.Style).Background;
            var right = cell.X + cell.Width;
            while (index < ordered.Length && Math.Abs(ordered[index].X - right) < .01 &&
                Colors(ordered[index].Style).Background == color)
            {
                right = ordered[index].X + ordered[index].Width;
                index++;
            }
            dc.DrawRectangle(BrushFor(color), null, new Rect(cell.X, y, right - cell.X, _lineHeight));
        }
        var links = layout.Links;
        foreach (var glyph in layout.Glyphs)
        {
            // Spaces already have their backgrounds painted. Only decorated spaces
            // need a text drawing; TUI panels can contain thousands of plain spaces.
            if (glyph.Text == " " && !glyph.Style.Underline && !glyph.Style.Strikethrough &&
                !links.Any(link => glyph.Start >= link.Start && glyph.Start < link.Start + link.Length))
                continue;
            if (DrawBlock(dc, glyph, y) || DrawBox(dc, glyph, y)) continue;
            var formatted = glyph.Formatted;
            var cacheable = !glyph.Rtl && glyph.Text.Length == 1;
            // A uniform Persian word can share shaping and character hit bounds
            // across rows. Mixed ANSI words and links retain their own formatting.
            var wordCacheable = glyph.SourceOffsets is null && glyph.Rtl && glyph.Text.Length <= 256 &&
                !links.Any(link => link.Start < glyph.Start + glyph.Text.Length && link.Start + link.Length > glyph.Start) &&
                HasUniformStyle(layout.Source, glyph.Start, glyph.Text.Length, glyph.Style);
            var wordKey = (glyph.Text, glyph.Style);
            if (formatted is null && wordCacheable && _wordCache.TryGetValue(wordKey, out var shaped))
            {
                formatted = shaped.Formatted;
                glyph.HighlightBounds = shaped.HighlightBounds;
            }
            var isLink = links.Any(link => glyph.Start >= link.Start && glyph.Start < link.Start + link.Length);
            var glyphKey = (glyph.Text, glyph.Style, isLink);
            if (formatted is null && cacheable) _glyphCache.TryGetValue(glyphKey, out formatted);
            if (formatted is null)
            {
            formatted = new FormattedText(glyph.Text, CultureInfo.CurrentCulture,
                glyph.Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                new Typeface(TerminalTypography.GlyphFamily(FontFamily, glyph.Text),
                    glyph.Style.Italic ? FontStyles.Italic : FontStyle,
                    glyph.Style.Bold ? FontWeights.Bold : FontWeight, FontStretch), FontSize,
                BrushFor(Colors(glyph.Style).Foreground), null, TextFormattingMode.Ideal, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            for (var index = 0; index < glyph.Text.Length;)
            {
                var style = StyleAt(layout.Source, glyph.SourceOffset(index));
                var end = index + 1;
                while (end < glyph.Text.Length && StyleAt(layout.Source, glyph.SourceOffset(end)) == style) end++;
                formatted.SetForegroundBrush(BrushFor(Colors(style).Foreground), index, end - index);
                formatted.SetFontWeight(style.Bold ? FontWeights.Bold : FontWeight, index, end - index);
                formatted.SetFontStyle(style.Italic ? FontStyles.Italic : FontStyle, index, end - index);
                var decorations = new TextDecorationCollection();
                if (style.Underline) decorations.Add(TextDecorations.Underline[0]);
                if (style.Strikethrough) decorations.Add(TextDecorations.Strikethrough[0]);
                formatted.SetTextDecorations(decorations, index, end - index);
                index = end;
            }
            foreach (var link in links)
            {
                var start = Math.Max(glyph.Start, link.Start); var end = Math.Min(glyph.Start + glyph.Text.Length, link.Start + link.Length);
                if (end <= start) continue;
                if (glyph.Style.Hidden) continue;
                for (var index = 0; index < glyph.Text.Length; index++)
                    if (glyph.SourceOffset(index) >= start && glyph.SourceOffset(index) < end)
                    {
                        formatted.SetForegroundBrush(Brushes.CornflowerBlue, index, 1);
                        formatted.SetTextDecorations(TextDecorations.Underline, index, 1);
                    }
            }
            glyph.Formatted = formatted;
            if (wordCacheable && !_wordCache.ContainsKey(wordKey))
            {
                if (_wordCache.Count >= 2048) _wordCache.Clear();
                _wordCache[wordKey] = new ShapedWord(formatted, glyph.HighlightBounds ??= []);
            }
            if (cacheable)
            {
                if (_glyphCache.Count >= 2048) _glyphCache.Clear();
                _glyphCache[glyphKey] = formatted;
            }
            }
            glyph.Formatted = formatted;
            // Italic ink can extend past its advance width (notably f and j).
            // Preserve that overhang; the surface still clips to the viewport.
            var overhang = glyph.Style.Italic || FontStyle != FontStyles.Normal ? FontSize / 2 : 0;
            dc.PushClip(new RectangleGeometry(new Rect(glyph.X - overhang, y, glyph.Width + 2 * overhang, _lineHeight)));
            var scale = glyph.Rtl && formatted.WidthIncludingTrailingWhitespace > 0 ? glyph.Width / formatted.WidthIncludingTrailingWhitespace : 1;
            var origin = glyph.Rtl ? glyph.X + glyph.Width : glyph.X;
            if (glyph.Rtl && !string.IsNullOrWhiteSpace(glyph.Text))
            {
                // Selection, links and caret use the same shaped glyph positions
                // that DrawText uses, including ligatures and variable-width letters.
                for (var i = 0; i < layout.Cells.Count; i++)
                {
                    var cell = layout.Cells[i];
                    if (cell.Start < glyph.Start || cell.Start >= glyph.Start + glyph.Text.Length) continue;
                    var boundsCache = glyph.HighlightBounds ??= [];
                    var key = (glyph.SourceOffsets is null ? cell.Start - glyph.Start : Array.IndexOf(glyph.SourceOffsets, cell.Start), cell.Length);
                    if (key.Item1 < 0) continue;
                    if (!boundsCache.TryGetValue(key, out var bounds))
                    {
                        bounds = formatted.BuildHighlightGeometry(new Point(0, 0), key.Item1, key.Item2)?.Bounds ?? Rect.Empty;
                        boundsCache[key] = bounds;
                    }
                    if (bounds.IsEmpty) continue;
                    layout.Cells[i] = cell with { X = origin + bounds.Left * scale, Width = bounds.Width * scale };
                }
            }
            dc.PushTransform(new ScaleTransform(scale, 1, origin, y));
            var ink = Colors(glyph.Style).Foreground;
            var colorGlyph = !glyph.Style.Hidden
                ? _colorGlyphs.Get(FontFamily, glyph.Text, FontSize, (float)VisualTreeHelper.GetDpi(this).PixelsPerDip,
                    Color.FromRgb(ink.Red, ink.Green, ink.Blue)) : null;
            if (colorGlyph is not null && !colorGlyph.Bounds.IsEmpty)
            {
                var bounds = colorGlyph.Bounds;
                var fit = Math.Min(1, Math.Min(glyph.Width / bounds.Width, _lineHeight / bounds.Height));
                dc.PushTransform(new MatrixTransform(fit, 0, 0, fit,
                    glyph.X + (glyph.Width - bounds.Width * fit) / 2 - bounds.X * fit,
                    y + (_lineHeight - bounds.Height * fit) / 2 - bounds.Y * fit));
                dc.DrawDrawing(colorGlyph);
                dc.Pop();
            }
            else dc.DrawText(formatted, new Point(origin, y + Math.Max(0, (_lineHeight - formatted.Height) / 2)));
            dc.Pop(); dc.Pop();
        }
        foreach (var hidden in layout.Cells.Where(cell => cell.Style.Hidden))
            dc.DrawRectangle(BrushFor(Colors(hidden.Style).Background), null,
                new Rect(hidden.X, y, hidden.Width, _lineHeight));
    }

    private sealed class Surface : FrameworkElement
    {
        private readonly TerminalView _owner;
        private readonly VisualCollection _visuals;
        private readonly DrawingVisual _background = new(), _overlay = new();
        private readonly Dictionary<int, (DrawingVisual Visual, DrawingGroup Drawing, double Y)> _rows = [];
        private Rect _viewport = Rect.Empty;
        private Brush? _backgroundBrush;
        private bool _pending;
        public int RowDrawCount { get; private set; }

        public Surface(TerminalView owner)
        {
            _owner = owner;
            _visuals = new VisualCollection(this) { _background, _overlay };
        }
        protected override int VisualChildrenCount => _visuals.Count;
        protected override Visual GetVisualChild(int index) => _visuals[index];

        // Retain each row independently so a cursor or spinner does not dirty every row.
        public new void InvalidateVisual()
        {
            if (_pending) return;
            _pending = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
            {
                _pending = false;
                using var dc = _overlay.RenderOpen();
                _owner.Draw(dc);
            });
        }
        public void SetViewport(Rect viewport, Brush background)
        {
            if (_viewport == viewport && ReferenceEquals(background, _backgroundBrush)) return;
            _viewport = viewport;
            _backgroundBrush = background;
            Clip = new RectangleGeometry(viewport);
            using var dc = _background.RenderOpen();
            dc.DrawRectangle(background, null, viewport);
        }
        public void RetainRows(int first, int last)
        {
            foreach (var row in _rows.Keys.Where(row => row < first || row >= last).ToArray())
            {
                _visuals.Remove(_rows[row].Visual);
                _rows.Remove(row);
            }
        }
        public void SetRow(int row, DrawingGroup drawing, double y)
        {
            var exists = _rows.TryGetValue(row, out var old);
            var visual = exists ? old.Visual : new DrawingVisual();
            if (!exists) _visuals.Insert(_visuals.Count - 1, visual);
            if (!exists || old.Y != y) visual.Transform = new TranslateTransform(0, y);
            if (!exists || !ReferenceEquals(old.Drawing, drawing))
            {
                using var dc = visual.RenderOpen();
                dc.DrawDrawing(drawing);
                RowDrawCount++;
            }
            _rows[row] = (visual, drawing, y);
        }
    }
    private sealed record DrawCell(int Start, int Length, double X, double Width, bool Rtl, TerminalStyle Style)
    {
        public double GridWidth { get; init; } = Width;
    }
    private sealed record DrawGlyph(string Text, double X, double Width, bool Rtl, int Start, TerminalStyle Style)
    {
        public int[]? SourceOffsets { get; init; }
        public int SourceOffset(int offset) => SourceOffsets is null ? Start + offset : SourceOffsets[offset];
        public FormattedText? Formatted { get; set; }
        public Dictionary<(int Start, int Length), Rect>? HighlightBounds { get; set; }
    }
    private sealed record ShapedWord(FormattedText Formatted, Dictionary<(int Start, int Length), Rect> HighlightBounds);
    private sealed record RowLayout(TerminalLine Source, string Text, List<DrawCell> Cells, List<DrawGlyph> Glyphs)
    {
        public bool VisualOrder { get; init; }
        public DrawingGroup? Drawing { get; set; }
        public IReadOnlyList<TerminalLinkSpan> Links { get; set; } = [];
    }

    private bool DrawBlock(DrawingContext dc, DrawGlyph glyph, double y)
    {
        if (glyph.Text.Length != 1 || glyph.Text[0] is < '\u2580' or > '\u259f') return false;
        var code = glyph.Text[0];
        var (foreground, background) = Colors(glyph.Style);
        var brush = BrushFor(foreground);
        void Fill(double left, double top, double width, double height) =>
            dc.DrawRectangle(brush, null, new Rect(glyph.X + left * glyph.Width,
                y + top * _lineHeight, width * glyph.Width, height * _lineHeight));

        if (code == '\u2580') Fill(0, 0, 1, .5);
        else if (code <= '\u2588')
        {
            var height = (code - 0x2580) / 8.0;
            Fill(0, 1 - height, 1, height);
        }
        else if (code <= '\u258f') Fill(0, 0, (0x2590 - code) / 8.0, 1);
        else if (code == '\u2590') Fill(.5, 0, .5, 1);
        else if (code <= '\u2593')
        {
            var amount = (code - 0x2590) / 4.0;
            byte Blend(byte fg, byte bg) => (byte)Math.Round(fg * amount + bg * (1 - amount));
            brush = BrushFor(new TerminalColor(Blend(foreground.Red, background.Red),
                Blend(foreground.Green, background.Green), Blend(foreground.Blue, background.Blue)));
            Fill(0, 0, 1, 1);
        }
        else if (code == '\u2594') Fill(0, 0, 1, .125);
        else if (code == '\u2595') Fill(.875, 0, .125, 1);
        else
        {
            // Quadrants: upper-left, upper-right, lower-left, lower-right.
            var mask = code switch
            {
                '\u2596' => 4, '\u2597' => 8, '\u2598' => 1, '\u2599' => 13,
                '\u259a' => 9, '\u259b' => 7, '\u259c' => 11, '\u259d' => 2,
                '\u259e' => 6, '\u259f' => 14, _ => 0
            };
            for (var quadrant = 0; quadrant < 4; quadrant++)
                if ((mask & (1 << quadrant)) != 0)
                    Fill((quadrant % 2) * .5, (quadrant / 2) * .5, .5, .5);
        }
        return true;
    }

    private bool DrawBox(DrawingContext dc, DrawGlyph glyph, double y)
    {
        // Edges meet at cell boundaries regardless of font metrics or DPI.
        var edges = glyph.Text switch
        {
            "─" or "━" or "═" => 3,
            "│" or "┃" or "║" => 12,
            "┌" or "┏" or "╔" or "╭" => 10,
            "┐" or "┓" or "╗" or "╮" => 9,
            "└" or "┗" or "╚" or "╰" => 6,
            "┘" or "┛" or "╝" or "╯" => 5,
            "├" or "┣" or "╠" => 14,
            "┤" or "┫" or "╣" => 13,
            "┬" or "┳" or "╦" => 11,
            "┴" or "┻" or "╩" => 7,
            "┼" or "╋" or "╬" => 15,
            _ => 0
        };
        if (edges == 0) return false;
        var foreground = BrushFor(Colors(glyph.Style).Foreground);
        var pen = new Pen(foreground, glyph.Text is "━" or "┃" or "┏" or "┓" or "┗" or "┛" or "┣" or "┫" or "┳" or "┻" or "╋" ? 2 : 1);
        var middle = new Point(glyph.X + glyph.Width / 2, y + _lineHeight / 2);
        double[] offsets = "═║╔╗╚╝╠╣╦╩╬".Contains(glyph.Text, StringComparison.Ordinal) ? [-1.5, 1.5] : [0];
        foreach (var offset in offsets)
        {
            if ((edges & 1) != 0) dc.DrawLine(pen, new Point(glyph.X, middle.Y + offset), new Point(middle.X + offset, middle.Y + offset));
            if ((edges & 2) != 0) dc.DrawLine(pen, new Point(middle.X + offset, middle.Y + offset), new Point(glyph.X + glyph.Width, middle.Y + offset));
            if ((edges & 4) != 0) dc.DrawLine(pen, new Point(middle.X + offset, y), new Point(middle.X + offset, middle.Y + offset));
            if ((edges & 8) != 0) dc.DrawLine(pen, new Point(middle.X + offset, middle.Y + offset), new Point(middle.X + offset, y + _lineHeight));
        }
        return true;
    }
}
