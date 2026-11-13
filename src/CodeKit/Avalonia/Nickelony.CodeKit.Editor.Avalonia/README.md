# Nickelony.CodeKit.Editor.Avalonia

**A cross-platform editor binding in the `Nickelony.CodeKit` family**: it binds the dependency-free
`Nickelony.CodeKit.Editor` contracts to an AvaloniaEdit `TextEditor`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The binding provides programmatic edits, line operations, configurable auto-closing, navigation, line comments,
bookmarks, change markers, offset clamping, diagnostic underlines, and the adapter that gives a control the `CodeEditor`
contract of `Nickelony.CodeKit.Editor`. It targets `net8.0` and depends on `Avalonia.AvaloniaEdit`,
`Nickelony.CodeKit.Editor` and `Nickelony.CodeKit.Text`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Editor.Avalonia --prerelease
```

A minimal editor setup: compose the auto-closing service, attach a change-marker margin, and restore
the bookmarks of the document from the state file of its workspace.

```csharp
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

string rootFolder = "/home/user/scripts";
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

var bookmarks = new BookmarkTracker(editor.TextArea);
// ".myapp" is a sample name; the host supplies the real one. A host with no project folder takes
// BookmarkSidecarStore, which writes a sidecar file beside each document, instead.
var workspace = WorkspaceStateStore.CreateInWorkspace(rootFolder, ".myapp", LocalPathComparisonPolicy.ForCurrentPlatform);
var store = new BookmarkWorkspaceStore(workspace);
bookmarks.RestoreFrom(store, documentUri);               // on load, for the new document
```

## Remarks

- The package needs the Avalonia and `Avalonia.AvaloniaEdit` majors that the
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name.
- The binding depends only on `Nickelony.CodeKit.Editor` and `Nickelony.CodeKit.Text` (plus AvaloniaEdit), so it takes no logging dependency
  and never pulls in the document store.
- The language-feature controllers ship separately as `Nickelony.CodeKit.LanguageFeatures.Avalonia`.
- The [editor usage guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md)
  owns thread affinity, lifecycle, the edit-target contract and its no-document exception, bookmarks,
  change markers, the folding margin, diagnostics, indentation, highlighting, engine-provided features, and the
  host-owned defaults.

## License

MIT © 2026 Kewin Kupilas.
