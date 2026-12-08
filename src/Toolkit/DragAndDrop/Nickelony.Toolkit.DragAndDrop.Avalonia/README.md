# Nickelony.Toolkit.DragAndDrop.Avalonia

**Drag and drop for any Avalonia control**: attached properties that make a list box reorder its items and exchange them with other lists, the drag of the system, the lookless drop line, drop highlight and drop hint, and a preview that follows the pointer, as a window where the platform lets an application place one and as a layer in the window on native Wayland.

[![NuGet](https://img.shields.io/nuget/v/Nickelony.Toolkit.DragAndDrop.Avalonia.svg)](https://www.nuget.org/packages/Nickelony.Toolkit.DragAndDrop.Avalonia)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](https://github.com/Nickelony/Toolkit/blob/main/LICENSE)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4.svg)](https://dotnet.microsoft.com/download/dotnet/8.0)

The package carries the Avalonia half of drag and drop and shares its one source with the WPF package. `Nickelony.Toolkit.DragAndDrop` holds the model, and `Nickelony.Toolkit.TreeList.Avalonia` takes this package for the drags and the drop indicator of its rows. It depends on `Nickelony.Toolkit.DragAndDrop`, `Nickelony.Toolkit.Theming.Avalonia` and Avalonia.

## Getting started

```sh
dotnet add package Nickelony.Toolkit.DragAndDrop.Avalonia --prerelease
```

The controls are lookless, so the application adds the theme of the package to its styles once. Without it they draw nothing, and each control type logs a warning that names this address:

```csharp
Uri theme = DragAndDropResourceKeys.ThemeUri;
Styles.Add(new StyleInclude(theme) { Source = theme });
```

Two attached properties make a list box reorder its items by drag, with no policy and no code. A window that sets one hub lets its lists and tree lists exchange items:

```xml
<ListBox xmlns:dd="using:Nickelony.Toolkit.DragAndDrop.Avalonia"
         ItemsSource="{Binding Steps}" SelectionMode="Multiple"
         dd:DragAndDropBehavior.IsDragSource="True" dd:DragAndDropBehavior.IsDropTarget="True" />
```

```csharp
DragAndDropBehavior.SetHub(window, new DragHub());
```

An element that is no list takes drops of the system itself, and each event arrives as a `DropInput` of `Nickelony.Toolkit.DragAndDrop.Adapters` with the single effect to hand back to the system:

```csharp
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Avalonia;

using IDisposable subscription = SystemDrag.AttachTarget(
    list,
    dragOver: input => input.FilePaths.Count > 0 ? TransferEffects.Copy : TransferEffects.None,
    dragLeave: () => { },
    drop: input => input.FilePaths.Count > 0 ? TransferEffects.Copy : TransferEffects.None);
```

A source starts the drag of the system from the event of the press that began it, with the request that a `DragSourceCoordinator` built, and shows a preview while it runs:

```csharp
TransferEffects effect;

using (var preview = new DragPreviewPresenter())
{
    preview.Show(list, new DragPreviewModel(request.Session.Items, request.Label));
    effect = await SystemDrag.StartAsync(list, triggerEvent: pressedEventArgs, request);
}
```

The `using` closes the preview when the drag ends or throws. A host that keeps one presenter for many drags calls `Close` in a `finally` after each drag, and the owner of the presenter disposes it, which closes an open preview; `Show` after `Dispose` throws `ObjectDisposedException`.

## Remarks

- **The built-in handler covers `ListBox`, a flat `ItemsControl` and `TreeView`.** A press on a selected item of a selection waits for the release, and a drop lands beside the item under the pointer in the list that receives the items.
- **A hover ends only when no enter follows a leave.** A tree view takes a drop before, after or inside a node, and it expands a collapsed node under a resting pointer.
- **Alt+Up and Alt+Down move the selected items through the drop policy.** The keys build the same request as a drop beside the neighbor.
- **The indicator is a templated control in the adorner layer.** A control with no layer above it takes the drop with no indicator.
- **`ReportFault` receives the failures the behavior contained,** such as a policy that threw and a source under another hub.
- **The Avalonia drag starts from the press event and is awaited.** A call with no press event starts no drag and returns `TransferEffects.None`.
- **The look is a theme.** `DropLine`, `DropHighlight`, `DropHint` and `DragPreview` are lookless controls with a Light, Dark and `HighContrast` entry for each key of `DragAndDropResourceKeys`, and a style or a theme of one type restyles it.
- **High contrast needs the host to assign a variant.** Fluent has no high-contrast variant, so the host assigns `ThemeVariantResolver.Resolve(requested, PlatformSettings)` of `Nickelony.Toolkit.Theming.Avalonia` to `RequestedThemeVariant`.
- **The preview follows the cursor where the system reports it.** Windows, macOS and X11 report the position for the whole screen. On native Wayland the preview is a layer in the window of the source and follows only what that window sees.
- **The preview reads its keys from the source once.** `Show` resolves each key of `DragPreview` on the element that starts the drag, in the theme variant of that element, so a value set on an ancestor of the source reaches the preview window. The window also takes the font family and the font size of the source, so the label draws in the font of the list it was dragged from; a style of `DragPreview` that sets a font wins over it. `DragPreviewPresenter.ShownHeight` is the height of the open preview, which a control that draws text beside the pointer places it below. On Windows the window is exactly as large as its label and its padding, with no minimum size of the system around it, and where it is larger, `ShownHeight` is the height of the window.
- **A drag lasts seconds, so a variant switch reaches the next drag.**
- **A target answers with one effect,** because the system applies its own modifier rules to a set of several.

The [drag and drop guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropGuide.md) owns the policies, the hub and the handler, the [design note](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropDesign.md) owns the reasons, and the [theming guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingGuide.md) owns the keys and the variants.

## License

MIT © 2018-2026 Kewin Kupilas.
