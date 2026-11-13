# Ideas

This file lists possibilities for what the library could also implement, and commits to none of them. An idea
moves to [BACKLOG.md](BACKLOG.md), with an id, when a host needs it or a plan takes it. An idea that ships is
deleted here, because completed work appears in neither file.

An idea names the code it would build on, which is accurate when written and may drift, so read the code before
starting one. An editor named in an idea is one that has the feature today.

## Language servers and the protocol

### A language server over the editor contracts

A new package, `Nickelony.Lsp.Server`, would reference `Nickelony.Lsp.Protocol` and not
`Nickelony.Lsp.Client`. It could implement the same `Nickelony.CodeKit.LanguageFeatures` contracts that an
in-process provider does, so one provider serves a host's editor and Visual Studio Code. The protocol converters
were built for reading, so a server that writes the messages needs a test of the written JSON of each message
type first. Some writers produce shapes the specification does not allow: `HoverResponseJsonConverter` writes
several fragments as an array of `MarkupContent` and an empty hover as `{}` without `contents`. The server
capabilities that the client reads are internal to `Nickelony.Lsp.Client`, so the server package models the
initialize result that it writes.

### Roslyn project contexts for a multi-targeted file

A file of a project with several target frameworks belongs to one project for each target, and the Roslyn server
answers a request for it under the context that it picked. The server lists the contexts with the request
`textDocument/_vs_getProjectContexts`, and a client names the chosen one in the `_vs_projectContext` member of
the document identifier of every later request. The profile sends neither, so a host cannot show which target a
file is analyzed under or switch it. The list could go out through
`LanguageServerFeatureProvider.SendDocumentRequestAsync` with a typed wrapper in the Roslyn package. Carrying
the chosen context needs a seam in the provider, because `TextDocumentIdentifier` holds the URI only and the
pipeline builds the identifier of each request; a hook of the profile that adds members to the identifier would
be additive. Passenger lists and switches contexts.

### Razor files through the Roslyn server, with their HTML on an HTML server

The Roslyn server hosts Razor when it starts with Razor's extension, as the C# extension of Visual Studio Code
starts it. Razor then answers the C# and the components of a `.razor` or `.cshtml` file, and leaves the markup to
the client: it sends each open file's HTML with the C# blanked out (`razor/updateHtml`), so offsets stay the
file's own, and forwards its HTML questions (completion, completion resolve, hover and others) for the client to
answer. The Roslyn package does neither, so a host shows a Razor file with C# answers only. A version of it would
start the server with Razor's extension, send `razor/documentClosed` on close, and serve Razor's messages by
method name with a relay to a second server for the same file, such as `vscode-html-language-server`, which also
answers the CSS of a `<style>` and the JavaScript of a `<script>`. Passenger keeps each file's HTML as a virtual
document on an HTML server.

### Monikers and notebook document synchronization

`textDocument/moniker` and the `notebookDocument/*` synchronization are the parts of LSP 3.17 that no feature of
the library covers. Each takes the additive form of the other language features: a capability, a payload, a
provider contract and a client member. Add one when a host or an adopted server needs it.

## Editor comforts

### Highlight invisible and confusable characters

Nothing looks for characters that make source read differently from how it compiles: bidirectional control
characters (U+202A to U+202E and U+2066 to U+2069, the characters of the "Trojan Source" attack), zero-width and
other invisible characters (U+200B, U+200C, U+200D, U+2060, and U+FEFF inside a line), a no-break space where a
space was meant, and letters of another script that look like Latin ones. A scanner in `Nickelony.CodeKit.Editor`
would return the ranges of a text with their kind, as `CommentOperations.EnumerateComments` returns comment
spans, and a renderer per editor binding would draw a box or a replacement glyph over each range, with a hover
that names the code point. Options enable each kind on its own and can leave out comments or strings. Confusable
detection needs a table from letters to the Latin letters they imitate, which the package would carry as data
from the Unicode confusables list. Seen in Visual Studio Code, GitHub and Rider.

### List the TODO, FIXME and HACK comments of a workspace

The pieces exist and nothing joins them: `CommentOperations.EnumerateComments` finds the comment spans of a text
for a `CommentSyntax`, `FileSearchOperations` walks the files of a folder and reads the unsaved text of open
documents in place of the disk, and `ProblemTracker` groups entries by source, project and file with counts and
keeps them on their text through edits. A scanner takes a marker table (word, severity, and whether a colon or an
author is required) and a `CommentSyntax` per file extension, and reports a marker only inside a comment, so a
`TODO` in a string is no marker. A source feeds the entries to `ProblemTracker` under a `Source` of their own, so
the problems list shows or hides them as a group. An open document is scanned again when it changes, and a
closed file when the file watcher reports it. Seen in the Task List of Visual Studio, the TODO window of Rider
and the Todo Tree extension of Visual Studio Code.

### Jump to the previous and next change inside an editor

`DiffPanel.GoToNextChange` and `GoToPreviousChange` move the caret between hunks, and
`MergePanel.GoToNextConflict` between conflicts, but in a plain editor nothing moves between changes.
`UnsavedChangesTracker` marks the lines inserted or modified against a saved text for the `ChangeMarkerMargin`
and the overview ruler, and `BookmarkTracker` answers `GetNextBookmarkLine`; no member finds the next marked
line of an `ILineStatusSource`. An engine-free helper over `GetMarkedLineNumbers()` (sorted ascending) would
return the first line of the next or previous run of marked lines, with an option to wrap, and a caret command
per engine would use it, so it works for the unsaved changes and for any other line status source.

### A color picker popup for document colors

`DocumentColorGenerator` draws a swatch beside each color that a provider lists, and a click raises
`ColorActivated` with the `DocumentColor`. `IColorPresentationProvider` turns a color back into text, and the
sample answers the click with a quick pick of the presentations, so no ready surface lets a person choose a
color. A lookless popup per engine would anchor to the swatch and hold a saturation and value square, hue and
alpha sliders, a hex field, and the list of presentations that the provider returns for the chosen color. Each
change replaces the text of the color range in one undo group, and Escape restores the text the popup opened on.
The color-space conversions are engine-free, beside `RgbaColor`.

### Next-edit suggestions beyond the caret

Inline completion shows ghost text at the caret: an `InlineCompletionItem` holds one text and one replacement
range, and the controller steps through the items with `ShowNext` and `ShowPrevious` and accepts a word at a time
with `AcceptNextWord`. It cannot suggest an edit away from the caret, such as the second place a rename or a
changed signature needs. A provider seam would return a list of `TextEdit` values with the line to jump to, a
presenter would show the edit as struck text and ghost text at its place (with the inline widget host for a
large edit), and the controller would own the jump, the accept and the dismiss, so a host with a model backs the
provider and a host without one sees no change. Seen in Visual Studio Code and Visual Studio as an arrow in the
margin and a diff preview, where Tab jumps and Tab again accepts.

### Spell checking of comments and strings

The seams for it exist: `IDiagnosticsProvider` returns diagnostics for a document snapshot,
`ICodeActionProvider` offers fixes for a range, and `CommentOperations.EnumerateComments` returns the comment
spans of a text for a `CommentSyntax`. A new package, `Nickelony.CodeKit.SpellChecking`, would hold an
`ISpellChecker` seam (`IsCorrect(word, culture)` and `Suggest(word, culture, limit)`), a word splitter that cuts
at hump and separator boundaries and skips URLs, numbers, hexadecimal literals and words under a minimum length,
a diagnostics provider that checks comments and string literals (identifiers only by option) at information
severity under the source `spell`, and a code action provider that offers the suggestions, "Add to dictionary"
and "Ignore". It ships no dictionary: the host passes a checker over a Hunspell dictionary or the Windows spell
checking service, and a user dictionary goes through a store the host supplies. The scan of string literals needs
a public string-literal scan beside the comment scan, because `StringLiteralScanner` is internal. Seen in
Visual Studio Code through an extension, Rider, Notepad++ and Sublime Text.

### Peek a definition, references or implementations in place

Go to definition, declaration and implementation leave the place of the caret: `CodeEditorDefinitionExtensions`
moves the caret, or hands a location in another document to the host's callback, and a host shows the
references that `IReferenceProvider` returns in a panel of its own. A peek would open an inline widget below the
line with the locations of the request as a list and the text of the selected location beside it, in an editor
that is a view of that document through the view coordinator, as the second editor of a split group is, so an
edit made inside the peek is an edit of the document and the language features of the document follow it. Enter
or a double click promotes the location to a tab, and Escape closes the peek and returns the caret to the line.
An engine-free peek session in `Nickelony.CodeKit.LanguageFeatures.Controllers` would hold the request, the
locations and the selected one. It builds on the inline widget host. Seen in Visual Studio Code, Visual Studio
and Rider.

### A prompt composer and an inline chat prompt

`ChatTranscript` and `ChatTranscriptView` show a conversation, with streamed Markdown, tool calls and code
blocks, and a `ChangeProposal` with `InlineReviewPresenter` shows a proposed change inside the editor with accept
and reject, but nothing takes the prompt. A composer model would hold the text, the attachments (a file, the
selection, the diagnostics of a document, a symbol), `@` mentions that providers resolve (files, workspace
symbols, open documents), slash commands from a list the host registers, the history of earlier prompts, and
`Submitted` and `Canceled` events. The package calls no model, and the host answers a submit by appending to the
transcript. A lookless composer control per engine puts a text editor under the transcript and opens the
completion popup for `@` and `/`. The inline form anchors the same composer in the inline widget host over the
selection, and the host's answer arrives as a `ChangeProposal` that the inline review accepts or rejects. Seen in
Visual Studio Code, Rider, Visual Studio and Zed.

### Announce editor events to a screen reader and cue them by sound

The rows of the tree list, the message box overlay and the Markdown links have automation peers, but nothing
announces what the editor features do. A completion list that opens, the item the selection moves to, a
diagnostic under the caret, a code action that becomes available and a search match ("3 of 12") change the
screen and say nothing, because no seam carries a spoken message. `MessageBoxPresenter` plays a system sound on
WPF; the editor features play none. A small engine-free seam, `IAnnouncer.Announce(message, priority)`, would
live in a Toolkit leaf that an application with no editor uses for its own status messages, and a second seam,
`IAudioCue`, would play named cues (error on the line, warning, folded region, task finished) that the host
enables or disables. WPF raises a UI Automation notification through the window's peer
(`AutomationPeer.RaiseNotificationEvent`), and Avalonia uses a live region, which needs a check against a real
screen reader on Windows. The controllers take an optional announcer, so a host with none sees no change. Seen in
Visual Studio Code, Visual Studio and Rider.

### Import a Visual Studio Code color theme

A host builds each theme by hand: `TextMateTokenTheme` takes its rules in code (scope, foreground, font style),
and the sample derives its editor colors, popup colors and Markdown colors from one palette record. No code reads
a theme file, so a host cannot offer the themes people already have. A Visual Studio Code theme is one JSON file
with comments, an optional `include` of a base theme, and the maps `colors` (workbench and editor keys such as
`editor.background` and `editor.selectionBackground`), `tokenColors` (TextMate scope selectors with `foreground`
and `fontStyle`) and `semanticTokenColors`. A loader in a new neutral package, `Nickelony.CodeKit.Themes`, would
read the file, resolve the include, and return a `TextMateTokenTheme` for the token colors, a style set for the
semantic tokens that a host gives its `ISemanticTokenStyleResolver`, and the editor colors mapped onto the
theme resource keys of the editor surfaces, so `ThemeCatalog<TTheme>` lists imported themes beside built-in
ones. A key with no counterpart is ignored and logged once for the file, and a malformed file fails with the
position of the error. The mapping of `colors` needs the keys that the editor surfaces define. Seen in Visual
Studio Code, Zed, Sublime Text and Fleet.

### Compare a document with its saved text, the clipboard or a file, and compare two folders

`DiffPanel` shows two texts and takes the original as text the host sets, and `UnsavedChangesTracker` follows an
`ISavedTextSource` for the gutter marks. The choice of what a document is compared with is host code, and no
library type names a comparison source. A source would have a label and an asynchronous read of its text, with
cases for the saved text of a document, the clipboard text, a file the host chooses and a revision text the host
supplies. A command that takes a source opens the diff panel in a tab or a window with both sides labeled. A
folder comparison model would pair the files of two roots by relative path through `FileTreeWalker`, with its
ignore filters, classify each pair as identical, different, left only or right only (size and time first, then
the content through `LineDiffer`), report progress and cancel, and a `TreeList` shows the result and opens the
diff of a pair. Seen in Visual Studio Code, Visual Studio, Rider and Notepad++.

## Highlighting and editor engines

### TextMate selector operators

The resolver reports and drops a selector that uses the remaining operators (exclusion, wildcard, priority,
grouping). Supporting them would change how an existing theme styles text, so the support is an opt-in option of
the resolver, taken through a new `TextMateScopeResolver` constructor overload, and the existing constructor
keeps dropping such selectors. It earns its place when a real `.tmTheme` needs an operator.

### A seam for the TextMate style resolver

An `ITextMateStyleResolver` seam would let a host overlay computed styles on the resolved ones or supply a second
resolver implementation. It earns its place when one of those appears.

### A seam for the highlighting definition resolver

An `IHighlightingDefinitionResolver` seam over the TextMate highlighting registry would let two isolated editor
configurations in one process use different registries. It earns its place when a host needs that.

### The completion tooltip on Avalonia

The Avalonia binding builds no tooltip pipeline, because AvaloniaEdit's completion window publishes no tooltip
member; the window shows an item's `Description` in its own tooltip, so an Avalonia host sees a Markdown
documentation as raw text. When the engine exposes one, the Avalonia binding would declare what the WPF binding
declares for it: `CompletionTooltipPresenter`, `CompletionTooltipTheme`, the `TooltipTheme` and
`TooltipResolveDelay` options, the `ConfigureTooltip`, `ResolveDescriptionAsync` and `BuildMarkdownContent`
hooks, and `CompletionPresenter.CancelTooltipUpdate()`, and its rows leave the parity allow-list. The presenter
shows the Markdown as the element that `BuildMarkdownContent` builds, in the selection change that follows the
engine's own handler, so the raw Markdown is never drawn. The engine's own tooltip competes with the content of
the presenter, so the presenter owns the content as an opt-in option: `Description` keeps its value unless a host
opts in, and only then is it `null` while a resolver is configured. The `CompletionPresenter` engine halves
already route every tooltip call through partial methods that the Avalonia half leaves empty.

### Interpolated strings and more dialects in the comment scanner

The comment scanner does not model interpolated-string holes, and the fixed-three dialects (Java text blocks,
Kotlin, Swift) are approximations; both are documented. A host that needs tokenizer-accurate scanning is pointed
at its own tokenizer today. A scanner that models the holes and the dialects would serve one without a tokenizer.

## Documents and text files

### Local history of every saved and outside-changed version of a file

No package keeps an earlier version of a file once a save or a write from outside replaces it: the document store
holds the current text of an open document, `Toolkit.AtomicFiles` replaces a file in place, and an undo stack
ends with its document. A local history would keep each version that a save, an outside change, a delete or a
move replaced. The text of a version is stored once by its hash, so equal versions share it. The history is
pruned by days of activity, where a pause of twelve hours counts for nothing and so a holiday keeps what came
before it, and by a size. It is safe for two processes that keep the history of one folder, which append to one
change log and write a blob once. The state folder would come from `Toolkit.WorkspaceState`, and the writes from
`Toolkit.AtomicFiles`. Passenger's `LocalHistory` is a worked example: compressed blobs under the state of the
folder, one line per event in a change log, and labels for the events of a test run or a checkout.

### Read and write UTF-32 text files

`TextFileCodec.Decode` fails with a `DecoderFallbackException` on a UTF-32 byte-order mark, and `TextEncoding`
rejects the UTF-32 and UTF-7 code pages, so a UTF-32 file never opens as text. The failure is safe, because the
bytes are never read as another encoding, but a host with such a file cannot read it. Accepting UTF-32 adds
`TextEncoding` members and breaks nothing, but the mark `FF FE 00 00` is also the UTF-16 little-endian mark
followed by U+0000, which the codec rejects today, so the change decides that ambiguity and states it. Passenger
reads UTF-32 by its mark only and never as a candidate for a file without one.

### Detect the encoding of a file without a byte-order mark from its bytes

`TextFileCodec.Decode` takes the encoding from a byte-order mark, and for a file without one it tries an ordered
list of candidates, so the first candidate that decodes wins. A single-byte code page decodes nearly every byte
string, so a Windows-1251 file read with Windows-1252 listed first decodes without an error and shows the wrong
letters: the order of the list decides, not the bytes. The package carries no detector. A detector would score
the candidates from the bytes: a valid UTF-8 sequence of several bytes is strong evidence for UTF-8, the
double-byte structure of a CJK code page is checked for validity, and a single-byte code page is scored from
letter and pair frequencies of its languages, in the manner of Mozilla's universalchardet or ICU. It returns the
candidates ranked with a confidence, the codec takes its candidate order from it, and the options name the code
pages the host allows and the confidence below which the host's fallback applies. The strict decode stays the
default when no detector is given.

### More operations on the state folder

`WorkspaceStateStore` and `BookmarkWorkspaceStore` offer what their first consumers need. A host would ask for
these next, and each is additive:

- **Delete a state file.** A host that resets its tabs or layout can only write empty content, and nothing cleans
  up an orphan state folder. A `DeleteAsync(fileName, cancellationToken)` on `WorkspaceStateStore` would report
  through an `...Outcome` as the write does.
- **List state files and bookmark keys.** A host cannot list the files of the state folder or the keys of
  `bookmarks.json`, so it cannot show the bookmarks of a whole workspace or prune the entries of deleted
  documents.
- **A synchronous path.** `BookmarkWorkspaceStore` and the sidecar file system block on
  `GetAwaiter().GetResult()` because `IBookmarkStore` is synchronous. `Write`, `Read` and `Update` overloads on
  `WorkspaceStateStore` and a `Write` on `AtomicFileWriter` would remove the block.
- **A prefix rename.** A folder rename moves the bookmarks by one `TryRename` per file, and each call reads,
  decodes and may publish `bookmarks.json`. A default interface member `TryRenameFolder(oldFolderId,
  newFolderId)` on `IBookmarkStore`, which `BookmarkWorkspaceStore` overrides, would publish once.
- **A choice of the bookmark file name.** `BookmarkWorkspaceStore` fixes `bookmarks.json`. A constructor
  overload would take the file name, validated as a state file name.

## Application toolkit

### A notification center

The library has a modal `MessageBox`, the one-line status of the sample, and hooks that hand a language server's
messages to the host (`LanguageServerClientHooks.ShowMessage`, `ShowMessageRequest` with its actions, and
`Progress`), and no surface that keeps a message after it shows. A leaf package, `Nickelony.Toolkit.Notifications`,
would hold a center of notifications: each has a severity, a message, an optional detail, actions, a source, an
optional `OperationHandle` of `Nickelony.Toolkit.Operations` for progress, a de-duplication key and a timeout.
The center raises, updates and dismisses them, keeps a bounded history, has a do-not-disturb state, and remembers
"do not show again" by key through a store the host supplies. Its `Changed` event is marshaled to the UI thread
as the operation tracker's is. A lookless control per engine shows a stack of toasts in the overlay layer of the
owner window, as `MessageBoxOverlay` does, and a list of the history. A bridge from the client hooks to the
center raises one notification per server message and one with progress per work-done progress token. Seen in
Visual Studio Code, Visual Studio, Rider, Fleet and Zed.

### A clipboard history ring with a paste-from-history command

The clipboard code of the repository handles files only (`IFileClipboard`, `FileClipboardService`), and the
editors use the copy, cut and paste of the engine. A leaf package, `Nickelony.Toolkit.ClipboardHistory`, would
hold a bounded ring of the text the application copied (by count and by total characters), drop an entry equal
to the newest, label each entry with its source such as a document name, and skip text that the clipboard marks
as excluded from history (on Windows the `ExcludeClipboardContentFromMonitorProcessing` format, which password
managers set). It records the copies the application makes through its own copy and cut commands and listens to
no system-wide clipboard. A "Paste from history" command lists the ring in the quick pick
(`Nickelony.Toolkit.QuickPick`) and pastes the chosen entry through the paste path of the editor as one undo
step. Seen in Visual Studio, Rider, Sublime Text and Notepad++.

### Record and replay a sequence of commands as a macro

The commands guide names the macro recorder as a consumer of `CommandRunner.Ran`, which is raised once for each
run with the `CommandRunRequest`, a text form that prints and parses back, and the `CommandRunResult`. No type
records. A recorder would subscribe to `Ran`, keep the requests of the runs that completed, and leave out the
commands that a macro must not hold: its own start and stop, the commands of kind `Interactive`, and the ones a
host marks. A macro is a named list of recorded requests. A player runs them in order through `RunAsync`, stops
at the first run that does not complete unless told to go on, repeats a count of times or until a run fails, and
reports where it stopped. A macro saves and loads as one line of the text form for each request, so a host keeps
it in its settings. Typed characters raise no run, so a recording holds typing only once the editor offers a
command that inserts text or the recorder reads the text-entered events of the engine. Seen in Notepad++,
Sublime Text, Visual Studio and Rider.

### Serve MCP resources and prompts from the agent bridge

`CommandMcpSession` advertises the tools capability only and registers a list-tools and a call-tool handler. The
tools `list_commands`, `describe_command`, `run_command` and `query_command` reach everything the application
can do, including what the sample's query commands answer (`editor.getContext`, `editor.getDiagnostics`,
`editor.getDocumentSymbols`, `editor.openDocument`), but a client that attaches context to a conversation by
itself can offer none of it, because none of it is a resource. MCP resources let a client list and read the open
documents (a URI each), the diagnostics of a document and its outline, and subscribe to a change; MCP prompts are
named templates with arguments, such as "explain the selection", that a client shows as slash commands.
`CommandMcpServerOptions` would take an optional resource source and an optional prompt source, and the bridge
would advertise each capability only while its source is set. `Nickelony.CodeKit.Editor.Commands` can supply the
editor resources, because the Toolkit part must not reference CodeKit. A resource read reaches only what the
host exposes, as `query_command` reaches only the commands a rule of the host exposes. A change in the list of
resources or prompts raises the list-changed notice of that capability. The tools capability needs none, because
a command is a row of `list_commands` and not a tool. Seen in Visual Studio Code, Zed and Rider.

### Compact folders for any tree

`FileTreeSource` folds a chain of single-folder rows into one compact row inside the file package. A projection
option on the controller would give any source the same row, such as a namespace chain in a symbol tree. The
projection contract needs a decision, and the folding of the file source moves behind it. Additive: a controller
option, and the file source keeps its own folding until the projection serves it.

### Name any top level as the owner of an Avalonia message box

`MessageBoxWindow.ShowAsync` takes a `Window?` owner. An application with a single-view lifetime has no `Window`,
so it passes `null` and the box finds the main view through the lifetime. A host that shows several views, or a
browser page with more than one top level, cannot name the one the overlay belongs to. The Avalonia overloads
could take a `TopLevel?`, which a `Window` call still satisfies, and let the overlay of an owner that is no
window use the same overlay layer.

### Follow a change of the contrast preference while the application runs

`ThemeVariantResolver.Resolve` reads the contrast preference once, so a host assigns the variant again by hand
when `PlatformSettings.ColorValuesChanged` is raised. A small helper, a new method on the resolver or a sibling
type, would subscribe to the event and assign the resolved variant to `RequestedThemeVariant`, with the
requested variant of the host as its input, so no host repeats the subscription.

### A test explorer model

Tests show as a tree with run and debug actions, result marks in the gutter, and a failure message that carries
a diff and a stack. No package models it. It is a family of its own beside a debug adapter family, because a
debug profile of a test needs that family. The model would hold test items (an id, a label, a document URI and
range, tags and children that resolve on demand), run profiles (run, debug, coverage), and a run with a state
for each item (queued, running, passed, failed, errored, skipped), a duration and messages (text, expected and
actual text for a diff, a location, and a stack of frames). A source seam, which a host implements for its test
framework, discovers the items and runs a selection, and a host that runs `dotnet test` or a runner of its own
does it through `Nickelony.Toolkit.Subprocess`. The views are built from parts that exist: a `TreeList` of the
items with state icons, `ILineStatusSource` margins for the gutter marks of a test method, `DiffPanel` for
expected against actual, `OutputLinkScanner` for the frames of a stack, and `ProblemTracker` for failures that
show as problems. Seen in Visual Studio Code, Visual Studio, Rider and Fleet.

## Families and engines of their own

### A debug adapter family

A family beside the language server packages that speaks the Debug Adapter Protocol, with its own views:
breakpoints, a call stack and variables. It is additive, so it breaks nothing by waiting, and the test explorer
and the debug profile of a test depend on it.

### Docking, Git and an integrated terminal

Each is a new family as large as the debug adapter family. A host docks the panels of the library in AvalonDock
(WPF) or Dock (Avalonia) today, and none of the three has a package of its own.

### A modal editing layer in the style of Vim

A modal layer, with normal, insert, visual and command modes, motions, operators, text objects, registers, marks,
macros and a command line, is a product of its own, and a host that wants it takes it as a family beside the
editor packages rather than as an option of one. It would sit on the engine-free caret and edit contracts of
`Nickelony.CodeKit.Editor` and the key binding dispatcher chain, whose tiers let a mode take a stroke that the
host's own tier cannot run. An Emacs-style layer is the same shape with chords instead of modes.

### Multiple carets and multibuffer editing

Multiple carets and a multibuffer, one editor that shows excerpts of several documents and edits them in place
(the results view of Zed), need an editor engine of the library's own, because neither AvalonEdit nor
AvaloniaEdit offers a model for them. They wait for such an engine.

### Structural search and replace

A search over the syntax tree of a language and not over its text, such as "every call of this method with a
literal first argument", with a replacement that keeps the matched nodes. It would sit beside `FileSearch` and
needs a syntax tree from the host's own parser or from a language server, so it serves hosts that already hold
one.

### Abbreviation expansion

An expander for the short markup abbreviations of web editors (Emmet), registered as a snippet expander through
the snippet-expander seam of the language features, with the abbreviation parsed engine-free and the expansion
returned as a snippet with tab stops.

### A hex view

A read-only and then editable byte view over a file or a buffer, for hosts that open binary assets beside their
text, with the offset column, the text column and a goto-offset command. It is a control of its own and shares
only the document store and the file watching with the text editor.

## Internal structure

### Isolate event-raising handlers in one helper

`ProviderEvents.Raise` and the sequential subscriptions of the client each catch a throwing subscriber and log
it, and the client also isolates a throwing logger callback. `ProjectDiagnosticsSource` and `CommandRunner.Ran`
loop over the invocation list and contain each subscriber with `CallbackContainment.TryRun`, the shared home for
the catch in `Nickelony.Toolkit.AsyncCoordination`. An additive `RaiseEach` there over a handler, its sender, its
arguments, a fault report and an optional stop test would give the loop one home as well. The attached-document
forwarder of `Nickelony.CodeKit.Documents.Views` rethrows each fault on the dispatcher, which a fault report can
do, so it can use the helper. The two delivery models differ, because the provider raises synchronously and stops
at a handler boundary once it is disposed, while the client queues one drain per subscriber, so the move waits
for a change that touches one of the raise paths.

### Share the sequential delivery and the keyed operation lanes

`Lsp.Client` delivers server messages per subscriber on a drain worker, and `Lsp.Provider` serializes operations
per document in `DocumentOperationScheduler`. Both are internal and generic in shape. A Toolkit leaf could hold
one of them once a second consumer appears; the move is not breaking because the types are internal.

### Fold the call order of the provider into the document lanes

The synchronizer's calls (open, update, close, save, rename) take a place in `CallOrderTracker` when they are
called. An open and an update wait for the connection before they join their document's lane in
`DocumentOperationScheduler`, while a close, a save and a rename do not, so without the place an open and a
close called in that order could join the lane close first, and the server would get the close of a document it
never opened. The lanes keep the order from the moment a call joins them, so each path has two order
structures. Joining the lane when the call is made would leave one, but the connection wait cannot move into the
lane: a restart replay queues lane operations under the start lock, and an operation that waits on that lock
deadlocks its own lane (`MirroredDocumentSynchronizer.OpenDocumentAsync` documents it). The first decision is
how a lane entry waits for the connection without that deadlock, and whether such an entry holds back a request
on the same document. With it done, the lanes alone order the calls of a path and `CallOrderTracker` goes.
