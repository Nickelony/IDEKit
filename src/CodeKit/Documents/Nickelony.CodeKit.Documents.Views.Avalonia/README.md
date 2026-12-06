# Nickelony.CodeKit.Documents.Views.Avalonia

**The AvaloniaEdit document view** for the [`Nickelony.CodeKit.Documents.Views`](https://github.com/Nickelony/Toolkit/blob/main/src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/README.md) coordinator, in the [`Nickelony.CodeKit`](https://github.com/Nickelony/Toolkit) family: it shows a tracked document in a `TextEditor`, publishes typing to the document store, and takes refreshes from it without moving the caret.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.CodeKit.Documents.Views.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.CodeKit.Documents.Views.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

A host that opens documents through the coordinator takes this package for the editor side, and a host with another editor control derives its own view from `DocumentTextViewBase`. It references `Nickelony.CodeKit.Editor.Avalonia`, `Nickelony.CodeKit.Documents.Views`, `Nickelony.Toolkit.AsyncCoordination.Avalonia` and `Nickelony.Toolkit.Theming.Avalonia`.

## Getting started

```powershell
dotnet add package Nickelony.CodeKit.Documents.Views.Avalonia --prerelease
```

```csharp
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Avalonia;

// The host supplies the editor, the coordinator of its document store and the path of the file.
var view = new EditorDocumentView("main.lua #1", editor, publishDebounceDelay: TimeSpan.FromMilliseconds(300));

DocumentViewCoordinatorOpenResult opened = await coordinator.OpenWithViewAsync(path, view, DocumentOpenOptions.Default);
```

A host that also answers a conflict between typed text and another writer's text the same way passes a
`DocumentTextViewOptions` instead of the delay, for example
`new DocumentTextViewOptions { PublishDebounceDelay = TimeSpan.FromMilliseconds(300), ConflictPolicy = DocumentTextViewConflictPolicy.KeepViewText }`.
The default options leave the conflict to the host, which ends it with `KeepViewText` or `TakeStoreText`.

The `ChangeReviewPanel` is a lookless control whose look comes from a theme that the host includes once. Include the theme of the package, and select
the variant with `RequestedThemeVariant`:

```csharp
Uri theme = DocumentViewsResourceKeys.ThemeUri;
Application.Current.Styles.Add(new StyleInclude(theme) { Source = theme });
```

A panel without the include draws no look and logs one warning that names the address to include. High contrast is the `HighContrast` variant of
`Nickelony.Toolkit.Theming.Avalonia`, which a host selects while the platform asks for it. The tints and the icons of a review are the keys of
`EditorResourceKeys` that start with `DiffPanel`, which the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) explains.

The look of the panel is a set of keys of `DocumentViewsResourceKeys`, and a host remaps each one in a variant:

- **The buttons of the toolbar** read `ChangeReviewPanelButtonBackground`, `ChangeReviewPanelButtonForeground` and `ChangeReviewPanelButtonBorderBrush`, the hover
  pair `ChangeReviewPanelButtonBackgroundHover` and `ChangeReviewPanelButtonForegroundHover`, the pressed pair `ChangeReviewPanelButtonBackgroundPressed` and
  `ChangeReviewPanelButtonForegroundPressed`, and the radius `ChangeReviewPanelButtonCornerRadius` (3). The theme defines no value for the pressed pair, so a
  pressed button shows the hover pair, a host that remaps only the hover pair restyles the pressed button too, and each pressed key that a host defines wins over
  its hover key.
- **The list** reads `ChangeReviewPanelListBackground`, `ChangeReviewPanelListForeground` and `ChangeReviewPanelListBorderBrush`, the selected row
  `ChangeReviewPanelListRowBackgroundSelected` and `ChangeReviewPanelListRowForegroundSelected`, and the hover of a row `ChangeReviewPanelListRowBackgroundHover`.
  The theme defines no value for the hover of a row, so a row keeps the hover of the platform theme until a host defines the key.
- **The style classes** `ChangeReviewPanelButtonStyleClass` and `ChangeReviewPanelListRowStyleClass` are carried by the buttons and by the rows of the list, so a
  host selects `Button.nickelony-change-review-button` or `ListBoxItem.nickelony-change-review-list-row` to style them apart from its other buttons and list items.
  The package styles sit in the styles of the application, so a style of a host on the same class wins when it is closer to the control, such as the styles of a
  window, or comes later in the styles of the application.

## Remarks

- **Publishing.** Typing is a pending edit. The view publishes it after the publish debounce delay, or only when the coordinator asks when the delay is `null`.
- **Refreshing.** A refresh replaces only the runs of lines that differ, so the caret, the selection and the scroll position stay on their text.
- **Threads.** The view runs on the dispatcher of the thread that owns the editor, and one editor shows one view.
- **Undo.** `EditorUndoRecorder` mirrors the undo stack of the editor into the `Nickelony.Toolkit.Undo` history of its document, merges a run of typed characters into one step, and routes the undo gestures of the editor to the history. The [undo and redo of a document](https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document) section owns the rules.

## License

MIT © 2018-2026 Kewin Kupilas.
