# Shared source

`shared/` holds the product source that more than one project compiles, so each body exists once. A project links
a home into its build with one `<Compile>` item over the whole home (`shared\Home\**\*.cs`, with `LinkBase="."`), so
a new file needs no project edit, and nothing here builds on its own. Test source that several test
projects compile lives under `tests/`, in its family's folder. The
[editor sharing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorSharingGuide.md) says when a
piece belongs in a home and how a shared file is shaped, and the
[namespaces page](https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureNamespacesGuide.md#one-home-for-a-rule)
gives the reason.

## Homes

Each folder below is one home. A file that differs by editor engine or UI toolkit reads the `AVALONIA` define in an
`#if` header, which selects the toolkit `using` and the namespace.

| Home | Compiled by |
| --- | --- |
| `AsyncCoordination/` | `Nickelony.Toolkit.AsyncCoordination.Wpf`, `Nickelony.Toolkit.AsyncCoordination.Avalonia` |
| `Commands.Surface/` | `Nickelony.Toolkit.Commands.Surface.Wpf`, `Nickelony.Toolkit.Commands.Surface.Avalonia` |
| `Editor/` | `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor.Avalonia` |
| `Editor.Chat/` | `Nickelony.CodeKit.Chat.Wpf`, `Nickelony.CodeKit.Chat.Avalonia` |
| `Editor.Documents.Views/` | `Nickelony.CodeKit.Documents.Views.Wpf`, `Nickelony.CodeKit.Documents.Views.Avalonia` |
| `Editor.LanguageFeatures/` | `Nickelony.CodeKit.LanguageFeatures.Wpf`, `Nickelony.CodeKit.LanguageFeatures.Avalonia` |
| `Editor.Markdown/` | `Nickelony.CodeKit.Markdown.Wpf`, `Nickelony.CodeKit.Markdown.Avalonia` |
| `Editor.TextMate/` | `Nickelony.CodeKit.TextMate.Wpf`, `Nickelony.CodeKit.TextMate.Avalonia` |
| `Dialogs/` | `Nickelony.Toolkit.Dialogs.Wpf`, `Nickelony.Toolkit.Dialogs.Avalonia` |
| `MessageBox/` | `Nickelony.Toolkit.MessageBox.Wpf`, `Nickelony.Toolkit.MessageBox.Avalonia` |
| `Modal/` | `Nickelony.Toolkit.Modal.Wpf`, `Nickelony.Toolkit.Modal.Avalonia` |
| `ColorPicker/` | `Nickelony.Toolkit.ColorPicker.Wpf`, `Nickelony.Toolkit.ColorPicker.Avalonia` |
| `DragAndDrop/` | `Nickelony.Toolkit.DragAndDrop.Wpf`, `Nickelony.Toolkit.DragAndDrop.Avalonia` |
| `TreeList/` | `Nickelony.Toolkit.TreeList.Wpf`, `Nickelony.Toolkit.TreeList.Avalonia` |
| `Localization/` | `Nickelony.Toolkit.Localization.Wpf`, `Nickelony.Toolkit.Localization.Avalonia` |
| `KeyBindings/` | `Nickelony.Toolkit.KeyBindings.Wpf`, `Nickelony.Toolkit.KeyBindings.Avalonia` |
| `QuickPick/` | `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.QuickPick.Avalonia` |
| `Samples/` | `Nickelony.Samples.Wpf`, `Nickelony.Samples.Avalonia` |
| `docs/` | no project |

`docs/` holds XML documentation fragments. An `<include>` element in a project's XML comments pulls a fragment in,
so the prose that two bindings repeat has one home. No project compiles the folder.

## What the define selects

`AVALONIA` is derived: `Directory.Build.targets` defines it for a project that states
`<EditorEngine>Avalonia</EditorEngine>` or `<AdapterEngine>Avalonia</AdapterEngine>`, and a project that
states `Wpf` compiles the `#else` branch.
