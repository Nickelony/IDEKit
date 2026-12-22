# Sample hosts

Two runnable editors show the packages working together: a WPF host over AvalonEdit and an Avalonia host over
AvaloniaEdit. Both compile the same source from
[`shared/Samples`](https://github.com/Nickelony/Toolkit/tree/main/shared/Samples), which selects the
engine with `#if AVALONIA`, so each head holds only its windows and its start-up code.

```powershell
dotnet run --project samples/Nickelony.Samples.Wpf
dotnet run --project samples/Nickelony.Samples.Avalonia -- C:\path\to\a\folder
```

The editor opens the folder that its first argument names, or the `Nickelony.Samples` folder of the temporary
folder without one. It writes its starter files - a Lua script with a module in `lib`, a JSON settings file, a
Markdown readme and a C# and a Visual Basic file - into the default folder, a new folder or an empty one.
It leaves the files of a folder of your own as they are. A starter file that is already there keeps its text, so
delete it to get the current template.

The editor keeps its own state, the open tabs and the bookmarks, in a hidden `.nickelony-samples` folder below the
folder it opens. A sample is not a package: nothing packs it and no library references it.

## How the source is laid out

Each language feature has one folder, named for the `Nickelony.CodeKit.LanguageFeatures` namespace it shows.
The folder holds two kinds of file:

- A `Sample{Feature}` type wires the library to one editor, for example
  [`Hover/SampleHover.cs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Hover/SampleHover.cs).
- An in-process provider answers the feature without a language server, for example
  [`Hover/KeywordHoverProvider.cs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Hover/KeywordHoverProvider.cs).

[`SampleLanguageSession`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageSession.cs)
creates one of each wiring type per editor, and
[`SampleWorkbench`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleWorkbench.cs)
composes the collaborators of the window, each a class of its own for one concern: the tabs, saving and closing documents, the
explorer entries, find and replace, navigation, the language servers and the commands. Each head lays its controls out
over the workbench, builds its menus from the commands and holds the child windows a command asks for. Every menu item
shows its shortcut, and **View > Key bindings** changes it.

One `CommandCatalog` and one `CommandRunner` serve the keys, the menus, the palette and the windows, so a command
runs the same request from each of them. The **Output** tab logs every run from `CommandRunner.CommandRunCompleted`, for example
`view.toggleTheme -> Completed`, and the status line shows the reason of a run that did not complete.

## Find a feature

Each folder below is under [`shared/Samples`](https://github.com/Nickelony/Toolkit/tree/main/shared/Samples).

### Language features

| Feature | Try it in the window | Folder | Library entry point |
| --- | --- | --- | --- |
| Completion and snippets | Type a letter outside a comment or a string, type `.`, or choose **Edit > Complete word**; `fun` offers the `function` snippet, whose placeholders Tab steps through, `cla` offers the `class` snippet, whose name repeats in several lines and whose arguments nest two placeholders, letters that are not next to each other match too (`fn` offers `function`), ranked by how well they match, and the tooltip of a function renders its Markdown documentation | `Completion` | `CompletionControllerFactory`, `CompletionPresenter`, `CompletionFilter.FilterByFuzzyWord`, `CompletionControllerHooks.GetScopeAt`, `CompletionScopeTracker`, `CompletionPresenterHooks.BuildMarkdownContent`, `ICompletionTriggerCharacters`, `CompletionInsertTextFormat.Snippet` |
| Hover with Markdown, and the diagnostic under the pointer | Rest the pointer on `greet`, `print` or a `TODO`, then move it onto the popup, which stays open while the pointer is over it; `hoverDelay` in the settings sets the wait | `Hover` | `HoverControllerFactory`, `HoverPresenter`, `HoverPresentationOptions`, `HoverPointerOptions`, `HoverDecision` |
| The diagnostic hover with its detail: the code is a link when the server gave one, and each related place is a link that selects it in the editor or opens its document | Open a Lua file that declares one function twice, rest the pointer on the second declaration and click the first-declaration link; with the Roslyn server running, rest the pointer on a call of an obsolete method and click its code | `Hover` | `DiagnosticHoverOperations`, `CodeEditorDiagnosticExtensions`, `DiagnosticRelatedInformation` |
| The quick fixes of a diagnostic in its hover: a row below the message opens the menu of the fixes where the popup was, whatever the caret does | Open `settings.json`, rest the pointer on the trailing spaces of line 2 and click `Quick Fix...`, then `Trim trailing whitespace`; rest it on the `TODO` marker and no row shows. With the Roslyn server running, rest it on an unused `using` of `Sample.cs` | `CodeActions` | `DiagnosticQuickFixControllerFactory`, `DiagnosticQuickFixPresenter`, `HoverQuickFixHooks` |
| Text that a diagnostic tags is drawn differently: an unused `using` is faded and a call of an obsolete method is struck through | Start the Roslyn server and open `Sample.cs` after adding `using System.Linq;` and a call of a method marked `[Obsolete]`; `NICKELONY_SAMPLE_ROSLYN_SERVER` names the server | `Diagnostics` | `DiagnosticTagColorizer`, `EditorResourceKeys`, `DiagnosticTags` |
| Highlighted code blocks in a popup | Rest the pointer on `greet` | `Presentation` | `MarkdownRenderer`, `CodeBlockHighlightingInstaller` |
| Signature help | Type `print(`, then move the caret out of the call or press Esc | `SignatureHelp` | `SignatureHelpControllerFactory`, `SignatureHelpPresenter`, `ISignatureHelpTriggerCharacters` |
| Code actions | Choose **Edit > Quick fix** on a line that ends in spaces, or click the light bulb | `CodeActions`, `Documents` | `CodeActionControllerFactory`, `CodeActionPresenter`, `WorkspaceEditApplier` |
| Diagnostics and the problems list | See the `prnt` call of the script, then choose **Navigate > Next problem** | `Diagnostics` | `DiagnosticsControllerFactory`, `DiagnosticsController` |
| Diagnostics of a whole project | Open `README.md` and type `TODO` or `FIXME` in it or in any other Markdown or text file of the folder; each open editor of such a file marks the marker as information, and deleting the marker clears it | `Diagnostics` | `ProjectDiagnosticsSource`, `ProjectDiagnosticsSourceHooks`, `DiagnosticRangeConversion.FromLineAndCharacter` |
| Problems of files that no tab shows | With the Lua server running, the **Problems** tab also lists what the server reports for the other Lua files of the folder; choosing a row opens its file at the problem | `Diagnostics` | `IWorkspaceDiagnosticsSource`, `LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics` |
| A problems list grouped by source and file, ordered by severity and place, with its counts in the tab title and a filter | Read the title of the **Problems** tab while a file has problems, then type part of a message, a source or a file name in the box above the list | [`Workbench/SamplePanels`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SamplePanels.cs) | `ProblemTracker`, `ProblemTrackerOptions`, `ProblemEntry`, `ProblemFilter` |
| Semantic tokens | The names of called functions take their own color | `SemanticTokens` | `SemanticTokensControllerFactory`, `SemanticTokensColorizer` |
| Go to definition, into another file too | Choose **Navigate > Go to definition**, or Ctrl+click a name | `Navigation` | `CodeEditorDefinitionExtensions.GoToDefinitionAsync`, `TextAreaNavigationExtensions.AttachGoToDefinitionOnClick` |
| Go to type definition, declaration and implementations through a language server | With the Lua server running, put the caret on a name and choose **Navigate > Go to type definition**, **Go to declaration** or **Go to implementations** (Ctrl+Shift+F12, Ctrl+Alt+F12, Ctrl+F12); more than one implementation fills the **References** tab | `Navigation` | `CodeEditorDefinitionExtensions.GoToTypeDefinitionAsync`, `GoToDeclarationAsync`, `GoToImplementationAsync` |
| The occurrences of the symbol at the caret, marked as reads and writes | With the Lua server running, rest the caret on a name and read the shaded rectangles behind every use of it; move the caret off the name and they go | `DocumentHighlights` | `DocumentHighlightControllerFactory`, `DocumentHighlightRenderer`, `IDocumentHighlightProvider` |
| Growing the selection one syntactic step at a time | With the Lua server running, put the caret in a name and choose **Edit > Expand selection** (Shift+Alt+Right) again and again, then **Edit > Shrink selection** (Shift+Alt+Left) to step back | `SelectionRanges` | `SelectionRangeControllerFactory`, `SelectionRangeController`, `ISelectionRangeProvider` |
| Opening a file that a Lua `require` names | Put the caret in the module name of `require("lib.util")` and choose **Navigate > Open link** (Ctrl+Alt+Enter), or Ctrl+click the underlined name; the in-process Lua provider links a module whose file exists, and the Lua server of the **Language** menu advertises no links | `DocumentLinks` | `DocumentLinkControllerFactory`, `DocumentLinkColorizer`, `IDocumentLinkProvider` |
| The names of the parameters in front of the arguments of a call | Read the gray names before the arguments of a call to a function the script declares; with the Lua server running, the server names the parameters of a library function too. Choose **View > Toggle inlay hints** to hide them, and press Right across a hint to see the caret cross it without an extra stop | `InlayHints` | `InlayHintControllerFactory`, `InlayHintGenerator`, `IInlayHintProvider` |
| A suggestion as faded text after the caret | Type `f` at the end of a line in a Lua script and read the faded statement template after the caret; press Tab to insert it, Ctrl+Right to insert one word, Alt+] and Alt+[ to step through the alternatives, Escape to dismiss it, or choose **Edit > Trigger inline suggestion** (Alt+) to ask at once. **View > Toggle inline suggestions** turns the feature off. The Lua server of the **Language** menu advertises no inline completion, so the suggestions come from the in-process provider | `InlineCompletions` | `InlineCompletionControllerFactory`, `InlineCompletionGenerator`, `IInlineCompletionProvider` |
| The number of references above each function the script declares | Read the gray lens above `local function greet`, and click it: the sample moves the caret to the declaration and runs **Navigate > Find all references**. The lens takes a row of its own, so the line numbers still stand beside the code. With the Lua server running, the server counts the references of every declaration | `CodeLenses` | `CodeLensControllerFactory`, `CodeLensPresentationOptions`, `ICodeLensProvider` |
| A swatch in front of each quoted hexadecimal color, and the other ways to write the color | Read the orange square before `"#ff8000"` at the end of `sample.lua`, then click it, or put the caret in the color and press Ctrl+K Ctrl+C (**Edit > Change color**), and choose a presentation in the list; the in-process provider offers the hexadecimal form and an `rgb` call, and LuaLS answers its own presentations. Choose **View > Toggle color swatches** to hide the swatches | `DocumentColors` | `DocumentColorControllerFactory`, `DocumentColorGenerator`, `IDocumentColorProvider`, `IColorPresentationProvider` |
| One edit of a name that renames its other occurrences as you type | Choose **View > Toggle linked editing**, put the caret in `count_words` or `total`, wait for the shading of every occurrence, and type in the name; every other occurrence follows, and Ctrl+Z undoes the typed character and the follow-up together. Move the caret out of the name to end the link. The in-process provider links the occurrences of a name outside comments and strings; LuaLS answers no linked editing | `LinkedEditing` | `LinkedEditingControllerFactory`, `LinkedEditingController`, `ILinkedEditingRangeProvider` |
| The values of the local variables at the end of the lines above the caret | Choose **View > Toggle inline values**, then move the caret down the script: the stopped location is the caret line, so each declaration above it shows `name = literal` in gray after the line, and each later use of a variable shows the value that the sample evaluates for it. The sample has no debugger, so a variable holds the literal it is declared with. The in-process provider reads the script; LuaLS answers no inline values | `InlineValues` | `InlineValueControllerFactory`, `InlineValueGenerator`, `IInlineValueProvider` |
| The callers and the callees of a function, one level per request | Put the caret in a function and choose **Navigate > Show incoming calls** (Shift+Alt+H) or **Show outgoing calls**, then double-click a row of the **Hierarchy** tab, or press Right or Left on it, to list or hide the level below it. The in-process provider reads the calls of the script, and the top-level code appears as a caller named `(main chunk)`; LuaLS answers no call hierarchy | `Hierarchy` | `HierarchyTree`, `ICallHierarchyProvider`, `HierarchyItem` |
| Back, forward and the last edit location | Click two lines far apart, choose **Navigate > Go to definition**, or Ctrl+click a name, then press Alt+Left, Alt+[ or the back side button of the mouse to return and Alt+Right, Alt+] or the forward button to go on; Ctrl+K Ctrl+Q goes to the last edit and skips an edit near the caret. A switch of tab, a problem row and a search result are jumps too, and the places follow the text, a rename, a move and a delete | `Navigation` | `NavigationHistory`, `NavigationStep`, `NavigationHistoryObserver` |
| Find references | Choose **Navigate > Find all references**, then click a row of the **References** tab | `Navigation` | `IReferenceProvider`, `NavigationLocation`, `CodeEditorNavigationExtensions.ApplyLocation` |
| Outline | Type in the filter box, or click a row | `DocumentSymbols` | `DocumentSymbolOutlineBuilder`, `DocumentSymbolFilter`, `DocumentSymbolController.RefreshAsync` |
| The headings of a Markdown file as its outline, read from the content model with a walk of the sample's own | Open `README.md` and read the **Outline** tab | [`DocumentSymbols/MarkdownHeadingScanner`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/DocumentSymbols/MarkdownHeadingScanner.cs) | `MarkdownDocumentModelBuilder`, `MarkdownBlock`, `MarkdownInline` |
| Breadcrumbs: the symbol path of the caret, with a list of siblings for each segment | Open `README.md`, click into a section, then click a segment of the bar above the editor and pick another heading; the caret jumps there | `DocumentSymbols` | `DocumentSymbolControllerFactory`, `BreadcrumbsControllerFactory`, `BreadcrumbBar`, `DocumentSymbolPath` |
| Sticky scroll: the headings of the sections the view is inside, pinned to its top | Open `README.md` and scroll into the middle of a section; click a pinned heading to scroll back to it | `DocumentSymbols` | `StickyScrollControllerFactory`, `StickyScrollStrip` |
| Folding the blocks of a script from the ranges of a language server | With the Lua server running, rest the pointer on the margin right of the line numbers to see the chevrons, click the one beside the `function` line, and edit above the fold | `Folding` | `FoldingControllerFactory`, `FoldingController`, `FoldingControllerOptions`, `FoldingChevronMargin` |
| Folding the sections of a Markdown file from a provider of the sample's own | Open `README.md`, rest the pointer on the margin and click the chevron beside a heading | [`Folding/MarkdownHeadingFoldingProvider`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Folding/MarkdownHeadingFoldingProvider.cs) | `IFoldingRangeProvider`, `FoldingRange` |
| The words of the open documents as completion items, with no server | Open `Sample.cs` while Roslyn is stopped, type `Gre` in the class and press Ctrl+Space: `Greeter` and `Greet` are offered from the text, and so are the words of the other open C# files | `Completion` | `WordCompletionProvider`, `WordCompletionOptions` |
| Folds by region markers, brackets and indentation, with no server | Open `Sample.cs` or `settings.json` while Roslyn is stopped, or `sample.lua` while no Lua server runs, and read the chevrons beside the blocks: the curly brackets fold in C# and JSON, the indentation folds Lua and Visual Basic, and `-- region` lines fold in Lua | `Folding` | `StructuralFoldingRangeProvider`, `StructuralFoldingOptions`, `LanguageConfigurationFoldingExtensions` |
| An outline from regular expressions of the host, with no server | Open `Sample.cs` or `settings.json` and read the **Outline** tab: the types and methods of C#, and the keys of the JSON file by their indentation | `DocumentSymbols` | `RegexDocumentSymbolProvider`, `RegexSymbolRule` |
| Every occurrence of the word at the caret, with no server | Put the caret in `Greet` of `Sample.cs` or in a name of `sample.lua` without a Lua server and read the shaded rectangles; a word that occurs once marks nothing | `DocumentHighlights` | `WordDocumentHighlightProvider` |
| A language served by a grammar and a language configuration, with no code | Open `sample.lua`: the highlighting, the comment toggle (Ctrl+/), the pairs that close and wrap a selection, the bracket colors and the indent after `then` all come from the files in `Languages/lua` beside the executable. Add a folder with a `package.json`, a grammar and a configuration there, and its extension opens in that language | [`Language/SampleLanguages`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguages.cs) | `LanguageManifestParser`, `LanguageCatalog`, `LanguageConfigurationParser`, `TextMateGrammarReader` |
| Rename across documents, open or not | Open `lib/util.lua`, put the caret on `shout` of `function util.shout`, and choose **Edit > Rename symbol**; the call in `sample.lua` follows and the qualifier stays | `Rename`, `Documents` | `IRenameProvider`, `WorkspaceEditApplier` |
| Formatting through a provider | Choose **Edit > Format document** with the Lua server running | `Formatting` | `FormattingService` |
| Formatting a selection, and the line around the caret as a trigger character is typed | With the Lua server running, select two lines and choose **Edit > Format selection** (Ctrl+K Ctrl+F); type a character the server names, such as a newline, and read the status line | `Formatting` | `FormattingService.FormatRangeAsync`, `FormattingServiceExtensions.AttachOnTypeFormatting`, `IOnTypeFormattingTriggerCharacters` |

A language server answers the same features through one provider; see
[`SampleLanguageFeatures.FromServer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Language/SampleLanguageFeatures.cs).
A right-click in an editor offers the language commands of the menus.

### Documents and views

| Feature | Try it in the window | Source | Library entry point |
| --- | --- | --- | --- |
| Opening and saving through the view coordinator, with a question for unsaved changes on close | Edit a tab, then close it | [`Documents/SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs) | `DocumentViewCoordinator`, `DocumentTextViewBase`, `PublishPendingEditsAsync` |
| Two editors of one document, kept in step, each in a group of its own | Choose **View > Split editor** (Ctrl+\) or **View > Split editor down**, then type in either one | [`Workbench/SampleTabs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabs.cs) | `DocumentViewCoordinator.OpenWithViewAsync`, `EditorLayout.Split`, `EditorSplitDirection` |
| Docked groups and panels, with floating windows (Dock in the Avalonia head, AvalonDock in the WPF head) | Drag a tab onto an edge of a group to split it, drag a tab out of the window to float it and back into a group, then close the window and start it again | [`SampleDockState` of the Avalonia head](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Avalonia/SampleDockState.cs), [`SampleDockState` of the WPF head](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleDockState.cs) | `EditorDockPresenter`, `EditorAvalonDockPresenter`, `DockedPanel`, `EditorLayout.Capture`, `EditorLayout.Restore` |
| Layouts saved by name, switched and deleted | Tear a tab out into a window, choose **Layout > Save layout as...** and name it, choose **Layout > Default layout**, then choose the saved name: the window comes back with its tab. The default layout is the arrangement the sample started with, so it also brings back a panel that you hid | [`SampleDockState` of the Avalonia head](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Avalonia/SampleDockState.cs), [`SampleDockState` of the WPF head](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleDockState.cs) | `DockingLayoutStore`, `DockingNamedLayout`, `EditorAvalonDockPresenter.RestorePanels`, `EditorDockPresenter.RestorePanels` |
| A preview tab: a file opened by a click in the explorer or by a jump, which the next preview replaces until the file is edited, pinned, opened with a double click or kept open | Click `README.md` in the explorer, then click `util.lua`: the first tab is replaced, and both tabs are in italics while they are previews; double-click a file, type in a preview tab, or choose **File > Keep tab open** to keep it | [`Workbench/SampleTabs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabs.cs) | `EditorLayout.Open` with `isPreview`, `EditorLayout.KeepOpen`, `EditorTab.IsPreview` |
| Pinned tabs that stay first and survive the close rules, the order the tabs were shown in for Ctrl+Tab and for the tab a close gives the group to, and the close rules: close, close others, close to the right, close saved, close all, with the question about unsaved text asked once for the last tab of a document | Right-click a tab and choose **Pin tab**, open several files, then choose **Close other tabs**; press Ctrl+Tab to go back to the tab shown before and Ctrl+Shift+Tab for the one shown least recently; change a file and choose **Close all tabs**, then answer the question | [`Workbench/SampleTabs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabs.cs), [`Workbench/SampleDocumentPersister`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleDocumentPersister.cs) | `EditorLayout`, `EditorGroup`, `EditorTab`, `EditorTabCloser`, `EditorTabCloseDecision` |
| An untitled document: a tab with no file that splits like any other, takes the file of a save or a save as, and asks about its unsaved text on close | Choose **File > New file** (Ctrl+N), type, split the tab, then choose **File > Save as** and name the file: both tabs take its name; or close the changed tab and answer the question | [`Workbench/SampleTabs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabs.cs), [`Workbench/SampleDocumentPersister`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleDocumentPersister.cs) | `IDocumentStore.CreateUntitled`, `DocumentViewCoordinator.AttachViewAsync`, `SaveAsAsync` |
| One language-server copy of a document however many tabs show it | Start the Lua server, split a Lua tab, close the first tab, then type an error in the other; its diagnostic still updates | [`Workbench/SampleServerSet`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleServerSet.cs), [`Documents/SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs) | `DocumentSynchronizer` |
| A save that the language server hears of | Start the Lua server, open a second Lua file that calls a global the first one defines, rename the global in the first file, then choose **File > Save**; the server diagnoses the second file a few seconds later, and a change without a save does not make it | [`Documents/SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs) | `DocumentSynchronizer`, `IDocumentSynchronizationTarget.MarkDocumentSaved` |
| A Markdown preview as a read-only view of the document | Open `README.md` and choose **View > Open preview** | [`Documents/MarkdownPreviewView`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/MarkdownPreviewView.cs) | `IDocumentView`, `MarkdownRenderer` |
| Two texts and their difference, side by side or inline, with the changed lines and words tinted, a gutter icon to revert or stage each change, and the two editors scrolling together | Edit a tab and choose **File > Compare with saved**; or right-click one file in the explorer, choose **Select for compare**, right-click another and choose **Compare with selected** | [`SampleDiffWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleDiffWindow.cs) | `DiffPanel`, `LineDiffer.Compare` |
| A proposed change that the user reviews hunk by hunk: the selected file's text is the proposal for the active file, shown against the file as it is, where the stage icon accepts a hunk into the file as one undo step and the revert icon rejects it, with accept all, reject all and undo accepted; a change to the file during the review is diffed again; an agent proposes the same way through `editor.proposeChange`, whose old text must occur once in the file and which returns once the review closes | Open a tab, right-click another file in the explorer and choose **Review as change to the active file**; accept one hunk, reject another and edit the active file while the review is open | [`Workbench/SampleReviews`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleReviews.cs), [`SampleReviewWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleReviewWindow.cs) | `ChangeReviewSession`, `ChangeReviewPanel`, `DiffPanel.HunkActionRequested` |
| One undo that takes back a rename across files: a run of the rename command is one step of every file it changed, Ctrl+Z restores every tab and file, **Edit > Undo** is titled with the step, and an undo refuses, and names the file, while typing sits above the step, where **Edit > Undo in this file only** cuts the step and **Edit > Discard the covered step** drops it | Open `sample.lua` and `lib/util.lua`, rename `shout` with **Edit > Rename symbol...**, then press Ctrl+Z in either tab or choose **Edit > Undo**; type in `sample.lua` after the rename and press Ctrl+Z in `lib/util.lua` | [`Documents/SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs), [`Workbench/SampleTabs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabs.cs) | `DocumentHistoryTracker`, `EditorUndoRecorder`, `WorkspaceEditApplierOptions.Histories`, `UndoCommandSet`, `CommandRunnerOptions.BeginUndoGroup` |
| Unsaved typing that survives a crash, and files saved without a question: the sample keeps a draft of each changed document in the application data of the user and offers it back as unsaved text at the next start unless the file changed since; `autosaveOnFocusLoss` and `autosaveSeconds` in the settings save the files when the window loses the focus or after a pause | Type in a tab and end the process, then start the sample on the same folder: the status line reports the restored text; set `"autosaveOnFocusLoss": true` in the settings, type, and switch to another window | [`Documents/SampleDrafts`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDrafts.cs), [`Documents/SampleAutosave`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleAutosave.cs) | `DocumentDraftStore`, `DocumentDraftSynchronizer`, `DocumentDraftRestorer`, `DocumentAutosaver` |
| A write of another program to the file of an open document that has no unsaved changes, reviewed inline: the editor shows the new text at once, the added lines are tinted, the removed lines stand above them as a read-only block, and the gutter offers an icon to keep and an icon to undo each hunk as one undo step that leaves the file unsaved; a second write while the review is open is diffed again, and the palette commands **Keep changes made outside** and **Undo changes made outside** settle every hunk | Open a tab, then change and save its file in another program; undo one hunk, and save the tab to write the earlier lines back | [`Workbench/SampleReviews`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleReviews.cs), [`Workbench/SampleOutsideReview`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleOutsideReview.cs), [`Documents/SampleDocuments`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleDocuments.cs) | `DocumentViewReloadHooksFactory`, `ChangeReviewSession.StartAppliedAsync`, `InlineReviewPresenter` |
| A three-way merge: the incoming and current sides above, the base on request, and an editable result below, with accept current, incoming, both or ignore for each conflict, and the unresolved conflicts counted | Right-click `merge/base.txt` in the explorer and choose **Merge: pick as base**, pick `merge/current.txt` as current and `merge/incoming.txt` as incoming the same way, then choose **Merge the picked files**; use **Next conflict**, the accept buttons or the gutter icons, and **Save merged copy** once none is left | [`SampleMergeWindow`](https://github.com/Nickelony/Toolkit/blob/main/samples/Nickelony.Samples.Wpf/SampleMergeWindow.cs) | `MergePanel`, `MergeSession`, `ThreeWayMerger.Merge` |
| An explorer whose renames and deletes move the open tabs, and that refuses to delete a file with unsaved text | Right-click the explorer, or press F2 or Delete on an entry; type in a tab and delete its file without saving | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs), [`Workbench/SampleExplorerHooks`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorerHooks.cs) | `FileTreeSource`, `FileOperationService`, `DocumentWritableFileTreeFileSystem`, `DocumentFileOperationParticipant`, `DocumentFileOperationHooks` |
| Creating `notes/deep/todo.txt` in one step, and undoing it; **Edit > Undo** and **Edit > Redo** act on the explorer while it has the keyboard focus, and on the document of the focused editor otherwise | Right-click the explorer, choose **New file**, type the path, press Enter; then press Ctrl+Z in the explorer, or choose **Edit > Undo** while the explorer has the focus | [`Workbench/SampleEntries`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEntries.cs) | `FileOperationService.CreateAsync`, `UndoHistory` |
| Deleting an entry into the trash, and bringing it back | Select an entry, press Delete and confirm, then press Ctrl+Z in the explorer | [`Workbench/SampleExplorerTrash`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorerTrash.cs) | `FileOperationService.DeleteAsync`, `IFileTrash` |
| Nesting a generated file under its source, and a rename that takes it along | Create `Counter.razor` and `Counter.razor.cs` in the explorer: the second is a child row of the first, and `lib/util.test.lua` nests under `lib/util.lua` by a rule of the sample. Select `Counter.razor`, press F2 and rename it `Clicker.razor`: both files are renamed, and Ctrl+Z in the explorer puts both back | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs) | `FileTreeSourceOptions.Nesting`, `FileNestingPolicy`, `FileNestingRule`, `FileOperationService` |
| Filtering the rows of the explorer by typed text, which keeps the entries that match and the folders above them, also in folders that no row has opened | Press Ctrl+F in the explorer, or right-click and choose **Filter the rows**, and type part of a name such as `util`; the folders that hold a match open as their rows load; press Escape to show every row again | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs) | `ITreeListController.SetFilterText`, `TreeListKeyKind.Filter`, `ITreeListFilterSource`, `FileTreeSource.FindMatchesAsync` |
| Matching the filter of the explorer by the characters of the text in order, with the matched characters in bold | Choose **View > Fuzzy filter of the explorer**, press Ctrl+F in the explorer and type `rdm`: `README.md` stays, with its R, D and M in bold | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs) | `TreeListFilterMode`, `ITreeListController.SetFilterMode`, `TreeListRow.MatchRanges`, `TreeListFilterMatcher` |
| Showing the files that the sample does not own, and the hidden entries, dimmed in the explorer, where they stay out otherwise, and keeping the open folders and the selection | Create `notes.log` beside `README.md` with another program, open `lib`, select a file, and choose **View > Show all files**: `notes.log` and the hidden folders show muted, and `lib` stays open | [`Workbench/SampleFileVisibility`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleFileVisibility.cs) | `FileTreeEntryFilter`, `FileTreeSourceOptions.EntryFilter`, `FileQuickPickOptions.EntryFilter`, `TreeListDecoration` |
| Cut, copy and paste of entries with the keys and the menu, also with the file manager | Select an entry and press Ctrl+C, select a folder and press Ctrl+V; or Ctrl+X then Ctrl+V to move; or copy in the file manager and paste in the explorer | [`Workbench/SampleEntries`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEntries.cs), [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs) | `FileClipboardService`, `TreeListFileClipboard`, `TreeListController.ClipboardRequested` |
| A question before a drag moves entries, with a button that moves and stops asking | Drag an entry onto a folder and choose **Move, do not ask again**; drag again, and hold Control to see that a copy never asks | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs) | `FileTreePolicy.ConfirmMoveAsync`, `FileMoveRequest` |
| Moving files by drag and drop, copying with Control, and dropping files from or to the system | Drag an entry onto a folder; hold Control to copy; drop a file from the system file manager onto the explorer, or drag an entry out of it | [`Workbench/SampleExplorer`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleExplorer.cs), [`Workbench/SampleConflictResolver`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleConflictResolver.cs) | `FileTreePolicy`, `TreeListDragCoordinator`, `IFileConflictResolver`, `SingleAnswerConflictResolver` |
| Two lists of different item types that exchange items by drag and drop, and a list that reorders its own items | Open the **Asset bins** tab below the editor, drag models from the left list onto the slots on the right, and drag slots up and down within their list | [`Workbench/SampleAssetBins`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleAssetBins.cs) | `TreeListDragCoordinator`, `IDragSourcePolicy`, `IDropPolicy`, `DragHub`, `DropIndexOperations` |
| A trash folder in place of the recycle bin | Delete a file, then look in the folder beside the sample folder whose name ends in `.Trash` | [`Documents/TrashDocumentFileSystem`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/TrashDocumentFileSystem.cs) | `DocumentFileSystemDecorator` |
| Reloading a file that changed on disk | Change `sample.lua` in another editor | [`Documents/SampleFileReloader`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleFileReloader.cs) | `FileWatchSupervisor`, `FileReloadCoordinator`, `DocumentViewReloadHooksFactory` |

A split opens the same document in a new editor group, a preview opens beside its editor, and the groups are drawn from `EditorLayout`,
so an edit shows in every view of a document at once. The sample remembers the open tabs and the pinned ones. The sample heads also remember their groups, their floating windows and their panels in `dock-layout.json` of the state folder; a file that holds another version or damaged text starts the default layout and is replaced at the next save.

The Lua and Roslyn profiles list the `file` scheme only, so a language server hears of an untitled document when a save
as gives it a file, and not before.

### Editing and the workbench

| Feature | Try it in the window | Source | Library entry point |
| --- | --- | --- | --- |
| Auto-closing, indentation, line and block comments, comment continuation, trimming | Type `(`, press Enter after `then` or after a `--` comment, type `'` in a comment, or choose **Edit > Toggle line comment** or **Toggle block comment** | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `AutoClosingSession`, `AutoClosingScopeProbe`, `PolicyIndentationStrategy`, `CommentContinuationPolicy`, `LineCommentService`, `BlockCommentService` |
| Line commands: duplicate, move, join, delete and start lines, delete to the end of a line, sort, reverse, deduplicate and trim lines, convert text to title, camel, snake or kebab case, toggle case, and swap two characters or two words, with a collapsed fold counted as one line | Press Alt+Up or Alt+Down, Shift+Alt+Up or Shift+Alt+Down, Ctrl+J or Ctrl+Shift+K, Ctrl+Enter or Ctrl+Shift+Enter, Ctrl+Shift+Delete or Ctrl+Shift+U, or choose the commands in **Edit** and **Transform** | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `CodeEditorLineEditingExtensions`, `LineEditPlanner` |
| A pasted block of lines that moves to the indentation of the place it was pasted at | Copy two indented lines of a script, put the caret after the indentation of an empty line and press Ctrl+V; choose **Edit > Re-indent pasted text** to turn it off | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `PasteReindentSession`, `PasteReindentPlanner` |
| The font size changed with Ctrl and the mouse wheel, and by key | Hold Ctrl and turn the wheel over an editor, or press Ctrl+=, Ctrl+- and Ctrl+0 | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `WheelZoomSession`, `WheelZoomAccumulator` |
| The caret moved to the partner of the bracket it touches | Put the caret next to a bracket of `sample.lua` and press Ctrl+Shift+\ | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `CodeEditorBracketExtensions`, `BracketOperations` |
| The pass before a save: the final newline, the trim of trailing whitespace except on the caret line, and the line terminators, from the `.editorconfig` of the file where it sets them | Put an `.editorconfig` with `insert_final_newline = true` and `end_of_line = crlf` in the folder, type trailing spaces, and press Ctrl+S | [`Editing/SampleSavePass`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleSavePass.cs) | `CodeEditorFormattingExtensions`, `SavePassPlanner`, `EditorConfigReader` |
| Bracket pair colors by nesting depth, unmatched brackets in the error color, and the bracket pair at the caret highlighted | Open `sample.lua` and read the colors of nested parentheses and braces, then move the caret next to a bracket | [`Editing/SampleBracketPairs`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleBracketPairs.cs) | `BracketPairColorizer`, `BracketOperations` |
| The indentation a file shows, set from the status bar, and its conversion to spaces or tabs, which leaves the text of a multi-line string as it is | Compare `sample.lua` (four spaces) with `settings.json` (two) in the status bar, rest the pointer on the indentation for its source, click it, or choose **Edit > Convert indentation to tabs** | [`Editing/SampleEditingFeatures`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleEditingFeatures.cs) | `CodeEditorIndentationExtensions`, `IndentationDetector`, `IndentationConversionPlanner`, `IndentationConversionOptions` |
| The encoding and the line terminators of a file, in the status bar: reopen or save with another encoding, convert to LF or CRLF | Open a file that is not UTF-8, click the encoding in the status bar and choose **Reopen with encoding**, then **Save with encoding**; click the line terminators to convert them, and undo the conversion; in a one-line text the choice sets the terminator of the first new line | [`Workbench/SampleDocumentFormat`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleDocumentFormat.cs), [`Documents/SampleEncodings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Documents/SampleEncodings.cs) | `DocumentReloadRequest.Encoding`, `DocumentViewCoordinator.ReplaceAsync`, `TextFileFormat`, `CodeEditorLineTerminatorExtensions` |
| Bookmarks and change markers | Choose **Edit > Toggle bookmark**, or edit a line; rest the pointer on a row of the bookmark margin to preview the flag there | [`Editing/SampleLineStatus`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleLineStatus.cs) | `BookmarkMargin`, `ChangeMarkerMargin` |
| Indentation guides at each level of the leading whitespace, with the guide of the caret's scope marked | Open a script and read the dim vertical lines left of the indented blocks, then move the caret into a block and read the brighter one | [`Editing/SampleIndentationGuides`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleIndentationGuides.cs) | `IndentationGuideRenderer` |
| Invisible characters, no-break spaces and bidirectional controls drawn as boxes with their short name, and a hover that names the code point | Open `marks.txt` and rest the pointer on a box | [`Editing/SampleCharacterMarks`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleCharacterMarks.cs) | `CharacterMarkRenderer` |
| Bookmarks and open tabs kept in one hidden state folder instead of a file beside each document, which the explorer, the file list, the search and the file watching leave out; a rename in the explorer carries the bookmarks of the file, or of each file in the folder, along, and a delete clears them | Toggle a bookmark, open a few tabs and close the window, then start the sample on the same folder: the tabs and the bookmarks come back; rename `lib/util.lua` in the explorer and open it again | [`Workbench/SampleTabsPersister`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleTabsPersister.cs), [`Workbench/SampleEntries`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEntries.cs) | `WorkspaceStateStore`, `BookmarkWorkspaceStore`, `IBookmarkStore.TryRename`, `IBookmarkStore.TryRenameFolder`, `IBookmarkStore.TryRemove`, `IBookmarkStore.TryRemoveFolder` |
| A find bar over each editor with the match highlights, a counter, replace, a list of scopes and a resizable width | Press Ctrl+F or Ctrl+H; turn on the regular expression with Alt+R and search `(a+)+c` over a long run of `a`, and the counter reads Searching... while the search continues off the UI thread, then Too slow at its cap | [`Editing/SampleSearch`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleSearch.cs) | `FindBar`, `FindController`, `FindMatchRenderer` |
| Find and replace in the files of the open folder, with the matches grouped by file in a list | Choose **Search > Find in files** or **Search > Replace in files**, then click a row of the **Search results** tab | [`Workbench/SampleFindAndReplace`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleFindAndReplace.cs) | `FileSearchOperations`, `FileSearchQuery` |
| The warnings and errors that the libraries log, such as a language server rejecting a request or a file watcher that stops | Read the **Output** tab | [`Workbench/SampleOutputLogger`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleOutputLogger.cs) | `ILogger` |
| Links in the text of the **Output** tab: a compiler message, a stack frame, a path and a web address | Choose **Run > Run command** and double-click a web address of the output, which the status line shows; set `runCommand` in `settings.json` to a command that prints `lib/util.lua:2:3: error`, such as `cmd /c echo lib/util.lua:2:3: error` on Windows, run it and double-click the file name to open `util.lua` at that line and column | [`Workbench/SampleOutputLinks`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleOutputLinks.cs) | `OutputLinkScanner`, `OutputLinkScannerOptions`, `OutputFileTarget`, `OutputWebTarget` |
| An overview ruler beside each editor with marks for diagnostics, find matches, changes and bookmarks, and a code minimap colored from the TextMate tokens; a click or a drag scrolls the editor | Open a long file and read the strip at the right edge, then click or drag in it | [`Editing/SampleOverview`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Editing/SampleOverview.cs) | `OverviewRuler`, `MinimapSurface`, `ILineColorSource` |
| TextMate and regular-expression highlighting, recolored in place on a theme switch | Open each tab | [`Highlighting`](https://github.com/Nickelony/Toolkit/tree/main/shared/Samples/Highlighting) | `TextMateHighlightingSession`, `RegexHighlightingDefinition` |
| Themes from an `ArgbColor` palette, which the window chrome follows | Choose **View > Toggle theme** | [`Themes/SampleThemes`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Themes/SampleThemes.cs) | `ThemeCatalog`, `TextMateTokenTheme`, `MarkdownRenderTheme` |
| Themes imported from the color theme files of Visual Studio Code: the editor colors, the TextMate rules and the semantic token styles, with an `include` of a base file, applied to every editor | Choose **View > Import Visual Studio Code theme**, which writes a night theme and a day theme into the `themes` folder of the open folder and switches to the night theme, then **View > Toggle theme** to step through every theme; edit a file and import again | [`Themes/SampleThemeFiles`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Themes/SampleThemeFiles.cs) | `ColorThemeReader`, `ColorTheme`, `SemanticTokenStyleSet`, `ThemeSemanticTokenStyleResolver`, `EditorThemeColorApplier` |
| A modern editor look over the engine's own: the library gives a comfortable line height, a soft selection that keeps the syntax colors, a faint current line with a stronger line number, thin scroll bars that float over the text and fold chevrons that fade in and out over the whole gutter, and the sample adds a two-pixel caret that glides and fades, wheel scrolling that eases and marks on the other occurrences of the selection, where the fade and the two glides jump while the system has animation effects off | Choose **View > Toggle modern editor look** to turn off the line height, the gutter, the caret, the wheel scrolling and the marks, and compare them with what the engine draws by itself; open `README.md` and move the pointer over the gutter to see the chevrons fade | [`Look/SampleEditorLook`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Look/SampleEditorLook.cs) | `EditorSurface.ApplyStyle`, `EditorSurface.LineHeightRatioProperty`, `EditorGutter.Apply`, `FoldingChevronMargin.ExpandedChevrons`, `MotionPreference.AreAnimationsEnabled`, `TextEditorOptions.HighlightCurrentLine`, `TextView.InsertLayer` |
| Running an external command | Choose **Run > Run command** | [`Processes/SampleProcessRunner`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Processes/SampleProcessRunner.cs) | `ProcessRunner` |
| Tasks and problem matchers: a compiler-like tool whose output becomes problems that the **Problems** tab groups by task and file, a run that replaces the problems of the run before it, and a watch task that replaces them on each pass | Choose **Run > Check the Lua files**, read the `prnt` error and the `TODO` warning of `sample.lua`, and click a row to open the file at the problem; fix the `prnt` call, run the task again and the row goes; choose **Run > Lint the Lua files** for a tool that prints a file name once and an indented line for each of its problems; choose **Run > Start the watch task**, then add `FIXME` to a Lua file and save it, and the row appears without another run | [`Tasks/SampleTasks`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Tasks/SampleTasks.cs) | `TaskRunner`, `TaskDefinition`, `ProblemMatcher`, `ProblemPattern`, `BackgroundPatternPair`, `ProblemTrackerTaskExtensions.SetTaskProblems` |
| Progress on the taskbar button of the window, from the operations that the command runner tracks, on Windows | Choose **Run > Show progress** and watch the taskbar button of the window fill; choose **Run > Check the Lua files** for the indeterminate bar | [`Workbench/SampleCommands`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleCommands.cs) | `TaskbarProgressHandle`, `TaskbarProgressSynchronizer`, `CommandRunnerOptions.OperationTracker`, `OperationTracker` |
| Key bindings: an editor tier and a window tier, overrides in a JSON file that stays as written while the service rejects it, display text, a recorded shortcut, a shortcut bound to the place of a key | Choose **View > Key bindings**, select a command and press a shortcut; tick **Bind to the key position** first to bind the place of the key, which the list marks and the menus show as the key that your layout has there (Go back and Go forward bind the places of the bracket keys this way); write `{"version": 99, "commands": []}` into `keybindings.json` and restart, and the status line says why the file is not used while the window declines to change a shortcut | [`Keys/SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs) | `KeyBindingService`, `KeyBindingDispatcherChain`, `ToKeyPress`, `KeyStrokeKind`, `KeyLayoutSource`, `DeferredKeyLayoutSource`, `KeyRepeatGate` (Avalonia head) |
| A command palette: the command catalog as a quick pick with the word matching of the VS Code palette, titles, categories, shortcuts, the commands that do not apply dimmed, and the commands last run listed first | Press Ctrl+Shift+P or F1, or choose **View > Command palette**; type `fd` or `format doc`, move with the arrows, press Enter, or Esc to close; delete the `>` and type `?` to list the modes | [`QuickPick/SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs), [`JsonQuickPickRecentStore`](https://github.com/Nickelony/Toolkit/blob/main/src/Toolkit/Settings/Nickelony.Toolkit.Settings.QuickPick/JsonQuickPickRecentStore.cs) | `QuickPickController`, `QuickPickPresenter`, `CommandQuickPickProvider`, `CommandCatalog`, `CommandRunner`, `IQuickPickRecentStore` |
| Quick open, the open editors and go to line: the files of the folder by a fuzzy path that leaves out what its `.gitignore` files name, with the open documents and the recently opened files first, including the files whose tab was closed, the tabs, and a line with a preview | Press Ctrl+P and type `lib/ut`, or the start of a file name; type `edt ` for the tabs; press Ctrl+G and type `5` or `5:3`, then Esc to put the caret back; type `util.lua:6:10` to open a file at a position, or press Ctrl+Enter on a file to open it in the group beside the active one; create a file in another program while the list is open | [`QuickPick/SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs) | `FileQuickPickProvider`, `OpenEditorsQuickPickProvider`, `GoToLineQuickPickProvider`, `TextEditorAdapter` |
| Symbols in the quick pick: the symbols of the active file, grouped by kind, and the symbols of the workspace from the running language servers | Press Ctrl+Shift+O and type `greet`, move through the list and press Esc to put the caret back, then type `:` after the `@` to group by kind; choose **Language > Start the Lua language server** or **Start the Roslyn language server**, press Ctrl+T and type a name to search the whole folder (the first search starts a server that is not running and waits for it, so type the name again if the list stays empty; the Roslyn server streams its symbols, so a folder with many of them fills the list while the search still runs); type `?` to list every mode | [`QuickPick/SampleQuickPick`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/QuickPick/SampleQuickPick.cs) | `DocumentSymbolQuickPickProvider`, `WorkspaceSymbolQuickPickProvider`, `IWorkspaceSymbolProvider` |
| A chat transcript whose answer streams: Markdown that grows chunk by chunk, a code block with copy, insert and propose buttons, a tool call that waits for approval, and a stop button | Choose **Run > Stream a scripted answer**, read the **Chat** tab, approve or deny the tool call, press **Insert at caret** or **Propose as change** under the code block, and scroll up while it streams to stop the view from following | [`Workbench/SampleChat`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleChat.cs) | `ChatTranscript`, `ChatTranscriptView`, `StreamedMarkdown` |
| Commands that a key, a menu item and the palette all run through one runner, with the log of every run in the **Output** tab; a command that opens a window is `Interactive`, a command with an argument (`file.open`, `edit.renameTo`) is run by a window or a preset, and a run that cannot proceed says why | Choose **File > Open settings**, press Ctrl+K then Ctrl+T, or run **Toggle theme** from the palette, and read the **Output** tab; choose **File > Close tab** until no tab is open, then **Edit > Trim trailing whitespace** | [`Workbench/SampleCommands`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleCommands.cs), [`Workbench/SampleCommand`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleCommand.cs) | `CommandCatalog`, `CommandDescriptor`, `CommandRunner`, `CommandRunnerOptions`, `CommandKind`, `CommandUnavailableException` |
| The details of a command: the context menu of an editor built from command ids, a menu bar that macOS draws itself, a title that follows the caret, search aliases, a command id that changed, and a command that runs once at a time | Right-click an editor or press the menu key and read the clipboard and language commands; open **Edit** with the caret on a bookmarked line (**Remove bookmark**) and on another (**Add bookmark**); type `mark line` in the command palette; choose **Run > Run command** twice and read the status line; the key bindings window lists **Go to definition** under its current id, and a `keybindings.json` that still names `navigate.definition` rebinds it; on macOS the Avalonia head hands its menus to the platform menu bar | [`Workbench/SampleCommands`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleCommands.cs), [`Keys/SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs) | `CommandSurfaceEmitter.CreateContextMenu`, `NativeMenuEmitter.Attach`, `CommandDescriptor.WithContextTitle`, `WithSearchAliases`, `WithFormerIds`, `WithSingleRun`, `KeyBindingDescriptor.FormerCommandIds` |
| Gestures bound like keys: a press of the middle mouse button and the double tap of Shift | Tap Shift twice without typing to open the command palette, or put the pointer on a name in a Lua script and press the middle button to go to its definition; **View > Key bindings** lists both beside the other shortcuts of those commands, and `keybindings.json` may bind a gesture by the names `MouseMiddle` and `ShiftDoubleTap` | [`Keys/SampleKeyBindings`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Keys/SampleKeyBindings.cs) | `KeyCode.MouseMiddle`, `KeyCode.ShiftDoubleTap`, `ModifierDoubleTapDetector`, `HandleMouseDown` (WPF head), `HandlePointerPressed` (Avalonia head) |
| Query commands that let a caller with no screen read the state: the text of a document and its selection as JSON, each bounded and each naming its coordinates; `editor.getContext` answers what the user sees across the open documents, `editor.getDiagnostics` and `editor.getWorkspaceDiagnostics` answer the problems of a document, open or not, with the version of the text they describe, `editor.getDocumentSymbols` and `editor.searchWorkspaceSymbols` answer where things are declared, and `editor.openDocument`, `editor.goTo`, `editor.select` and `editor.revealLine` move the editor | Run `document.read`, `selection.read` and `editor.getDiagnostics` through the command runner, as the tests of the sample do; the palette hides them because it shows no answer | [`Workbench/SampleQueries`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleQueries.cs), [`Workbench/SampleEditorContext`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEditorContext.cs) | `CommandKind.Query`, `CommandDescriptor.ParameterSchema`, `CommandRunResult`, `EditorCommandFactory`, `EditorCommandHooks` |
| Commands that take their document as an argument and answer what they did, so a caller edits, finds and navigates in a file that is not the active one and reads the result: replacing, formatting, finding, going to a definition, closing and saving | Connect an agent as the next section shows, or run them through the command runner | [`Workbench/SampleEdits`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleEdits.cs), [`Workbench/SampleFindAndReplace`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleFindAndReplace.cs), [`Workbench/SampleNavigation`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SampleNavigation.cs) | `CommandRunRequest`, `CommandUnavailableException`, `CommandMcpServer`, `CommandMcpRelay` |
| The rows of the outline, problems, references and search results lists | The lists of the window | [`Workbench/SamplePanels`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/Workbench/SamplePanels.cs) | `NavigationLocation` |
| The Lua and Roslyn language server providers | See the next section | [`LanguageServers`](https://github.com/Nickelony/Toolkit/tree/main/shared/Samples/LanguageServers) | `LanguageServerFeatureProvider` |

A command of the window tier, such as **File > Save** or **View > Split editor**, runs wherever the focus is; a
command of the editor tier runs only while an editor has the focus.

## Connecting an agent

An MCP-capable agent can drive a running sample. Choose **Run > Start the agent bridge**, or set
`NICKELONY_SAMPLE_AGENT_BRIDGE` to any value to start it with the window, then give the agent the sample's own
executable as a server. The agent starts a second copy with `--mcp-relay`, which connects to the running window:

```json
{ "mcpServers": { "sample": { "command": "C:\\path\\to\\Nickelony.Samples.Wpf.exe", "args": ["--mcp-relay"] } } }
```

**Run > Show the agent setup** writes the command line or the configuration entry of each common agent for the running
bridge to the Output tab, so the entry above is not typed by hand.

One window serves the bridge at a time, and a second one says so in the status line. The agent reads and edits through
the commands of the window that `SampleAgentBridge.IsExposedToAgents` allows, which are all of them except the commands
of the bridge and **Run > Run command**, because that command starts the program named in the settings, and an agent can
edit the settings.

The window asks you before an agent runs a command for the first time in a session, and shows the name the
agent's client gave itself as the client's own claim.

Denying answers the agent `Refused`, and the bridge asks no more about that command for a short while.
Leaving the question unanswered for the bridge's wait answers `Refused` too, and the next call for that
command asks again. The approval of **Run editor command** covers only a fixed list of editing commands, such
as format and comment, which you can undo, and the window refuses an id like **File > Revert** or **Close
tab** inside that command.

Each command an agent can reach has a description that says what it does and when to prefer it, and `edit.replaceText`
calls itself the safe way to edit. A command that finds, changes or moves answers with data, such as the matches of
`find.inFiles` or the document after `edit.format`, and a command that cannot do its work ends as unavailable with the
reason, so the status line is never the only place a failure shows. Each run shows in the **Output** tab, so you can
watch what the agent does. The
[agent bridge](https://github.com/Nickelony/Toolkit/blob/main/docs/CommandsAgentBridgeGuide.md#the-agent-bridge) describes the
bridge.

## Message boxes

**View > Message box in a window** and **View > Message box as an overlay** show one lookless message box in
its two presentations, and **View > Toggle theme** restyles it between Light and Dark.

**View > Message box with a prompt** asks for the name of a file in a window, and refuses a name that no file
can have with a message below the field. **View > Message box with a form in an overlay** holds a sign-in form
of two fields of the host and accepts it once both are filled in; the status line reports each answer.

The Avalonia head selects the `HighContrast` variant while the platform asks for high contrast, and
`NICKELONY_SAMPLE_HIGH_CONTRAST` selects it without the platform asking. The WPF head merges the Dark
dictionary of the package for the dark theme and merges none under high contrast, where WPF loads the Classic
dictionary by itself.

## The color picker

**View > Color picker...** opens a window that shows the lookless color picker three ways: a swatch button
whose popup holds the compact picker, a popup anchored to the swatch of a rectangle, which **Open at the
swatch** opens, and an inline expanded picker with an intensity up to 2. A line below the buttons reports each
live, committed and canceled color. The Tab key reaches the button, Enter opens the popup with the focus in
the hex field, Enter in a field commits, Escape restores, and a click outside the popup commits.

**View > Toggle theme** restyles an open picker between Light and Dark, and `NICKELONY_SAMPLE_HIGH_CONTRAST`
shows the high-contrast look: the Avalonia head selects the `HighContrast` variant, and the WPF head merges
the Classic dictionary, which reads the system colors in force.

## The numeric field

**View > Numeric field...** opens a window with six lookless `NumericUpDown` fields in the WPF head: a count, an opacity
in steps of 0.05, an angle that wraps from 359 to 0, a price written in German, a field whose wheel steps it without the focus, and a
disabled one. A line below the fields reports each change with its old and new value, and each scrub.

A press on a field that is not focused and a drag scrubs its value, and the cursor wraps at the edge of the field. Shift
scrubs by the large step and Ctrl by a tenth of the step. Tab reaches each field, Up and Down step, PageUp and PageDown
take the large step, Enter commits a typed number and Escape puts it back.

**View > Toggle theme** restyles an open window between Light and Dark, and `NICKELONY_SAMPLE_HIGH_CONTRAST` merges the
Classic dictionary, which reads the system colors in force. The Avalonia head has no such window, because Avalonia ships
a numeric up-down of its own.

## The quick pick theme

The command palette and the quick open popup are one lookless `QuickPickBox`, and **View > Toggle theme** restyles an open
window between Light and Dark without a render: the Avalonia head changes `RequestedThemeVariant`, and the WPF head merges
the Dark dictionary of the package. `NICKELONY_SAMPLE_HIGH_CONTRAST` shows the `HighContrast` variant in the Avalonia head, and
the WPF head follows the system colors while Windows runs a high-contrast theme.

## The tree list theme

The explorer and the two asset lists are lookless `TreeListView` controls, and **View > Toggle theme**
restyles their rows, boxes and frame between Light and Dark through the keys of the package.

The Avalonia head selects the `HighContrast` variant by the rule above. The WPF head merges the Dark
dictionary of the package for the dark theme, and `NICKELONY_SAMPLE_HIGH_CONTRAST` merges the Classic
dictionary, which reads the system colors in force, so the keys show without switching Windows into high
contrast.

The drop line, the drop highlight, the text beside the pointer and the drag preview are the lookless controls
of the drag and drop package. They follow the same rules: the Avalonia head includes the theme of
`Nickelony.Toolkit.DragAndDrop.Avalonia` once and selects the variant with the list, and the WPF head merges
the Dark or the Classic dictionary of `Nickelony.Toolkit.DragAndDrop.Wpf`. The preview window reads its keys
from the explorer when a drag starts, so a switch reaches the next drag.

## The dock theme

In the WPF head, **View > Toggle theme** merges the Dark dictionary of
`Nickelony.Toolkit.Docking.AvalonDock.Wpf` for the tab strip and the tabs of the editor area,
and sets the theme of the AvalonDock manager, `Vs2013DarkTheme` for Dark and `Vs2013LightTheme` for Light, so
the title bars of the panels and the drop overlays follow. `NICKELONY_SAMPLE_HIGH_CONTRAST` merges the Classic
dictionary.

## The panel theme

The diff window, the merge window, the review window and the **Chat** tab are lookless controls: `DiffPanel`,
`MergePanel`, `ChangeReviewPanel` and `ChatTranscriptView` take their tints, frames and message colors from
keys. **View > Toggle theme** restyles every window that is open between Light and Dark with no render of a
block or a diff.

The Avalonia head includes the theme of `Nickelony.CodeKit.Documents.Views.Avalonia` once beside the editor,
Markdown and chat themes, and it selects the variant with the rule of the message boxes. The WPF head merges the
Dark dictionary of each of those packages for the dark theme, and `NICKELONY_SAMPLE_HIGH_CONTRAST` merges the
Classic dictionary, which reads the system colors in force.

## Drag and drop lists

The **Asset bins** tab shows two tree lists and two plain list boxes under one drag hub, the **Build steps** tab shows a
list that a policy of the host guards, and the **Nested lists** tab shows a `TreeView` of groups beside a list. The list boxes take the two attached properties of `DragAndDropBehavior` and no list code:

- **The shelf reorders by drag,** takes models of the reference list and the spare list, and takes files that the file
  manager drops, each as a model, through a small policy over `DragPayload.FilePaths`.
- **The spare list trades models with the shelf** by move, and by copy while the Control key is held. A model of either
  list copies into the slots by drop, and a model of the reference list copies onto the shelf, so a drag between a tree list
  and a list box works in both directions.
- **The tree view of groups takes a node before, after or inside another,** expands a collapsed group under a resting pointer,
  refuses a drop into the subtree of the dragged group, and trades models with the inbox list beside it.
- **The build steps stay in their phase.** The policy of the list refuses a drop beside a step of another phase and shows
  why beside the pointer, and Alt+Up and Alt+Down move the selected steps through the same policy.

The [drag and drop guide](https://github.com/Nickelony/Toolkit/blob/main/docs/DragAndDropGuide.md) owns the behavior and the
policies.

## Language servers

The in-process providers answer the Lua files until a language server takes over, and the C# and Visual Basic
files get the providers of the library that need no server until Roslyn starts. A language is answered by its server or
by those providers, never by both. The status line names what answers each language:

- **Language > Start the Lua language server** picks a LuaLS `.zip` archive or a `lua-language-server`
  executable, and the Lua tabs switch to the server. **Language > Use the in-process Lua providers** switches back.
- **Language > Start the Roslyn language server** picks `Microsoft.CodeAnalysis.LanguageServer.exe`, and the
  picker starts at the one the C# extension of Visual Studio Code installs. That build carries C# only, so the
  Visual Basic file needs a build that carries Visual Basic, and one server process then answers both languages.
- `NICKELONY_SAMPLE_LUA_SERVER` names a Lua archive or executable to start with. Without it, the sample reads
  `NICKELONY_LUA_LANGUAGE_SERVER_ARCHIVE`, the variable of the Lua integration tests, so one setting serves both.
- `NICKELONY_SAMPLE_ROSLYN_SERVER` names a Roslyn server to start with.
- `NICKELONY_SAMPLE_SERVER_TRACE` is `messages` or `verbose` to start the servers with that trace level; the
  Output tab then shows their trace messages.
- `NICKELONY_SAMPLE_TOKEN_DELAY_MS` is a number of milliseconds that the in-process Lua source takes to answer
  for a text, which plays a slow language server: type in a Lua file and the function names color once the
  answer arrives, at the right place however much was typed meanwhile.

- The tokens of a running language server follow the typing the same way, because the sample records the
  version of the editor's change tracker beside each text version that the server receives.

An archive extracts once into the `Nickelony.Samples.LuaLS` folder of the user's local application data
folder, outside the workspace the server indexes. Each start restores a file of it that has gone missing, such
as one a cleanup of the user's data removed, because a server that lacks one script rejects every request that
needs it.

A server starts when its provider first receives a document or a request, and one that fails to start reports it in the
status line. The characters that open completion and signature help come from the server, so a `(` typed while it is
still starting opens no signature popup, and the next one does. The build and the tests never need a server.

A server also talks to the window besides its answers, through the `LanguageServerFeatureProviderHooks` that
[`SampleLanguageServers`](https://github.com/Nickelony/Toolkit/blob/main/shared/Samples/LanguageServers/SampleLanguageServers.cs)
passes to its provider:

- The status line shows a message of the server, and the progress of its work, such as Roslyn loading the projects.
- The Output tab shows the trace messages of the server, once `NICKELONY_SAMPLE_SERVER_TRACE` starts it with a level.
- A quick fix that the server offers without an edit, such as the missing `using` of a Roslyn project, is resolved
  when you choose it.
- A quick fix that is a command, such as LuaLS's **Remove all trailing spaces**, runs on the server, and the edit it
  asks for goes to the document store like a rename's edit.
- The sample refuses an edit that names a file outside its folder.
- An edit whose change annotation asks for confirmation opens a dialog that lists the labels of its changes and the
  number of files each touches, and **No** leaves every file as it is.
- The starter folder holds `Sample.csproj`, the project that lets Roslyn report compiler errors in `Sample.cs`.

## Tests

[`tests/Samples`](https://github.com/Nickelony/Toolkit/tree/main/tests/Samples) opens each head's main window
and drives the features through it. Both suites compile one shared test tree, so a feature has one test for each
sample head; the Avalonia suite runs headless, and the WPF suite needs a desktop session for the tests that show a window.
A project keeps only the tests of its own toolkit.
