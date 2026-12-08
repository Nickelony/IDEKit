# Nickelony.Toolkit.DragAndDrop.Wpf

**Drag and drop for any WPF control**: attached properties that make a list box reorder its items and exchange them with other lists, the drag of the system, the lookless drop line, drop highlight and drop hint, and a preview window that follows the pointer, also over other windows and applications.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragAndDrop.Wpf.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragAndDrop.Wpf)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package carries the WPF half of drag and drop and shares its one source with the Avalonia package. `Nickelony.Toolkit.DragAndDrop` holds the model, and `Nickelony.Toolkit.TreeList.Wpf` takes this package for the drags and the drop indicator of its rows.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragAndDrop.Wpf --prerelease
```

Two attached properties make a list box reorder its items by drag, with no policy and no code. A window that sets one hub lets its lists and tree lists exchange items:

```xml
<ListBox xmlns:dd="clr-namespace:Nickelony.Toolkit.DragAndDrop.Wpf;assembly=Nickelony.Toolkit.DragAndDrop.Wpf"
         ItemsSource="{Binding Steps}" SelectionMode="Extended"
         dd:DragAndDropBehavior.IsDragSource="True" dd:DragAndDropBehavior.IsDropTarget="True" />
```

```csharp
DragAndDropBehavior.SetHub(window, new DragHub());
```

The Light theme needs no include. For Dark, merge the dictionary into the resources of the application:

```csharp
Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DragAndDropResourceKeys.DarkThemeUri });
```

An element that is no list takes drops of the system itself, and each event arrives as a `DropInput` of `Nickelony.Toolkit.DragAndDrop.Adapters` with the single effect to hand back to the system:

```csharp
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Wpf;

using IDisposable subscription = SystemDrag.AttachTarget(
    list,
    dragOver: input => input.FilePaths.Count > 0 ? TransferEffects.Copy : TransferEffects.None,
    dragLeave: () => { },
    drop: input => input.FilePaths.Count > 0 ? TransferEffects.Copy : TransferEffects.None);
```

A source starts the drag of the system with the request that a `DragSourceCoordinator` built, and shows a preview while it runs:

```csharp
TransferEffects effect;

using (var preview = new DragPreviewPresenter())
{
    preview.Show(list, new DragPreviewModel(request.Session.Items, request.Label));
    effect = await SystemDrag.StartAsync(list, triggerEvent: null, request);
}
```

The `using` closes the preview when the drag ends or throws. A host that keeps one presenter for many drags calls `Close` in a `finally` after each drag, and the owner of the presenter disposes it, which closes an open preview; `Show` after `Dispose` throws `ObjectDisposedException`.

## Remarks

- **The built-in handler covers `ListBox`, `ListView`, a flat `ItemsControl` and `TreeView`.** A press on a selected item of a selection waits for the release, and a drop lands beside the item under the pointer in the list that receives the items.
- **A hover ends only when no enter follows a leave.** A tree view takes a drop before, after or inside a node, and it expands a collapsed node under a resting pointer.
- **Alt+Up and Alt+Down move the selected items through the drop policy.** The keys build the same request as a drop beside the neighbor.
- **The indicator is a templated control in the adorner layer.** A control with no layer above it takes the drop with no indicator, and a view that sorts or groups refuses a reorder with the reason.
- **`ReportFault` receives the failures the behavior contained,** such as a policy that threw and a source under another hub.
- **The WPF drag is a modal loop.** `StartAsync` returns when the loop ends, and a timer and the dispatcher keep running inside it while a button is held.
- **The look is a theme.** `DropLine`, `DropHighlight`, `DropHint` and `DragPreview` are lookless controls, `DragAndDropResourceKeys` declares their keys, and a style or a template of one type restyles it.
- **High contrast needs no code.** WPF loads `Themes/Classic.xaml`, which reads every key from `SystemColors`, and a merged `Dark.xaml` outranks it, so a host merges no variant while `SystemParameters.HighContrast` is set.
- **The preview is a window of its own.** It is transparent, never takes the focus or a pointer event, and follows the cursor position of the system on a 16 ms timer, so it leaves the window of the source.
- **The preview reads its keys from the source once.** `Show` resolves each key of `DragPreview` on the element that starts the drag. A value set on an ancestor of the source, in its resources or in the application's dictionaries, reaches the window, which does not inherit from it. The window also takes the font family and the font size of the source, so the label draws in the font of the list it was dragged from; a style of `DragPreview` that sets a font wins over it. `DragPreviewPresenter.ShownHeight` is the height of the open preview, which a control that draws text beside the pointer places it below. The window is exactly as large as its label and its padding, with no minimum size of the system around it, in a system-aware and in a Per-Monitor-V2 process, so `ShownHeight` is the height of the label row.
- **A host with no `Application` sets the keys on an ancestor of the source.** A WPF control in an `ElementHost` is one such host.
- **A target answers with one effect,** because the system applies its own modifier rules to a set of several.

The [drag and drop guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropGuide.md) owns the policies, the hub and the handler, the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropDesign.md) owns the reasons, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
