# Nickelony.CodeKit.Editor.Avalonia

**A cross-platform editor binding in the `Nickelony.CodeKit` family**: it binds the dependency-free
`Nickelony.CodeKit.Editor` contracts to an AvaloniaEdit `TextEditor`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The binding provides programmatic edits, line operations, configurable auto-closing, navigation, line comments,
bookmarks, change markers, offset clamping, diagnostic underlines, and the adapter that gives a control the `CodeEditor`
contract of `Nickelony.CodeKit.Editor`. It targets `net8.0` and depends on `Avalonia.AvaloniaEdit`,
`Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Text` and `Nickelony.Toolkit.Theming.Avalonia`.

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

An Avalonia control gets its look from a theme that the host includes once. Include the theme of the package, select the variant with
`RequestedThemeVariant`, and style the editor, its text area and its text view with `EditorSurface.ApplyStyle`:

```csharp
Uri theme = EditorResourceKeys.ThemeUri;
Application.Current.Styles.Add(new StyleInclude(theme) { Source = theme });

EditorSurface.ApplyStyle(editor);
EditorSurface.SetLineHeightRatio(editor, 1.35); // a line is at least 1.35 times the font size tall

IDisposable gutter = EditorGutter.Apply(editor); // padded line numbers, a marked caret line and a padded text edge
```

## Remarks

- The package needs the Avalonia and `Avalonia.AvaloniaEdit` majors that the
  [requirements](https://github.com/Nickelony/Toolkit/blob/main/README.md#requirements) name.
- The binding depends only on `Nickelony.CodeKit.Editor` and `Nickelony.CodeKit.Text` (plus AvaloniaEdit), so it takes no logging dependency
  and never pulls in the document store.
- The look is a theme. `FindBar`, `DiffPanel` and `MergePanel` are lookless controls, `EditorResourceKeys` declares the keys of the find bar, the find matches, the diff and merge surfaces and the editor
  surface, and a control theme or a style restyles it. A control without the include draws no look and logs one warning
  that names the address to include. High contrast is the `HighContrast` variant of `Nickelony.Toolkit.Theming.Avalonia`, which a host selects
  while the platform asks for it.
- The language-feature controllers ship separately as `Nickelony.CodeKit.LanguageFeatures.Avalonia`.
- The [editor usage guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md)
  owns thread affinity, lifecycle, the edit-target contract and its no-document exception, bookmarks,
  change markers, the folding margin, diagnostics, indentation, highlighting, engine-provided features, and the
  host-owned defaults.

## License

MIT © 2018-2026 Kewin Kupilas.
