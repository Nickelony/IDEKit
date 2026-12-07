# Chat guide

`Nickelony.CodeKit.Chat` models a conversation with an agent: the messages, their tool calls and the streamed
Markdown of an answer. `Nickelony.CodeKit.Chat.Wpf` (WPF) and `Nickelony.CodeKit.Chat.Avalonia` (Avalonia) show it in a
lookless `ChatTranscriptView`, which renders each answer through the Markdown renderer of its engine. The model
references no other package, so a host with a view of its own takes it alone. The two view packages reference
`Nickelony.CodeKit.Markdown` and the Markdown binding of their engine, and the Markdown packages reference none of
them. The [Markdown guide](MarkdownGuide.md) owns the rendering of a block, and the
[theming guide](ThemingGuide.md) owns the theme variants.

## Streaming transcript

`ChatTranscript` models a conversation that grows while an answer streams, and `ChatTranscriptView` of
`Nickelony.CodeKit.Chat.Wpf` and `Nickelony.CodeKit.Chat.Avalonia` shows it. The renderers of the
[Markdown guide](MarkdownGuide.md) build a whole document from its text, so a streamed answer would render again
from its first character for every chunk; the transcript renders only the part that changed.

```csharp
var transcript = new ChatTranscript();
var view = new ChatTranscriptView { Transcript = transcript, MarkdownTheme = theme, CodeBlockHooks = new ChatCodeBlockHooks { Insert = InsertAtCaret } };

ChatMessage answer = transcript.BeginAnswer();

await foreach (string chunk in agent.StreamAsync(prompt, cancellationToken))
    transcript.Append(answer, chunk);

transcript.Complete(answer);
```

- **The model is the host's to drive.** `AddMessage`, `BeginAnswer`, `Append`, `Complete`, `Fail` and `Cancel`
  change the transcript, and `MessagesChanged` says what changed. The user acts through the view, which calls
  `RequestCancel`, `Approve` and `Deny`, and the host answers the `CancelRequested` and `ToolCallDecided` events that
  the transcript raises for them. A message that is not streaming takes no
  more chunks, so the host stops its stream before it cancels the message, and `Clear` throws while a message
  streams. `Cancel` and `Fail` end every call that is not completed, failed or denied, an approved call that the
  host has not started included, and raise a `ToolCallChanged` for each call they end.
- **A block renders once.** `StreamedMarkdown` splits the text into blocks as it arrives. A block closes when
  a later line proves it ended, such as a blank line followed by a line that starts a new block, and a closed
  block never changes. The view renders it once and renders the block that still grows again at most once for
  each turn of the dispatcher, however many chunks arrived. A code fence ends the block before it even under a
  list item, and the code loses the indentation of its fence.
- **A definition renders the whole message once.** A footnote or a link reference resolves only in the document
  that holds its definition, so a block that uses one while it streams shows the reference as text. When the
  message completes and `StreamedMarkdown.HasDefinitions` is true, the view renders the whole text as one
  document, once, and its code blocks then show no insert, propose or copy buttons.
- **A code block streams as plain text.** While a fenced block grows, the view shows its code in a monospace
  block and adds the text that arrives to it, so a fence that never closes costs the view only the new text on
  each turn and not the whole code again. The highlighted editor replaces the block when the closing fence
  arrives. A host that follows the block itself reads `OpenBlockLength` and `GetOpenBlockText` of
  `StreamedMarkdown`, whose copy costs the new text and not the whole block.
- **A code block offers actions.** `ChatCodeBlockHooks` gives the view the callbacks for insert and propose,
  and copy goes to the clipboard unless the host gives its own. The view shows a button for each callback the
  host gives.
- **A tool call waits for the user.** `AddToolCall` with `requiresApproval` shows Approve and Deny buttons,
  which call `Approve` and `Deny` and raise `ToolCallDecided`. The host moves the call on with
  `SetToolCallState`.
- **The end stays in view.** While the transcript grows, the view scrolls to its end until the user scrolls
  up, and follows the end again when the user scrolls back down, sends a message or calls `ScrollToEnd`.
- **The view listens while it is in the tree.** It subscribes to the transcript when it enters the tree and drops the
  subscription when it leaves, so a transcript that outlives its view keeps no reference to it. A view that comes back
  appends the messages that arrived meanwhile and keeps its scroll position and follow state.
- **A long transcript renders the messages in view.** A message that scrolls out of view drops its elements
  and builds them again from the model when it scrolls back.
- **The words are replaceable.** `ChatTranscriptLabels` holds the English defaults of the names and buttons.
- **The view is a lookless control.** It creates its list of messages and the scroll viewer itself, so a host drives it with
  no template, and its default template names the part `PART_MessagesHost`. The frame of a message is a lookless
  element too, whose background follows the role of the message, and the keys that start with `ChatTranscriptView` in
  `ChatResourceKeys` color both. The elements of a message refer to keys and hold no brush, so a switch of the
  theme variant restyles a closed block without a new render, as the [theming guide](ThemingGuide.md) describes.

## Theme files

The frame of a message reads the chat keys, and the Markdown inside it reads the Markdown keys, so the theme of the chat
package includes the theme of the Markdown package, and a host takes one step for both:

- A WPF host merges `ChatResourceKeys.DarkThemeUri` into its application resources for a dark look. That file merges the
  Dark file of the Markdown package. Light needs no include, and under high contrast WPF loads the `Themes/Classic.xaml`
  of each package by itself.
- An Avalonia host adds `ChatResourceKeys.ThemeUri` to the styles of its application once. That file includes the theme
  of the Markdown package.
- A host that also adds the Markdown theme, as it does when it renders Markdown beside the chat, does no harm: the second
  include defines the same keys with the same values.

An Avalonia view whose theme the host never added draws no look and logs one warning that names the address to include;
a WPF host includes nothing for Light.
