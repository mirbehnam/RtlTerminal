using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace RtlTerminal;

/// <summary>Readable text with individually focusable, copy-only paths and web addresses.</summary>
internal static class CopyableText
{
    private static readonly Regex Addresses = new(@"https?://[^\s<>]+|[A-Za-z]:\\[^\r\n]+|\\\\[^\r\n]+", RegexOptions.Compiled | RegexOptions.IgnoreCase,
        TimeSpan.FromMilliseconds(100));
    internal static TextBlock Create(string text, ToastPresenter toast, bool entireValue = false)
    {
        var block = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 6), FlowDirection = FlowDirection.LeftToRight };
        block.SetResourceReference(TextBlock.ForegroundProperty, "MutedForegroundBrush");
        void AddLink(string value)
        {
            var link = new Hyperlink(new Run(value)) { TextDecorations = null, ToolTip = UiText.Get("Click to copy") };
            var style = new Style(typeof(Hyperlink));
            style.Setters.Add(new Setter(TextElement.ForegroundProperty, new DynamicResourceExtension("MutedForegroundBrush")));
            foreach (var property in new[] { ContentElement.IsMouseOverProperty, ContentElement.IsKeyboardFocusedProperty })
            {
                var trigger = new Trigger { Property = property, Value = true };
                trigger.Setters.Add(new Setter(TextElement.ForegroundProperty, new DynamicResourceExtension("AccentBrush")));
                style.Triggers.Add(trigger);
            }
            link.Style = style;
            link.Click += async (_, e) => { e.Handled = true; await ClipboardCopyService.CopyWithFeedbackAsync(value, toast); };
            block.Inlines.Add(link);
        }
        if (entireValue) { AddLink(text); return block; }
        var index = 0;
        foreach (Match match in Addresses.Matches(text))
        {
            block.Inlines.Add(new Run(text[index..match.Index])); AddLink(match.Value.TrimEnd());
            index = match.Index + match.Value.TrimEnd().Length;
        }
        block.Inlines.Add(new Run(text[index..])); return block;
    }
}
