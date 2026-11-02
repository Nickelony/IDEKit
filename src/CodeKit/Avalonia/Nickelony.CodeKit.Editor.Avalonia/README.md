# Nickelony.CodeKit.Editor.Avalonia

A cross-platform editor binding in the `Nickelony.CodeKit` family: it binds the dependency-free
`Nickelony.CodeKit.Editor` contracts to an AvaloniaEdit `TextEditor`. The binding provides programmatic edits, line
operations, configurable auto-closing, navigation, line comments, bookmarks, change markers, offset clamping,
diagnostic underlines, and the navigation target that lets a quick-pick mode move the caret of the editor. It
targets `net8.0` and depends on `Avalonia.AvaloniaEdit`, `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Text` and `Nickelony.Toolkit.AsyncCoordination`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Editor.Avalonia --prerelease
```

A minimal editor setup: compose the auto-closing service, attach a change-marker margin, and restore
bookmarks from the sidecar for the document.

```csharp
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Bookmarks;

string filePath = "/home/user/scripts/main.lua";
string originalText = File.ReadAllText(filePath);
var editor = new TextEditor { Text = originalText };

var autoClosing = new AutoClosingService();
var options = AutoClosingOptions.Default;

editor.TextArea.TextEntering += (_, e) => autoClosing.ApplyTextEntering(editor, e, options);
// The tunneling route runs before the text area marks Backspace handled.
editor.AddHandler(InputElement.KeyDownEvent, (_, e) => autoClosing.TryDeletePair(editor, e, options), RoutingStrategies.Tunnel);

var tracker = new UnsavedChangesTracker(() => editor.Document);
tracker.SetBaseline(originalText);                       // after load or save
editor.TextArea.LeftMargins.Add(new ChangeMarkerMargin(tracker));

var bookmarks = new BookmarkTracker(() => editor.Document);
// ".bookmarks" is a sample sidecar extension; the host supplies the real one.
var store = new BookmarkSidecarStore(".bookmarks");
bookmarks.RestoreFrom(store, filePath);                // on load, for the new document
```

## Remarks

- The package needs Avalonia 12 and `Avalonia.AvaloniaEdit` 12, as the [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) say.
- The binding depends only on `Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Text` and `Nickelony.Toolkit.AsyncCoordination` (plus AvaloniaEdit), so it takes no logging dependency
  and never pulls in the document store.
- The language-feature controllers ship separately as `Nickelony.CodeKit.LanguageFeatures.Avalonia`.
- The [editor usage guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md)
  owns thread affinity, lifecycle, the edit-target contract and its no-document exception, bookmarks,
  change markers, diagnostics, indentation, highlighting, engine-provided features, and the host-owned
  defaults.

## License

MIT © 2026 Kewin Kupilas.
