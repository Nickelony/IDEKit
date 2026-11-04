# Shared source

`shared/` holds the product source that more than one project compiles, so each body exists once. A project links
a home into its build with a `<Compile>` item, and nothing here builds on its own. Test source that several test
projects compile lives under `tests/`, in its family's folder. The
[editor sharing guide](https://github.com/Nickelony/Toolkit/blob/main/docs/EditorSharingGuide.md) says when a
piece belongs in a home and how a shared file is shaped, and the
[architecture guide](https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureGuide.md#one-home-for-a-rule)
gives the reason.

## Homes

Each folder below is one home. A file that differs by editor engine or UI toolkit reads the define of its row in an
`#if` header, which selects the toolkit `using` and the namespace.

| Home | Compiled by | Define |
| --- | --- | --- |
| `AsyncCoordination/` | `Nickelony.Toolkit.AsyncCoordination.Wpf`, `Nickelony.Toolkit.AsyncCoordination.Avalonia` | `AVALONIAASYNCCOORDINATION` |
| `Editor/` | `Nickelony.CodeKit.Editor.Wpf`, `Nickelony.CodeKit.Editor.Avalonia` | `AVALONIAEDIT` |
| `Editor.LanguageFeatures/` | `Nickelony.CodeKit.LanguageFeatures.Wpf`, `Nickelony.CodeKit.LanguageFeatures.Avalonia` | `AVALONIAEDIT` |
| `Editor.Markdown/` | `Nickelony.CodeKit.Markdown.Wpf`, `Nickelony.CodeKit.Markdown.Avalonia` | `AVALONIAEDIT` |
| `Editor.TextMate/` | `Nickelony.CodeKit.TextMate.Wpf`, `Nickelony.CodeKit.TextMate.Avalonia` | `AVALONIAEDIT` |
| `KeyBindings/` | `Nickelony.Toolkit.KeyBindings.Wpf`, `Nickelony.Toolkit.KeyBindings.Avalonia` | `AVALONIAKEYBINDINGS` |
| `QuickPick/` | `Nickelony.Toolkit.QuickPick.Wpf`, `Nickelony.Toolkit.QuickPick.Avalonia` | `AVALONIAQUICKPICK` |
| `Samples/` | `Nickelony.Samples.Wpf`, `Nickelony.Samples.Avalonia` | `AVALONIAEDIT` |
| `docs/` | no project | none |

`docs/` holds XML documentation fragments. An `<include>` element in a project's XML comments pulls a fragment in,
so the prose that two bindings repeat has one home. No project compiles the folder.

## What the defines select

- **`AVALONIAEDIT`** is derived. A project states `<EditorEngine>Avalonia</EditorEngine>`, and
  `Directory.Build.targets` defines the symbol for it. A project that states `Wpf` compiles the `#else` branch.
- **`AVALONIAASYNCCOORDINATION`**, **`AVALONIAKEYBINDINGS`** and **`AVALONIAQUICKPICK`** are defined by the project file of
  `Nickelony.Toolkit.AsyncCoordination.Avalonia`, of `Nickelony.Toolkit.KeyBindings.Avalonia` and of
  `Nickelony.Toolkit.QuickPick.Avalonia`. Their projects state no editor engine, because they reference no editor.
