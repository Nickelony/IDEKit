# Nickelony.CodeKit.Documents.Views.Wpf

**The AvalonEdit document view** for the [`Nickelony.CodeKit.Documents.Views`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/README.md) coordinator, in the [`Nickelony.CodeKit`](https://github.com/Nickelony/Toolkit) family: it shows a tracked document in a `TextEditor`, publishes typing to the document store, and takes refreshes from it without moving the caret.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.Wpf.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A host that opens documents through the coordinator takes this package for the editor side, and a host with another editor control derives its own view from `DocumentTextViewBase`. It references `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.Toolkit.AsyncCoordination.Wpf` and `Nickelony.Toolkit.Theming.Wpf`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Documents.Views.Wpf --prerelease
```

```csharp
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Wpf;

// The host supplies the editor, the coordinator of its document store and the path of the file.
var view = new EditorDocumentView("main.lua #1", editor, publishDebounceDelay: TimeSpan.FromMilliseconds(300));

DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(path, view, DocumentOpenOptions.Default);
```

A host that also answers a conflict between typed text and another writer's text the same way passes a
`DocumentTextViewOptions` instead of the delay, for example
`new DocumentTextViewOptions { PublishDebounceDelay = TimeSpan.FromMilliseconds(300), ConflictPolicy = DocumentTextViewConflictPolicy.KeepViewText }`.
The default options leave the conflict to the host, which ends it with `KeepViewText` or `TakeStoreText`.

The `ChangeReviewPanel` is a lookless control, and the Light theme needs no include. For Dark, merge the dictionary into the resources of the
application, next to the ones of the editor package:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DocumentViewsResourceKeys.DarkThemeUri });
```

High contrast needs no code: WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`, and a merged `Dark.xaml` outranks it, so a
host merges no variant while `SystemParameters.HighContrast` is set. The tints and the icons of a review are the keys of `EditorResourceKeys` that
start with `DiffPanel`, which the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) explains.

The look of the panel is a set of keys of `DocumentViewsResourceKeys`, and a host remaps each one:

- **The buttons of the toolbar** read `ChangeReviewPanelButtonBackground`, `ChangeReviewPanelButtonForeground` and `ChangeReviewPanelButtonBorderBrush`, the hover
  pair `ChangeReviewPanelButtonBackgroundHover` and `ChangeReviewPanelButtonForegroundHover`, the pressed pair `ChangeReviewPanelButtonBackgroundPressed` and
  `ChangeReviewPanelButtonForegroundPressed`, and the radius `ChangeReviewPanelButtonCornerRadius` (3). The theme defines no value for the pressed pair, so a
  pressed button shows the hover pair, a host that remaps only the hover pair restyles the pressed button too, and each pressed key that a host defines wins over
  its hover key.
- **The list** reads `ChangeReviewPanelListBackground`, `ChangeReviewPanelListForeground` and `ChangeReviewPanelListBorderBrush`, the selected row
  `ChangeReviewPanelListRowBackgroundSelected` and `ChangeReviewPanelListRowForegroundSelected`, and the hover of a row `ChangeReviewPanelListRowBackgroundHover`
  (transparent, so a row shows no hover until a host defines one).
- **The styles** `ChangeReviewPanelButtonStyle` and `ChangeReviewPanelListRowStyle` hold the flat look of the buttons and the rows. The theme defines them, so
  the panel looks the same without a host, and a style that a host defines under the same key replaces the look of the buttons or the rows. A host style that
  is `BasedOn` the package style, `{StaticResource {x:Static keys:DocumentViewsResourceKeys.ChangeReviewPanelButtonStyle}}`, extends it instead and keeps its
  template.

## Remarks

- **Publishing.** Typing is a pending edit. The view publishes it after the publish debounce delay, or only when the coordinator asks when the delay is `null`.
- **Refreshing.** A refresh replaces only the runs of lines that differ, so the caret, the selection and the scroll position stay on their text.
- **Threads.** The view runs on the dispatcher of the thread that owns the editor, and one editor shows one view.
- **Undo.** `EditorUndoRecorder` mirrors the undo stack of the editor into the `Nickelony.Toolkit.Undo` history of its document, merges a run of typed characters into one step, and routes the undo gestures of the editor to the history. The [undo and redo of a document](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document) section owns the rules.

## License

MIT © 2018-2026 Kewin Kupilas.
