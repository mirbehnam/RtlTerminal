# Browse for a directory

Open **File → Open directory…** to pick any folder on this computer with the
native Windows folder picker. The chosen folder starts a new terminal through the
same tab-reuse preference as **File → Last directories**:

- **Smart mode** (default) reuses an untouched tab and opens a new tab after any
  terminal input. **Always open a new tab** and **Always use the current tab**
  behave as described in [Directory history](directory-history.md).
- The picked folder opens in the active pane's shell, so it matches the terminal
  in view; with no pane open it uses the last chosen profile. WSL panes keep their
  distribution.
- Unavailable folders are rejected before a tab is opened.

The same action appears in two other places:

| Location | Behavior |
| --- | --- |
| Startup chooser (**Browse for a directory…**) | Opens the picked folder instead of Home or a recent directory. |
| **Directory history** window (**Browse…**) | Opens the picked folder and closes the window. |

The picker starts in the active pane's current directory when one is known, and
in the user folder from the startup chooser. Paths are normalized to a fully
qualified directory without a trailing separator; relative paths and paths with
control characters are ignored.

Regression check: `dotnet run --project tests/RtlTerminal.RenderTests -c Release -- --browse-directory-tests`.
