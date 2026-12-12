# Tab-owned operation dialogs

`Controls/TabOwnedDialog.cs` scopes an existing non-modal WPF `Window` to one
internal tab's `FrameworkElement`. It reuses existing dialog content, async jobs,
cancellation and monitor/DPI placement rather than creating another operation engine.

```csharp
using var scope = new TabOwnedDialog(tabView, dialog);
await scope.ShowAsync();
```

The host sets the main window as WPF Owner. Loaded, Unloaded and IsVisibleChanged
events show or hide the operation window. **Hide is not Close**: switching tabs
does not cancel the job or reset preview/selection/progress. The task completes
only when the dialog really closes. There is no modal dispatcher loop or timer.

The tab must retain the active scope and dispose it when the tab closes.
Dispose hides the window immediately and calls Close. A running dialog can cancel
Closing while it handles cancellation, then close when cleanup finishes. Its Closed
handler remains subscribed until that point to complete the waiter. Tab subscriptions
are removed immediately on disposal and on normal close. The dialog remains
responsible for its own operation lifetime; the owning feature also disposes its
controller on actual tab closure. WPF owner-window shutdown semantics are retained.

Call these APIs on the UI dispatcher. Do not use ShowDialog for a tab-owned operation.
Keep a single active installer per tab and activate it instead of creating duplicates.
This host intentionally keeps a native movable window; it is not an embedded visual
overlay. While another tab is selected, the operation window is hidden.

Controlled WPF regression coverage installs a pack with a paused dependency,
switches the real internal-content presenter away, completes while hidden, returns
to the same result and checks disposal during a running operation. No user tools
or skills are installed by these tests.
