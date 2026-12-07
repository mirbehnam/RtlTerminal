using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace RtlTerminal;

internal static class FolderBrowser
{
    // Browsed folders share the history rule: fully qualified, no trailing separator.
    internal static string? Normalize(string? path) => DirectoryHistoryStore.Normalize(path);

    internal static string? Pick(Window owner, string? initialDirectory)
    {
        var dialog = new OpenFolderDialog { Title = UiText.Get("Open directory"), Multiselect = false };
        if (Normalize(initialDirectory) is { } start) dialog.InitialDirectory = start;
        return dialog.ShowDialog(owner) == true ? Normalize(dialog.FolderName) : null;
    }
}
