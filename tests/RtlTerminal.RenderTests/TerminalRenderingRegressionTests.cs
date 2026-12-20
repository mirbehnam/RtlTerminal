using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RtlTerminal;

internal static partial class Program
{
    private static void CheckTerminalRenderingRegressions()
    {
        if (Application.Current is null) _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var family = new FontFamily("Courier New");
        foreach (var dpi in new[] { 1.0, 1.25, 1.5, 2.0 })
        {
            var metrics = TerminalTypography.Measure(family, 16, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal, dpi);
            var reference = new FormattedText(new string('M', 80), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16,
                Brushes.White, null, TextFormattingMode.Ideal, dpi);
            if (Math.Abs(metrics.CellWidth * 80 - reference.WidthIncludingTrailingWhitespace) > .02 ||
                metrics.LineHeight < family.LineSpacing * 16 || metrics.LineHeight - family.LineSpacing * 16 > 1 / dpi + .01)
                throw new Exception("Terminal grid introduces cumulative spacing or excess line padding.");
        }
        foreach (var text in new[] { "🐍", "🐍\ufe0e", "\ue73c", "\U000f0320" })
            if (!ReferenceEquals(TerminalTypography.GlyphFamily(family, text), family))
                throw new Exception("Terminal overrode the selected symbol font.");
        if (TerminalTypography.GlyphFamily(family, "👨‍💻").Source != "Segoe UI Emoji")
            throw new Exception("Emoji sequence fallback was lost.");
        var colorGlyphs = new TerminalColorGlyphs();
        var snake = colorGlyphs.Get(family, "🐍", 18, 1, Colors.White) as DrawingGroup;
        if (snake is null || snake.Children.Count < 2 ||
            snake.Children.OfType<GlyphRunDrawing>().Select(d => ((SolidColorBrush)d.ForegroundBrush).Color).Distinct().Count() < 2 ||
            colorGlyphs.Get(family, "🐍\ufe0e", 18, 1, Colors.White) is not null ||
            colorGlyphs.Get(family, "\U000f0320", 18, 1, Colors.White) is not null)
            throw new Exception("Starship snake color layers or text/Nerd Font presentation was lost.");
        foreach (var malformed in new[] { Array.Empty<byte>(), new byte[14], Enumerable.Repeat((byte)255, 32).ToArray() })
        {
            try { TerminalColorGlyphs.Parse(malformed, new byte[14], 10); throw new Exception("Malformed color table accepted."); }
            catch (InvalidDataException) { }
            catch (OverflowException) { }
        }

        var sample = "RtlTerminal\r\n\r\nAuthor : Behnam Tajadini\r\nSource : github.com/mirbehnam/RtlTerminal\r\n\r\nPS C:\\sample-project>\r\n" +
            "\x1b[32mPython: 🐍  Nerd Font: \ue73c \U000f0320\x1b[0m\r\nسلام دنیا — Hello world";
        var metrics96 = TerminalTypography.Measure(family, 16, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal, 1);
        var view = new TerminalView { FontFamily = family, FontSize = 16, Padding = new Thickness(8), Background = Brushes.Black };
        var window = new Window { Content = view, Width = 850, Height = 480, ShowInTaskbar = false, Title = "Terminal render check" };
        try
        {
            window.Show();
            view.Present(new TerminalBuffer(80, 20).Process(sample), true, metrics96.CellWidth, metrics96.LineHeight, false);
            window.UpdateLayout();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
            Directory.CreateDirectory("artifacts/issue-21");
            var image = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (var file = File.Create("artifacts/issue-21/courier-grid.png")) png.Save(file);

            var history = new TerminalBuffer(80, 20).Process(string.Join("\r\n", Enumerable.Range(0, 300).Select(i => "row " + i)));
            view.Present(history, false, metrics96.CellWidth, metrics96.LineHeight, false);
            window.UpdateLayout();
            void Pump() { view.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle); view.UpdateLayout(); }
            void Set(double offset) { view.ScrollToVerticalOffset(offset); Pump(); }
            void Wheel(int delta) => typeof(TerminalView).GetMethod("QueueWheelScroll", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(view, [delta, 3]);
            Set(1500);
            var historyRequested = false;
            view.HistoryScrollRequested += () => historyRequested = true;
            Wheel(-60);
            Pump();
            var target = 1500 + 1.5 * metrics96.LineHeight;
            if (SystemParameters.ClientAreaAnimation && view.VerticalOffset >= target - .01)
                throw new Exception("Wheel movement jumped to the endpoint.");
            if (!historyRequested) throw new Exception("History navigation was delayed until the first animation frame.");
            SkillsPump(() => Math.Abs(view.VerticalOffset - target) < .02);
            Wheel(-120);
            Pump();
            Set(700);
            Thread.Sleep(150);
            Pump();
            if (Math.Abs(view.VerticalOffset - 700) > .02) throw new Exception("Explicit navigation failed to cancel wheel animation.");
            Wheel(-120);
            Pump();
            window.Content = null;
            Pump();
            var timer = (DispatcherTimer?)typeof(TerminalView).GetField("_wheelAnimation", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(view);
            if (timer?.IsEnabled == true) throw new Exception("Unloaded view kept a wheel timer running.");
        }
        finally { window.Close(); }
        CheckLineScrollAndWordCache();
        CheckRtlModes();
        CheckClaudeLayout();
        CheckGlyphReuse();
        CheckItalic();
        Console.WriteLine("PASS fractional font metrics at four DPIs, selected symbol fonts, high-resolution smooth scrolling and cancellation/lifecycle");
    }
}
