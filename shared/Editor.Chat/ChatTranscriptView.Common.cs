using System.Collections.ObjectModel;
using Nickelony.CodeKit.Markdown;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Markdown.Avalonia;

namespace Nickelony.CodeKit.Chat.Avalonia;

#else
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Nickelony.CodeKit.Markdown.Wpf;

namespace Nickelony.CodeKit.Chat.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows a <see cref="ChatTranscript"/>: its messages in a list that renders only the messages in view,
/// with each answer as Markdown that grows while it streams.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The view renders the Markdown of an answer block by block: a block that closed is rendered once, and the block
/// that still grows is rendered again at most once for each turn of the dispatcher, however many chunks arrived in it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A message that scrolls out of view loses its elements and builds them again from the model
/// when it scrolls back, so the cost of a long transcript follows the messages in view.
/// </description>
/// </item>
/// <item>
/// <description>
/// The view keeps the end of the list in view while the answer grows, until the user scrolls up, and follows the end
/// again when the user scrolls back down or sends a message.
/// </description>
/// </item>
/// <item>
/// <description>The view belongs to the thread of the elements, as does the transcript it shows.</description>
/// </item>
/// <item>
/// <description>
/// The view is a lookless control. It creates its list of messages and the scroll
/// viewer around it itself, because they virtualize and keep the end in view, so a test or a host drives the view
/// without a template.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names the part <c>PART_MessagesHost</c>, a content presenter that shows the list,
/// and a template that lacks it shows no message.
/// </description>
/// </item>
/// <item>
/// <description>
/// The background is the key <see cref="ChatResourceKeys.ChatTranscriptViewBackground"/>. The frame,
/// the colors and the metrics of a message are the keys that start with <c>ChatTranscriptViewMessage</c>
/// and the Markdown keys.
/// </description>
/// </item>
/// <item>
/// <description>
/// A switch of the theme variant restyles every message without a new render, because an element of a message refers
/// to a key and holds no brush.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class ChatTranscriptView
{
	/// <summary>The name that assistive technology reads for a view that the host did not name.</summary>
	internal const string AutomationName = "Chat transcript";

	internal const string MessagesHostPartName = "PART_MessagesHost";

	private static readonly MarkdownRenderOptions s_defaultMarkdownOptions = new()
	{
		AllowScrolling = false,
		AllowContentInteraction = true,
		AllowCodeBlockSelection = true,
	};

	private readonly ObservableCollection<ChatMessage> _messages = [];
	private readonly Dictionary<ChatMessage, ChatMessageElement> _realized = [];
	private readonly HashSet<ChatMessage> _dirty = [];
	private readonly ScrollTailFollower _follower = new();
#if AVALONIA
	private readonly ItemsControl _items = new();
#else
	private readonly MessageList _items = new();
#endif
	private readonly ScrollViewer _scroll;

	private ChatTranscript? _transcript;
	private MarkdownRenderTheme _theme = MarkdownRenderTheme.Default;
	private MarkdownRenderOptions _markdownOptions = s_defaultMarkdownOptions;
	private ChatCodeBlockHooks _codeBlockHooks = new();
	private ChatTranscriptLabels _labels = ChatTranscriptLabels.Default;

	private bool _isFlushScheduled;
	private bool _isScrollScheduled;
	private bool _isInTree;

	/// <summary>
	/// Creates a transcript view that shows no messages until a transcript is assigned to <see cref="Transcript"/>.
	/// </summary>
	public ChatTranscriptView()
	{
		_items.ItemsSource = _messages;

#if AVALONIA
		_items.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
		_items.ItemTemplate = new FuncDataTemplate<ChatMessage>((_, _) => new ChatMessageElement(), supportsRecycling: false);

		_scroll = new ScrollViewer { Content = _items };

		_scroll.ScrollChanged += (_, e) =>
			HandleScrollChanged(
				offset: _scroll.Offset.Y,
				viewport: _scroll.Viewport.Height,
				extent: _scroll.Extent.Height,
				extentChange: e.ExtentDelta.Y
			);
#else
		var scrollFactory = new FrameworkElementFactory(typeof(ScrollViewer), "PART_Scroll");

		scrollFactory.SetValue(ScrollViewer.CanContentScrollProperty, true);
		scrollFactory.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
		scrollFactory.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
		scrollFactory.SetValue(FocusableProperty, false);

		scrollFactory.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));

		_items.Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scrollFactory };
		_items.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));

		VirtualizingPanel.SetIsVirtualizing(_items, true);
		VirtualizingPanel.SetScrollUnit(_items, ScrollUnit.Pixel);

		_items.ApplyTemplate();

		_scroll = (ScrollViewer)_items.Template.FindName("PART_Scroll", _items);

		_scroll.ScrollChanged += (_, e) =>
			HandleScrollChanged(
				offset: _scroll.VerticalOffset,
				viewport: _scroll.ViewportHeight,
				extent: _scroll.ExtentHeight,
				extentChange: e.ExtentHeightChange
			);
#endif // AVALONIA

		// The transcript outlives the view, so the view listens to it only while it is in the tree, as its message elements do.
#if AVALONIA
		AttachedToVisualTree += (_, _) => EnterTree();
		DetachedFromVisualTree += (_, _) => LeaveTree();
#else
		Loaded += (_, _) => EnterTree();
		Unloaded += (_, _) => LeaveTree();
#endif
	}

	/// <summary>The transcript the view shows, or <see langword="null"/> to show none.</summary>
	/// <remarks>
	/// The view holds no subscription to the transcript while it is out of the tree: it subscribes when it enters the
	/// tree and reads the messages of the transcript again then, and it drops the subscription when it leaves the tree,
	/// so a transcript that outlives its view keeps no reference to it.
	/// </remarks>
	public ChatTranscript? Transcript
	{
		get => _transcript;
		set
		{
			if (ReferenceEquals(_transcript, value))
				return;

			StopObserving();

			_transcript = value;

			_messages.Clear();
			_dirty.Clear();

			_follower.Follow();

			if (_isInTree)
				StartObserving();
		}
	}

	/// <summary>The theme the Markdown and the elements around it use.</summary>
	/// <exception cref="ArgumentNullException">The assigned theme is <see langword="null"/>.</exception>
	public MarkdownRenderTheme MarkdownTheme
	{
		get => _theme;
		set
		{
			_theme = value ?? throw new ArgumentNullException(nameof(value));
			RebuildElements();
		}
	}

	/// <summary>
	/// The options the Markdown renders with; the default shows a block at its full height and lets the text
	/// be selected, and its links are text until the options set an opener.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned options are <see langword="null"/>.</exception>
	public MarkdownRenderOptions MarkdownOptions
	{
		get => _markdownOptions;
		set
		{
			_markdownOptions = value ?? throw new ArgumentNullException(nameof(value));
			RebuildElements();
		}
	}

	/// <summary>The actions offered on every code block of an answer; the default offers copy only.</summary>
	/// <exception cref="ArgumentNullException">The assigned hooks are <see langword="null"/>.</exception>
	public ChatCodeBlockHooks CodeBlockHooks
	{
		get => _codeBlockHooks;
		set
		{
			_codeBlockHooks = value ?? throw new ArgumentNullException(nameof(value));
			RebuildElements();
		}
	}

	/// <summary>The words the view shows around the messages.</summary>
	/// <exception cref="ArgumentNullException">The assigned labels are <see langword="null"/>.</exception>
	public ChatTranscriptLabels Labels
	{
		get => _labels;
		set
		{
			_labels = value ?? throw new ArgumentNullException(nameof(value));
			RebuildElements();
		}
	}

	/// <summary>Whether the view keeps the end of the transcript in view while it grows.</summary>
	public bool IsFollowingTail => _follower.IsFollowing;

	/// <summary>
	/// The number of blocks that were rendered when they closed, which is once for each closed block in view.
	/// </summary>
	internal int ClosedBlockRenderCount { get; private set; }

	/// <summary>The number of times the block that still grows was rendered.</summary>
	internal int OpenBlockRenderCount { get; private set; }

	/// <summary>
	/// The number of times a completed message was rendered as one document, which a message that defines a footnote
	/// or a link reference needs.
	/// </summary>
	internal int WholeMessageRenderCount { get; private set; }

	/// <summary>
	/// The number of characters of open code that the view handed to the layout:
	/// the text of the block once, in as many parts as it grew.
	/// </summary>
	internal long OpenCodeCharacterCount { get; private set; }

	/// <summary>The messages whose elements exist now.</summary>
	internal IReadOnlyDictionary<ChatMessage, ChatMessageElement> RealizedElements => _realized;

	/// <summary>
	/// The number of messages in the list of the view, which are the messages of its transcript while it is in the
	/// tree.
	/// </summary>
	internal int ShownMessageCount => _messages.Count;

	/// <summary>
	/// Whether the view holds a subscription to the messages of its transcript, which it does only in the tree.
	/// </summary>
	internal bool IsObservingTranscript { get; private set; }

	/// <summary>Whether the end of the transcript is in view now.</summary>
	internal bool IsAtEnd =>
#if AVALONIA
		_scroll.Offset.Y + _scroll.Viewport.Height >= _scroll.Extent.Height - 2.0;
#else
		_scroll.VerticalOffset + _scroll.ViewportHeight >= _scroll.ExtentHeight - 2.0;
#endif

	internal MarkdownThemeResources ThemeResources => MarkdownThemeResources.Resolve(_theme);

	/// <summary>
	/// The number of times the template was applied, which stays at one while the transcript grows and scrolls.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>
	/// The part that shows the list of messages, or <see langword="null"/> while the template lacks it.
	/// </summary>
	internal ContentPresenter? MessagesHostPart { get; private set; }

#if AVALONIA
	private object MessagesContent => _scroll;
#else
	private object MessagesContent => _items;
#endif

	/// <summary>Scrolls to the end of the transcript and keeps it in view while the transcript grows.</summary>
	public void ScrollToEnd()
	{
		_follower.Follow();
		_scroll.ScrollToEnd();
	}

	/// <summary>Scrolls to the start of the transcript, as the user does by dragging the scroll bar up.</summary>
	internal void ScrollUp()
	{
#if AVALONIA
		_scroll.ScrollToHome();
#else
		_scroll.ScrollToTop();
#endif
	}

	/// <summary>
	/// Brings the elements up to date with the changes that arrived, which the view otherwise does on the next turn
	/// of the dispatcher.
	/// </summary>
	internal void FlushPendingUpdates()
	{
		_isFlushScheduled = false;

		foreach (ChatMessage message in _dirty)
		{
			if (_realized.TryGetValue(message, out ChatMessageElement? element))
				element.Refresh();
		}

		_dirty.Clear();
	}

	internal void Register(ChatMessage message, ChatMessageElement element) => _realized[message] = element;

	internal void Unregister(ChatMessage message, ChatMessageElement element)
	{
		if (_realized.TryGetValue(message, out ChatMessageElement? current) && ReferenceEquals(current, element))
			_realized.Remove(message);
	}

	internal void CountOpenCode(int characters) => OpenCodeCharacterCount += characters;

	internal void CountWholeMessageRender() => WholeMessageRenderCount++;

	internal void CountRender(bool isClosed)
	{
		if (isClosed)
			ClosedBlockRenderCount++;
		else
			OpenBlockRenderCount++;
	}

	internal void Copy(ChatCodeBlock codeBlock)
	{
		if (_codeBlockHooks.Copy is { } copy)
		{
			copy(codeBlock);
			return;
		}

#if AVALONIA
		_ = TopLevel.GetTopLevel(this)?.Clipboard?.SetValueAsync(DataFormat.Text, codeBlock.Code);
#else
		try
		{
			Clipboard.SetText(codeBlock.Code);
		}
		catch (ExternalException)
		{
			// Another process holds the clipboard, and the user can press the button again.
		}
#endif // AVALONIA
	}

	private void CountTemplate() => TemplateApplyCount++;

	// The list has one parent, so the host of an earlier template lets it go before the host of the new template takes it.
	private void AttachParts(ContentPresenter? messagesHost)
	{
		if (MessagesHostPart is not null)
			MessagesHostPart.Content = null;

		MessagesHostPart = messagesHost;

		if (messagesHost is not null)
			messagesHost.Content = MessagesContent;
	}

	private void EnterTree()
	{
		if (_isInTree)
			return;

		_isInTree = true;

		// The reader keeps the place: the items stay and the follow state is not reset, so a tab switch that leaves and enters
		// the tree again does not throw a reader who scrolled up back to the end.
		StopObserving();
		StartObserving();
	}

	private void LeaveTree()
	{
		_isInTree = false;

		StopObserving();
	}

	// Subscribes to the transcript and reads its messages, so a view that enters the tree shows what the transcript holds now.
	private void StartObserving()
	{
		if (_transcript is not { } transcript)
			return;

		transcript.MessagesChanged += HandleChanged;
		IsObservingTranscript = true;

		SyncMessages(transcript.Messages);
		ScheduleScrollToEnd();
	}

	// Appends the messages that arrived while the view was out of the tree. The items are replaced only when the shown ones are
	// no prefix of the transcript, which a clear or a new transcript causes.
	private void SyncMessages(IReadOnlyList<ChatMessage> source)
	{
		int common = 0;

		while (common < _messages.Count && common < source.Count && ReferenceEquals(_messages[common], source[common]))
			common++;

		if (common < _messages.Count)
		{
			_messages.Clear();
			_dirty.Clear();

			common = 0;
		}

		for (int index = common; index < source.Count; index++)
			_messages.Add(source[index]);
	}

	private void StopObserving()
	{
		if (_transcript is { } transcript)
			transcript.MessagesChanged -= HandleChanged;

		IsObservingTranscript = false;
	}

	private void HandleChanged(object? sender, MessagesChangedEventArgs e)
	{
		if (e.Kind == ChatTranscriptChangeKind.Cleared)
		{
			_messages.Clear();
			_dirty.Clear();

			_follower.Follow();

			return;
		}

		if (e.Message is not { } message)
			return;

		if (e.Kind == ChatTranscriptChangeKind.MessageAdded)
		{
			_messages.Add(message);

			if (message.Role == ChatRole.User)
				_follower.Follow();

			ScheduleScrollToEnd();

			return;
		}

		_dirty.Add(message);
		ScheduleFlush();
	}

	private void HandleScrollChanged(double offset, double viewport, double extent, double extentChange)
	{
		if (_follower.Update(offset, viewport, extent, extentChange))
			ScheduleScrollToEnd();
	}

	private void RebuildElements()
	{
		foreach (ChatMessageElement element in _realized.Values.ToList())
			element.Rebuild();
	}

	private void ScheduleFlush()
	{
		if (_isFlushScheduled)
			return;

		_isFlushScheduled = true;

		Post(FlushPendingUpdates);
	}

	private void ScheduleScrollToEnd()
	{
		if (_isScrollScheduled)
			return;

		_isScrollScheduled = true;

		Post(() =>
		{
			_isScrollScheduled = false;

			if (_follower.IsFollowing)
				_scroll.ScrollToEnd();
		});
	}

#if !AVALONIA
	// The list creates an element for each message in view and hands it the message as its data context, so the element needs no template.
	private sealed class MessageList : ItemsControl
	{
		protected override DependencyObject GetContainerForItemOverride() => new ChatMessageElement();

		protected override bool IsItemItsOwnContainerOverride(object item) => item is ChatMessageElement;

		protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
		{
			base.PrepareContainerForItemOverride(element, item);

			if (element is FrameworkElement container)
				container.DataContext = item;
		}
	}
#endif // !AVALONIA

	private void Post(Action action)
	{
#if AVALONIA
		Dispatcher.UIThread.Post(action, DispatcherPriority.Background);
#else
		Dispatcher.BeginInvoke(DispatcherPriority.Background, action);
#endif
	}
}
