using Nickelony.CodeKit.Markdown;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Markdown.Avalonia;
using Element = Avalonia.Controls.Control;
using Run = Avalonia.Controls.Documents.Run;

namespace Nickelony.CodeKit.Chat.Avalonia;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.CodeKit.Markdown.Wpf;
using Element = System.Windows.FrameworkElement;
using Run = System.Windows.Documents.Run;

namespace Nickelony.CodeKit.Chat.Wpf;

#endif // AVALONIA

/// <summary>
/// The element that shows one message of a transcript: its header, its text or its Markdown blocks, and its tool calls.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The messages list creates the element for a message when the message scrolls into view and drops
/// it when it scrolls away, so the element builds its children from the message when it joins the view and clears
/// them when it leaves.
/// </description>
/// </item>
/// <item>
/// <description>
/// While the element is in view, the transcript view tells it to refresh after a change. It renders each block
/// that closed since the last refresh once, and the block that still grows is rendered again.
/// </description>
/// </item>
/// <item>
/// <description>
/// A code block that grows is not rendered again: the element adds the text that arrived to the text it shows.
/// </description>
/// </item>
/// <item>
/// <description>
/// A completed message whose text defines a footnote or a link reference renders
/// once as one document instead, because a definition resolves only in the document that holds its references.
/// </description>
/// </item>
/// <item>
/// <description>
/// The element is a lookless control whose template draws the frame around the children. The background follows
/// the role of the message, which a WPF template triggers on and an Avalonia theme selects as <c>:user</c>
/// and <c>:system</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The children refer to keys and hold no brush, so a switch of the theme variant restyles them without a new render.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed partial class ChatMessageElement
{
	// A run of the open code block grows until it holds this many characters, so adding text copies a bounded run and the runs stay few.
	private const int MaxRunCharacters = 8192;

	private readonly StackPanel _content = new() { Orientation = Orientation.Vertical };
	private readonly List<(Button Button, string Name)> _buttons = [];
	private readonly List<Run> _openCodeRuns = [];

	private ChatTranscriptView? _owner;
	private ChatMessage? _message;

	private TextBlock? _header;
	private TextBlock? _plain;

	private StackPanel? _blocks;
	private StackPanel? _tools;

	private Button? _stop;
	private Element? _openElement;
	private StreamedMarkdownBlock? _openRendered;
	private int _closedRendered;

	// Whether the completed message was rendered as one document, which a message that defines a footnote or a link reference needs.
	private bool _wholeRendered;

	// The open code block: its text, how many characters the runs hold together, and how many the last run holds.
	private TextBlock? _openCode;

	private int _openCodeLength;
	private int _lastRunLength;

	private string? _toolSignature;
	private string? _headerSignature;

	// The list creates the element for a message, and the message arrives as its data context.
	internal ChatMessageElement()
	{
		Content = _content;

#if AVALONIA
		AttachedToVisualTree += (_, _) => Realize();
		DetachedFromVisualTree += (_, _) => Unrealize();
#else
		Loaded += (_, _) => Realize();
		Unloaded += (_, _) => Unrealize();
#endif
	}

	private void CountTemplate() => TemplateApplyCount++;

	private ChatTranscriptView Owner => _owner ?? throw new InvalidOperationException("The element is not in a view.");

	private ChatMessage Message => _message ?? throw new InvalidOperationException("The element shows no message.");

	private TextBlock Header => _header ?? throw new InvalidOperationException("The element has no header.");

	private StackPanel Blocks => _blocks ?? throw new InvalidOperationException("The element shows no Markdown.");

	private StackPanel Tools => _tools ?? throw new InvalidOperationException("The element has no tool calls.");

	/// <summary>
	/// The buttons of the element by name: <c>stop</c>, <c>approve</c>, <c>deny</c>, <c>copy</c>,
	/// <c>insert</c> and <c>propose</c>.
	/// </summary>
	internal IReadOnlyList<(Button Button, string Name)> Buttons => _buttons;

	/// <summary>
	/// The number of times the template was applied, which stays at one while the message streams and refreshes.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>The code that the open code block shows now, or an empty string when none does.</summary>
	internal string OpenCodeText => string.Concat(_openCodeRuns.Select(run => run.Text));

	// A content control has no automation peer of its own kind, so a screen reader could not reach the buttons of the message that it holds.
#if AVALONIA
	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer(this);
#else
	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
#endif

	/// <summary>Builds the children from the message again, as after a theme or a label changed.</summary>
	internal void Rebuild()
	{
		if (_owner is null || _message is null)
			return;

		_content.Children.Clear();
		_buttons.Clear();

		_header = null;
		_plain = null;
		_blocks = null;
		_tools = null;
		_stop = null;
		_openElement = null;
		_openRendered = null;
		_closedRendered = 0;
		_wholeRendered = false;

		ForgetOpenCode();

		_toolSignature = null;
		_headerSignature = null;

		Role = Message.Role;

		MarkdownThemeResources resources = Owner.ThemeResources;

		_header = resources.Apply(
			new TextBlock { FontFamily = resources.BodyFontFamily },
			TextBlock.ForegroundProperty,
			MarkdownColorKind.MutedForeground
		);

		_content.Children.Add(CreateHeaderRow());

		if (Message.Role == ChatRole.Assistant)
		{
			_blocks = new StackPanel { Orientation = Orientation.Vertical };
			_content.Children.Add(_blocks);
		}
		else
		{
			_plain = resources.Apply(
				new TextBlock
				{
					FontFamily = resources.BodyFontFamily,
					FontSize = Owner.MarkdownTheme.BodyFontSize,
					TextWrapping = TextWrapping.Wrap,
				},

				TextBlock.ForegroundProperty,
				MarkdownColorKind.Foreground
			);

			_content.Children.Add(_plain);
		}

		_tools = new StackPanel { Orientation = Orientation.Vertical };
		_content.Children.Add(_tools);

		Refresh();
	}

	/// <summary>Brings the children up to date with the message.</summary>
	internal void Refresh()
	{
		if (_owner is null || _message is null || _header is null)
			return;

		RefreshHeader();

		if (_plain is not null)
			_plain.Text = Message.Text;
		else
			RefreshBlocks();

		RefreshToolCalls();
	}

	private void Realize()
	{
		if (_owner is not null)
			return;

		_owner = FindOwner();
		_message = DataContext as ChatMessage;

		if (_owner is null || _message is null)
		{
			_owner = null;
			return;
		}

		Owner.Register(_message, this);

		Rebuild();
	}

	private void Unrealize()
	{
		if (_owner is null || _message is null)
			return;

		Owner.Unregister(_message, this);

		_content.Children.Clear();
		_buttons.Clear();

		_owner = null;
		_message = null;
	}

	private ChatTranscriptView? FindOwner()
	{
#if AVALONIA
		return this.FindAncestorOfType<ChatTranscriptView>();
#else
		for (DependencyObject? current = VisualTreeHelper.GetParent(this); current is not null; current = VisualTreeHelper.GetParent(current))
		{
			if (current is ChatTranscriptView view)
				return view;
		}

		return null;
#endif
	}

	private StackPanel CreateHeaderRow()
	{
		var row = new StackPanel { Orientation = Orientation.Horizontal };

		row.Children.Add(Header);

		if (Message.Role == ChatRole.Assistant)
		{
			_stop = CreateButton(Owner.Labels.Stop, "stop", () => Owner.Transcript?.RequestCancel());
			_stop.Margin = new Thickness(left: 10.0, top: 0.0, right: 0.0, bottom: 0.0);

			row.Children.Add(_stop);
		}

		return row;
	}

	private void RefreshHeader()
	{
		ChatTranscriptLabels labels = Owner.Labels;
		ChatMessage message = Message;

		string name = message.Role switch
		{
			ChatRole.User => labels.User,
			ChatRole.System => labels.System,
			_ => labels.Assistant,
		};

		string note = message.State switch
		{
			ChatMessageState.Streaming => $" ({labels.Streaming})",
			ChatMessageState.Canceled => $" ({labels.Canceled})",
			ChatMessageState.Failed => $" ({labels.Failed}: {message.FailureReason})",
			_ => string.Empty,
		};

		string signature = name + note;

		if (signature != _headerSignature)
		{
			Header.Text = signature;
			_headerSignature = signature;

			// An item of the list is named by its element, and an element with no name falls back to the type of its message.
			AutomationProperties.SetName(this, signature);
		}

		if (_stop is null)
			return;

#if AVALONIA
		_stop.IsVisible = message.State == ChatMessageState.Streaming;
#else
		_stop.Visibility = message.State == ChatMessageState.Streaming ? Visibility.Visible : Visibility.Collapsed;
#endif
	}

	private void RefreshBlocks()
	{
		StreamedMarkdown markdown = Message.Markdown;

		if (markdown.IsComplete && markdown.HasDefinitions)
		{
			SetWholeMessage();
			return;
		}

		bool hasNewBlocks = _closedRendered < markdown.ClosedBlocks.Count;

		// The text of an open code block only grows at its end, so the element adds what arrived and the view hands the layout the new text alone.
		if (
			!hasNewBlocks
			&& _openCode is not null
			&& markdown.OpenBlockKind == StreamedMarkdownBlockKind.Code
			&& markdown.OpenBlockLength >= _openCodeLength
		)
		{
			AppendOpenCode(markdown.GetOpenBlockText(_openCodeLength));
			return;
		}

		StreamedMarkdownBlock? open = markdown.OpenBlock;

		// Everything the open block showed is replaced, so the block is rendered again only when its text changed or it closed.
		if (!hasNewBlocks && open == _openRendered)
			return;

		if (_openElement is not null)
		{
			Blocks.Children.Remove(_openElement);
			_openElement = null;
		}

		ForgetOpenCode();

		for (; _closedRendered < markdown.ClosedBlocks.Count; _closedRendered++)
			Blocks.Children.Add(CreateClosedBlock(markdown.ClosedBlocks[_closedRendered]));

		_openRendered = open;

		if (open is null)
			return;

		_openElement = CreateOpenBlock(open);
		Blocks.Children.Add(_openElement);
	}

	// A footnote and a reference link resolve only inside one document, and the blocks of a streamed message render one by one, so the
	// message renders again as a whole when it is complete. The code blocks of the message then lose the actions of the transcript.
	private void SetWholeMessage()
	{
		if (_wholeRendered)
			return;

		_openElement = null;
		_openRendered = null;

		ForgetOpenCode();
		Blocks.Children.Clear();

		Owner.CountWholeMessageRender();
		Blocks.Children.Add(MarkdownRenderer.CreateContent(Message.Text, Owner.MarkdownTheme, Owner.MarkdownOptions));

		_closedRendered = Message.Markdown.ClosedBlocks.Count;
		_wholeRendered = true;
	}

	private Element CreateClosedBlock(StreamedMarkdownBlock block)
	{
		Owner.CountRender(isClosed: true);

		if (block.Kind == StreamedMarkdownBlockKind.Text)
			return MarkdownRenderer.CreateContent(block.Text, Owner.MarkdownTheme, Owner.MarkdownOptions);

		var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(left: 0.0, top: 4.0, right: 0.0, bottom: 4.0) };

		panel.Children.Add(
			MarkdownRenderer.CreateCodeBlockEditor(
				language: block.Language,
				code: block.Text,
				theme: Owner.MarkdownTheme,
				options: Owner.MarkdownOptions
			)
		);

		panel.Children.Add(CreateCodeActions(new ChatCodeBlock(Message, block.Language, block.Text)));

		return panel;
	}

	// While a block streams, its text shows as it arrives: a code block as plain monospace text, because the highlighted editor takes its height from
	// text that is complete.
	private Element CreateOpenBlock(StreamedMarkdownBlock block)
	{
		Owner.CountRender(isClosed: false);

		if (block.Kind == StreamedMarkdownBlockKind.Text)
			return MarkdownRenderer.CreateContent(block.Text, Owner.MarkdownTheme, Owner.MarkdownOptions);

		MarkdownThemeResources resources = Owner.ThemeResources;

		_openCode = resources.Apply(
			new TextBlock
			{
				FontFamily = resources.CodeFontFamily,
				FontSize = Owner.MarkdownTheme.BodyFontSize,
				TextWrapping = TextWrapping.NoWrap,
			},

			TextBlock.ForegroundProperty,
			MarkdownColorKind.Foreground
		);

		AppendOpenCode(block.Text);

		return resources.Apply(
			new Border
			{
				Margin = new Thickness(left: 0.0, top: 4.0, right: 0.0, bottom: 4.0),
				Padding = new Thickness(6.0),
				Child = _openCode,
			},

			Border.BackgroundProperty,
			MarkdownColorKind.CodeBackground
		);
	}

	// Adds text to the end of the open code block. The last run takes it while the run is short, and a run of its own holds what does not fit.
	private void AppendOpenCode(string text)
	{
		if (_openCode is null || text.Length == 0)
			return;

		Owner.CountOpenCode(text.Length);

		if (_openCodeRuns.Count > 0 && _lastRunLength + text.Length <= MaxRunCharacters)
		{
			_openCodeRuns[^1].Text += text;
			_lastRunLength += text.Length;
		}
		else
		{
			var run = new Run(text);

			_openCodeRuns.Add(run);
			_lastRunLength = text.Length;

#if AVALONIA
			(_openCode.Inlines ??= []).Add(run);
#else
			_openCode.Inlines.Add(run);
#endif
		}

		_openCodeLength += text.Length;
	}

	private void ForgetOpenCode()
	{
		_openCode = null;
		_openCodeLength = 0;
		_lastRunLength = 0;

		_openCodeRuns.Clear();
	}

	private StackPanel CreateCodeActions(ChatCodeBlock codeBlock)
	{
		ChatTranscriptLabels labels = Owner.Labels;
		ChatCodeBlockHooks hooks = Owner.CodeBlockHooks;

		var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(left: 0.0, top: 2.0, right: 0.0, bottom: 0.0) };

		row.Children.Add(CreateButton(labels.Copy, "copy", () => Owner.Copy(codeBlock)));

		if (hooks.Insert is { } insert)
			row.Children.Add(CreateButton(labels.Insert, "insert", () => insert(codeBlock)));

		if (hooks.Propose is { } propose)
			row.Children.Add(CreateButton(labels.Propose, "propose", () => propose(codeBlock)));

		return row;
	}

	private void RefreshToolCalls()
	{
		ChatTranscriptLabels labels = Owner.Labels;
		string signature = string.Join('\n', Message.ToolCalls.Select(call => $"{call.Id}|{call.State}|{call.Result.Length}"));

		if (signature == _toolSignature)
			return;

		_toolSignature = signature;
		Tools.Children.Clear();
		_buttons.RemoveAll(entry => entry.Name is "approve" or "deny");

		foreach (ChatToolCall call in Message.ToolCalls)
			Tools.Children.Add(CreateToolCall(call, labels));
	}

	private Border CreateToolCall(ChatToolCall call, ChatTranscriptLabels labels)
	{
		MarkdownThemeResources resources = Owner.ThemeResources;
		var panel = new StackPanel { Orientation = Orientation.Vertical };

		panel.Children.Add(
			resources.Apply(
				new TextBlock { Text = $"{call.Name} - {labels.DescribeToolCallState(call.State)}", FontFamily = resources.BodyFontFamily },
				TextBlock.ForegroundProperty,
				MarkdownColorKind.Foreground
			)
		);

		panel.Children.Add(CreateDetail(Truncate(call.Arguments, 300), resources));

		if (call.Result.Length > 0)
			panel.Children.Add(CreateDetail(Truncate(call.Result, 600), resources));

		if (call.State == ChatToolCallState.AwaitingApproval)
		{
			var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(left: 0.0, top: 4.0, right: 0.0, bottom: 0.0) };

			row.Children.Add(CreateButton(labels.Approve, "approve", () => Decide(call, approve: true)));
			row.Children.Add(CreateButton(labels.Deny, "deny", () => Decide(call, approve: false)));
			panel.Children.Add(row);
		}

		return resources.Apply(
			new Border
			{
				BorderThickness = new Thickness(1.0),
				Margin = new Thickness(left: 0.0, top: 4.0, right: 0.0, bottom: 0.0),
				Padding = new Thickness(6.0),
				Child = panel,
			},

			Border.BorderBrushProperty,
			MarkdownColorKind.BorderBrush
		);
	}

	private TextBlock CreateDetail(string text, MarkdownThemeResources resources)
	{
		return resources.Apply(
			new TextBlock
			{
				Text = text,
				FontFamily = resources.CodeFontFamily,
				TextWrapping = TextWrapping.Wrap,
			},

			TextBlock.ForegroundProperty,
			MarkdownColorKind.MutedForeground
		);
	}

	private void Decide(ChatToolCall call, bool approve)
	{
		if (_owner?.Transcript is not { } transcript || call.State != ChatToolCallState.AwaitingApproval)
			return;

		if (approve)
			transcript.Approve(call);
		else
			transcript.Deny(call);
	}

	private Button CreateButton(string text, string name, Action onClick)
	{
		var button = new Button
		{
			Content = text,
			Padding = new Thickness(left: 8.0, top: 2.0, right: 8.0, bottom: 2.0),
			Margin = new Thickness(left: 0.0, top: 0.0, right: 6.0, bottom: 0.0),
		};

		button.Click += (_, _) => onClick();

		_buttons.Add((button, name));

		return button;
	}

	private static string Truncate(string text, int maxCharacters) => text.Length <= maxCharacters ? text : string.Concat(text.AsSpan(0, maxCharacters), "...");
}
