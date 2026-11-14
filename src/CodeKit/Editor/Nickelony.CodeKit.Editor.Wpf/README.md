# Nickelony.CodeKit.Editor.Wpf

**A WPF editor binding in the `Nickelony.CodeKit` family**: it binds the dependency-free
`Nickelony.CodeKit.Editor` contracts to an AvalonEdit `TextEditor`.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Editor.Wpf.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Editor.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The binding provides programmatic edits, line operations, configurable auto-closing, navigation, line comments,
bookmarks, change markers, offset clamping, diagnostic underlines, and the adapter that gives a control the `CodeEditor`
contract of `Nickelony.CodeKit.Editor`. It targets `net8.0-windows` (WPF) and depends on AvalonEdit,
`Nickelony.CodeKit.Editor`, `Nickelony.CodeKit.Text` and `Nickelony.Toolkit.Theming.Wpf`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Editor.Wpf --prerelease
```

A minimal editor setup: compose the auto-closing service, attach a change-marker margin, and restore
the bookmarks of the document from the state file of its workspace.

```csharp
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

string rootFolder = @"C:\scripts";
string filePath = @"C:\scripts\main.lua";
string originalText = File.ReadAllText(filePath);
var editor = new TextEditor { Text = originalText };

var autoClosing = new AutoClosingService();
var options = AutoClosingOptions.Default;

editor.TextArea.TextEntering += (_, e) => autoClosing.ApplyTextEntering(editor, e, options);
editor.PreviewKeyDown += (_, e) => autoClosing.TryDeletePair(editor, e, options);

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

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application; the editor, its text area and
its text view take their colors from the keys once `EditorSurface.ApplyStyle(editor)` has styled them:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = EditorResourceKeys.DarkThemeUri });

EditorSurface.ApplyStyle(editor);
EditorSurface.SetLineHeightRatio(editor, 1.35); // a line is at least 1.35 times the font size tall

IDisposable gutter = EditorGutter.Apply(editor); // padded line numbers, a marked caret line and a padded text edge
```

## Remarks

- The binding depends only on `Nickelony.CodeKit.Editor` and `Nickelony.CodeKit.Text` (plus AvalonEdit), so it takes no logging dependency
  and never pulls in the document store.
- The look is a theme. `FindBar`, `DiffPanel` and `MergePanel` are lookless controls, `EditorResourceKeys` declares the keys of the find bar, the find matches, the diff and merge surfaces and the editor
  surface, and a style or a template of a control restyles it. High contrast needs no code: WPF loads `Themes/Classic.xaml`, which reads every
  key from `SystemColors`, and a merged `Dark.xaml` outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.
- The language-feature controllers ship separately as `Nickelony.CodeKit.LanguageFeatures.Wpf`.
- The [editor usage guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorUsageGuide.md)
  owns thread affinity, lifecycle, the edit-target contract and its no-document exception, bookmarks,
  change markers, the folding margin, diagnostics, indentation, highlighting, engine-provided features, and the
  host-owned defaults.

## License

MIT © 2018-2026 Kewin Kupilas.
