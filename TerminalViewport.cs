using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace RtlTerminal;

/// <summary>
/// A retained-buffer, virtualized terminal surface. Unlike FlowDocument it
/// creates drawing data only for the rows intersecting the visible viewport.
/// TerminalBuffer remains the source of truth for text, attributes and cursor.
/// </summary>
public sealed class TerminalViewport : Control
{
    private static readonly TerminalColor DefaultForeground = new(230, 230, 230);
    private static readonly TerminalColor DefaultBackground = new(12, 12, 12);
    private static readonly TerminalColor LinkForeground = new(86, 156, 214);
    private static readonly Regex LinkPattern = new(
        @"(?i)\b(?:https?://|www\.)[^\s<>{}\[\]""']+",
        RegexOptions.Compiled);
    private static readonly Dictionary<TerminalColor, SolidColorBrush> BrushCache = [];

    private TerminalSnapshot? _snapshot;
    private double _verticalOffset;
    private SelectionPoint? _selectionAnchor;
    private SelectionPoint? _selectionEnd;
    private bool _selecting;

    static TerminalViewport()
    {
        FocusableProperty.OverrideMetadata(
            typeof(TerminalViewport),
            new FrameworkPropertyMetadata(true));
        CursorProperty.OverrideMetadata(
            typeof(TerminalViewport),
            new FrameworkPropertyMetadata(Cursors.IBeam));
    }

    public TerminalViewport()
    {
        ClipToBounds = true;
        Background = ToBrush(DefaultBackground);
        Foreground = ToBrush(DefaultForeground);
        Padding = new Thickness(10);
    }

    public event EventHandler? ViewportChanged;
    public event EventHandler<Uri>? LinkRequested;
    public event EventHandler<string>? TerminalInputRequested;

    public bool SmartRtlEnabled { get; set; } = true;
    public double CellWidth { get; set; } = 8.5;
    public double TerminalLineHeight { get; set; } = 18;
    public bool HasSelection =>
        _selectionAnchor is { } anchor &&
        _selectionEnd is { } end &&
        anchor != end;
    public bool IsMouseReportingActive => ShouldReportMouse();
    public double VerticalOffset => _verticalOffset;
    public int ExtentLines => _snapshot?.Lines.Count ?? 0;
    public int ViewportLines => Math.Max(
        1,
        (int)Math.Floor(
            Math.Max(0, ActualHeight - Padding.Top - Padding.Bottom) /
            Math.Max(1, TerminalLineHeight)));
    public double MaximumVerticalOffset => Math.Max(0, ExtentLines - ViewportLines);
    public bool IsAtBottom => _verticalOffset >= MaximumVerticalOffset - 0.5;

    public void SetSnapshot(TerminalSnapshot snapshot, bool followOutput)
    {
        var previousStart = _snapshot?.ScrollbackStartIndex ?? snapshot.ScrollbackStartIndex;
        var removedRows = Math.Max(0, snapshot.ScrollbackStartIndex - previousStart);
        _snapshot = snapshot;

        if (removedRows > 0 && !followOutput)
            _verticalOffset = Math.Max(0, _verticalOffset - removedRows);

        if (followOutput)
            _verticalOffset = MaximumVerticalOffset;
        else
            _verticalOffset = Math.Clamp(_verticalOffset, 0, MaximumVerticalOffset);

        ClampSelection();
        InvalidateVisual();
        RaiseViewportChanged();
    }

    public void ClearSnapshot()
    {
        _snapshot = null;
        _verticalOffset = 0;
        _selectionAnchor = null;
        _selectionEnd = null;
        InvalidateVisual();
        RaiseViewportChanged();
    }

    public void SetVerticalOffset(double lineOffset)
    {
        var next = Math.Clamp(lineOffset, 0, MaximumVerticalOffset);

        if (Math.Abs(next - _verticalOffset) < 0.01)
            return;

        _verticalOffset = next;
        InvalidateVisual();
        RaiseViewportChanged();
    }

    public void ScrollBy(double lines) => SetVerticalOffset(_verticalOffset + lines);
    public void ScrollToEnd() => SetVerticalOffset(MaximumVerticalOffset);

    public string GetSelectedText(bool clearSelection)
    {
        if (_snapshot is null || !TryGetOrderedSelection(out var start, out var end))
            return string.Empty;

        var text = new StringBuilder();

        for (var row = start.Row; row <= end.Row; row++)
        {
            var line = _snapshot.Lines[row];
            var lineText = GetLineText(line);
            var firstColumn = row == start.Row ? start.Column : 0;
            var lastColumn = row == end.Row ? end.Column : line.CellLength;
            var firstOffset = GetTextOffsetForColumn(line, firstColumn);
            var lastOffset = GetTextOffsetForColumn(line, lastColumn);

            if (lastOffset > firstOffset)
                text.Append(lineText.AsSpan(firstOffset, lastOffset - firstOffset));

            if (row < end.Row)
                text.AppendLine();
        }

        if (clearSelection)
            ClearSelection();

        return text.ToString();
    }

    public void ClearSelection()
    {
        _selectionAnchor = null;
        _selectionEnd = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        drawingContext.DrawRectangle(Background, null, new Rect(RenderSize));

        if (_snapshot is null || _snapshot.Lines.Count == 0)
            return;

        var firstRow = Math.Clamp(
            (int)Math.Floor(_verticalOffset),
            0,
            Math.Max(0, _snapshot.Lines.Count - 1));
        var fractionalOffset = _verticalOffset - firstRow;
        var rowsToDraw = ViewportLines + 2;

        for (var viewportRow = 0; viewportRow < rowsToDraw; viewportRow++)
        {
            var row = firstRow + viewportRow;

            if (row >= _snapshot.Lines.Count)
                break;

            var y = Padding.Top +
                (viewportRow - fractionalOffset) * TerminalLineHeight;

            if (y + TerminalLineHeight < 0 || y > ActualHeight)
                continue;

            DrawLine(drawingContext, row, y, _snapshot.Lines[row]);
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (ShouldReportMouse())
        {
            ReportMouse(e.GetPosition(this), e.Delta > 0 ? 64 : 65, pressed: true);
            e.Handled = true;
            return;
        }

        ScrollBy(-(e.Delta / 120.0) * 3);
        e.Handled = true;
        base.OnMouseWheel(e);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();

        if (ShouldReportMouse())
        {
            ReportMouse(e.GetPosition(this), 0, pressed: true);
            CaptureMouse();
            e.Handled = true;
            return;
        }

        var point = GetSelectionPoint(e.GetPosition(this));

        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 &&
            TryGetLink(point, out var uri))
        {
            LinkRequested?.Invoke(this, uri);
            e.Handled = true;
            return;
        }

        _selectionAnchor = point;
        _selectionEnd = point;
        _selecting = true;
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
        base.OnMouseLeftButtonDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ShouldReportMouse() &&
            _snapshot?.MouseMotionEnabled == true &&
            e.LeftButton == MouseButtonState.Pressed)
        {
            ReportMouse(e.GetPosition(this), 32, pressed: true);
            e.Handled = true;
            return;
        }

        if (_selecting && e.LeftButton == MouseButtonState.Pressed)
        {
            var position = e.GetPosition(this);

            if (position.Y < Padding.Top)
                ScrollBy(-1);
            else if (position.Y > ActualHeight - Padding.Bottom)
                ScrollBy(1);

            _selectionEnd = GetSelectionPoint(position);
            InvalidateVisual();
            e.Handled = true;
        }

        base.OnMouseMove(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (ShouldReportMouse())
        {
            ReportMouse(e.GetPosition(this), 0, pressed: false);
            ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        if (_selecting)
        {
            _selectionEnd = GetSelectionPoint(e.GetPosition(this));
            _selecting = false;
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }

        base.OnMouseLeftButtonUp(e);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        Focus();

        if (ShouldReportMouse())
        {
            ReportMouse(e.GetPosition(this), 2, pressed: true);
            CaptureMouse();
            e.Handled = true;
            return;
        }

        base.OnMouseRightButtonDown(e);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        if (ShouldReportMouse())
        {
            ReportMouse(e.GetPosition(this), 2, pressed: false);
            ReleaseMouseCapture();
            e.Handled = true;
            return;
        }

        base.OnMouseRightButtonUp(e);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        InvalidateVisual();

        if (_snapshot?.FocusReportingEnabled == true)
            TerminalInputRequested?.Invoke(this, "\x1b[I");

        base.OnGotKeyboardFocus(e);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        InvalidateVisual();

        if (_snapshot?.FocusReportingEnabled == true)
            TerminalInputRequested?.Invoke(this, "\x1b[O");

        base.OnLostKeyboardFocus(e);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        _verticalOffset = Math.Clamp(_verticalOffset, 0, MaximumVerticalOffset);
        RaiseViewportChanged();
        base.OnRenderSizeChanged(sizeInfo);
    }

    private void DrawLine(
        DrawingContext drawingContext,
        int row,
        double y,
        TerminalLine line)
    {
        var isRightToLeft = SmartRtlEnabled && SmartRtl.IsRightToLeft(line);
        DrawRunBackgrounds(drawingContext, line, y, isRightToLeft);
        DrawSelection(drawingContext, row, line, y, isRightToLeft);

        var lineText = GetLineText(line);

        if (lineText.Length > 0)
        {
            var formattedText = new FormattedText(
                lineText,
                CultureInfo.CurrentUICulture,
                isRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
                FontSize,
                Foreground,
                VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = Math.Max(1, ActualWidth - Padding.Left - Padding.Right),
                MaxTextHeight = TerminalLineHeight,
                Trimming = TextTrimming.None,
                TextAlignment = isRightToLeft ? TextAlignment.Right : TextAlignment.Left
            };

            ApplyTextStyles(formattedText, line);
            drawingContext.DrawText(
                formattedText,
                new Point(
                    Padding.Left,
                    y + Math.Max(0, (TerminalLineHeight - formattedText.Height) / 2)));
        }

        if (_snapshot is not null &&
            _snapshot.CursorVisible &&
            row == _snapshot.CursorRow &&
            IsKeyboardFocusWithin)
        {
            var cursorX = GetColumnX(_snapshot.CursorColumn, 1, isRightToLeft);
            var cursorBrush = Foreground.CloneCurrentValue();
            cursorBrush.Opacity = 0.8;
            cursorBrush.Freeze();
            drawingContext.DrawRectangle(
                cursorBrush,
                null,
                new Rect(cursorX, y + TerminalLineHeight - 2, CellWidth, 2));
        }
    }

    private void ApplyTextStyles(FormattedText text, TerminalLine line)
    {
        var offset = 0;

        foreach (var run in line.Runs)
        {
            if (run.Text.Length == 0)
                continue;

            text.SetForegroundBrush(
                ToBrush(GetForeground(run.Style)),
                offset,
                run.Text.Length);

            if (run.Style.Bold || FontWeight >= FontWeights.Bold)
                text.SetFontWeight(FontWeights.Bold, offset, run.Text.Length);

            if (run.Style.Italic || FontStyle != FontStyles.Normal)
                text.SetFontStyle(FontStyles.Italic, offset, run.Text.Length);

            foreach (Match match in LinkPattern.Matches(run.Text))
            {
                text.SetForegroundBrush(
                    ToBrush(LinkForeground),
                    offset + match.Index,
                    match.Length);
                text.SetTextDecorations(
                    TextDecorations.Underline,
                    offset + match.Index,
                    match.Length);
            }

            offset += run.Text.Length;
        }
    }

    private void DrawRunBackgrounds(
        DrawingContext drawingContext,
        TerminalLine line,
        double y,
        bool isRightToLeft)
    {
        var column = 0;

        foreach (var run in line.Runs)
        {
            var width = GetCellWidth(run.Text);
            var background = run.Style.Background ?? DefaultBackground;

            if (background != DefaultBackground && width > 0)
            {
                drawingContext.DrawRectangle(
                    ToBrush(background),
                    null,
                    new Rect(
                        GetColumnX(column, width, isRightToLeft),
                        y,
                        width * CellWidth,
                        TerminalLineHeight));
            }

            column += width;
        }
    }

    private void DrawSelection(
        DrawingContext drawingContext,
        int row,
        TerminalLine line,
        double y,
        bool isRightToLeft)
    {
        if (!TryGetOrderedSelection(out var start, out var end) ||
            row < start.Row || row > end.Row)
        {
            return;
        }

        var firstColumn = row == start.Row ? start.Column : 0;
        var lastColumn = row == end.Row ? end.Column : Math.Max(1, line.CellLength);

        if (lastColumn <= firstColumn)
            return;

        var selectionBrush = new SolidColorBrush(Color.FromArgb(115, 38, 79, 120));
        selectionBrush.Freeze();
        drawingContext.DrawRectangle(
            selectionBrush,
            null,
            new Rect(
                GetColumnX(firstColumn, lastColumn - firstColumn, isRightToLeft),
                y,
                (lastColumn - firstColumn) * CellWidth,
                TerminalLineHeight));
    }

    private double GetColumnX(int column, int width, bool isRightToLeft)
    {
        return isRightToLeft
            ? ActualWidth - Padding.Right - (column + width) * CellWidth
            : Padding.Left + column * CellWidth;
    }

    private SelectionPoint GetSelectionPoint(Point point)
    {
        if (_snapshot is null || _snapshot.Lines.Count == 0)
            return default;

        var row = Math.Clamp(
            (int)Math.Floor(
                _verticalOffset +
                (point.Y - Padding.Top) / Math.Max(1, TerminalLineHeight)),
            0,
            _snapshot.Lines.Count - 1);
        var line = _snapshot.Lines[row];
        var isRightToLeft = SmartRtlEnabled && SmartRtl.IsRightToLeft(line);
        var rawColumn = isRightToLeft
            ? (ActualWidth - Padding.Right - point.X) / Math.Max(1, CellWidth)
            : (point.X - Padding.Left) / Math.Max(1, CellWidth);
        var column = Math.Clamp(
            (int)Math.Round(rawColumn, MidpointRounding.AwayFromZero),
            0,
            Math.Max(line.CellLength, GetCellWidth(GetLineText(line))));
        return new SelectionPoint(row, column);
    }

    private bool TryGetLink(SelectionPoint point, out Uri uri)
    {
        uri = null!;

        if (_snapshot is null || point.Row >= _snapshot.Lines.Count)
            return false;

        var line = _snapshot.Lines[point.Row];
        var lineText = GetLineText(line);
        var offset = GetTextOffsetForColumn(line, point.Column);

        foreach (Match match in LinkPattern.Matches(lineText))
        {
            if (offset < match.Index || offset > match.Index + match.Length)
                continue;

            var candidate = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')');

            if (!candidate.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                candidate = "https://" + candidate;

            if (Uri.TryCreate(candidate, UriKind.Absolute, out var parsedUri) &&
                parsedUri.Scheme is "http" or "https")
            {
                uri = parsedUri;
                return true;
            }

            return false;
        }

        return false;
    }

    private bool ShouldReportMouse() =>
        _snapshot?.MouseTrackingEnabled == true &&
        (Keyboard.Modifiers & ModifierKeys.Shift) == 0;

    private void ReportMouse(Point point, int button, bool pressed)
    {
        if (_snapshot is null)
            return;

        var column = Math.Clamp(
            (int)Math.Floor((point.X - Padding.Left) / Math.Max(1, CellWidth)) + 1,
            1,
            9999);
        var row = Math.Clamp(
            (int)Math.Floor((point.Y - Padding.Top) / Math.Max(1, TerminalLineHeight)) + 1,
            1,
            Math.Max(1, ViewportLines));
        var modifiers = 0;

        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            modifiers |= 4;
        if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0)
            modifiers |= 8;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            modifiers |= 16;

        var code = button + modifiers;

        if (_snapshot.SgrMouseEnabled)
        {
            TerminalInputRequested?.Invoke(
                this,
                $"\x1b[<{code};{column};{row}{(pressed ? 'M' : 'm')}");
        }
        else
        {
            var legacyButton = pressed ? code : 3;
            var encodedButton = (char)Math.Clamp(32 + legacyButton, 32, 255);
            var encodedColumn = (char)Math.Clamp(32 + column, 32, 255);
            var encodedRow = (char)Math.Clamp(32 + row, 32, 255);
            TerminalInputRequested?.Invoke(
                this,
                $"\x1b[M{encodedButton}{encodedColumn}{encodedRow}");
        }
    }

    private bool TryGetOrderedSelection(
        out SelectionPoint start,
        out SelectionPoint end)
    {
        start = default;
        end = default;

        if (_selectionAnchor is not { } anchor ||
            _selectionEnd is not { } selectionEnd ||
            anchor == selectionEnd)
        {
            return false;
        }

        if (anchor.Row < selectionEnd.Row ||
            anchor.Row == selectionEnd.Row && anchor.Column <= selectionEnd.Column)
        {
            start = anchor;
            end = selectionEnd;
        }
        else
        {
            start = selectionEnd;
            end = anchor;
        }

        return true;
    }

    private void ClampSelection()
    {
        if (_snapshot is null || _snapshot.Lines.Count == 0)
        {
            ClearSelection();
            return;
        }

        if (_selectionAnchor is { } anchor)
            _selectionAnchor = ClampPoint(anchor);

        if (_selectionEnd is { } end)
            _selectionEnd = ClampPoint(end);
    }

    private SelectionPoint ClampPoint(SelectionPoint point)
    {
        var row = Math.Clamp(point.Row, 0, _snapshot!.Lines.Count - 1);
        return new SelectionPoint(
            row,
            Math.Clamp(point.Column, 0, _snapshot.Lines[row].CellLength));
    }

    private void RaiseViewportChanged() =>
        ViewportChanged?.Invoke(this, EventArgs.Empty);

    private static string GetLineText(TerminalLine line) =>
        string.Concat(line.Runs.Select(run => run.Text));

    private static int GetCellWidth(string text)
    {
        var width = 0;

        foreach (var rune in text.EnumerateRunes())
            width += TerminalBuffer.GetCellWidth(rune);

        return width;
    }

    private static int GetTextOffsetForColumn(TerminalLine line, int targetColumn)
    {
        if (targetColumn <= 0)
            return 0;

        var column = 0;
        var offset = 0;

        foreach (var run in line.Runs)
        {
            foreach (var rune in run.Text.EnumerateRunes())
            {
                var width = TerminalBuffer.GetCellWidth(rune);

                if (width > 0 && column >= targetColumn)
                    return offset;

                column += width;
                offset += rune.Utf16SequenceLength;
            }
        }

        return offset;
    }

    private static TerminalColor GetForeground(TerminalStyle style)
    {
        var foreground = style.Foreground ?? DefaultForeground;

        if (!style.Dim)
            return foreground;

        var background = style.Background ?? DefaultBackground;
        return new TerminalColor(
            Blend(foreground.Red, background.Red),
            Blend(foreground.Green, background.Green),
            Blend(foreground.Blue, background.Blue));
    }

    private static byte Blend(byte foreground, byte background) =>
        (byte)((foreground * 0.55) + (background * 0.45));

    private static SolidColorBrush ToBrush(TerminalColor color)
    {
        if (BrushCache.TryGetValue(color, out var brush))
            return brush;

        brush = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
        brush.Freeze();
        BrushCache[color] = brush;
        return brush;
    }

    private readonly record struct SelectionPoint(int Row, int Column);
}
