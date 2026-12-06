#if AVALONIA
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Nickelony.CodeKit.Chat.Avalonia.Tests;

#else
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using RoutedEventArgs = System.Windows.RoutedEventArgs;

namespace Nickelony.CodeKit.Chat.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the transcript view in its binding: that a streamed answer renders each closed block once and the open
/// block no more than once for each turn of the dispatcher, that the buttons of a code block and of a tool call
/// reach the host, that a long transcript renders the messages in view, and that the end stays in view while the answer
/// grows until the person scrolls up.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ChatTranscriptViewTests
{
	private static (ChatTranscriptView View, HostWindow Window) Show(ChatTranscript transcript, ChatCodeBlockHooks? hooks = null)
	{
		var view = new ChatTranscriptView
		{
			Width = 640.0,
			Height = 320.0,
			Transcript = transcript,
		};

		if (hooks is not null)
			view.CodeBlockHooks = hooks;

		HostWindow window = TestHost.ShowInHostWindow(view);

		Settle(window);

		return (view, window);
	}

	private static void Settle(HostWindow window)
	{
		for (int round = 0; round < 6; round++)
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
	}

	private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

	private static Button FindButton(ChatTranscriptView view, ChatMessage message, string name) =>
		view.RealizedElements[message].Buttons.First(entry => entry.Name == name).Button;

	[TestMethod]
	public void Transcript_MessagesBeforeAndAfterItIsSet_ShowAsElements()
	{
		var transcript = new ChatTranscript();

		transcript.AddMessage(ChatRole.User, "Hello");

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		transcript.AddMessage(ChatRole.System, "Notice");
		Settle(window);

		Assert.AreEqual(2, view.RealizedElements.Count);
		Assert.IsTrue(view.RealizedElements.Keys.Select(message => message.Text).Order(StringComparer.Ordinal).SequenceEqual(["Hello", "Notice"]));

		transcript.Clear();
		Settle(window);

		Assert.AreEqual(0, view.RealizedElements.Count);
	}

	[TestMethod]
	public void Transcript_TheViewLeavesTheTree_HoldsNoSubscriptionUntilItReturnsAndThenReadsTheMessagesAgain()
	{
		var transcript = new ChatTranscript();

		transcript.AddMessage(ChatRole.User, "Hello");

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		Assert.IsTrue(view.IsObservingTranscript);

		// The view leaves the tree, and a transcript that outlives it must not keep it alive through its event.
		window.Content = null;
		Settle(window);

		Assert.IsFalse(view.IsObservingTranscript);
		Assert.AreSame(transcript, view.Transcript);

		transcript.AddMessage(ChatRole.System, "While away");

		HostWindow second = TestHost.ShowInHostWindow(view);
		using HostWindow __ = second;

		Settle(second);

		Assert.IsTrue(view.IsObservingTranscript);
		Assert.IsTrue(view.RealizedElements.Keys.Select(message => message.Text).Order(StringComparer.Ordinal).SequenceEqual(["Hello", "While away"]));

		transcript.AddMessage(ChatRole.System, "Back");
		Settle(second);

		Assert.AreEqual(3, view.RealizedElements.Count);
	}

	[TestMethod]
	public void Transcript_TheViewLeavesAndReturnsAfterTheReaderScrolledUp_KeepsTheItemsAndDoesNotFollowTheEndAgain()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		for (int chunk = 0; chunk < 40; chunk++)
		{
			transcript.Append(answer, $"Paragraph number {chunk} of the answer, which is long enough to wrap in a narrow view.\n\n");
			Settle(window);
		}

		view.ScrollUp();
		Settle(window);

		Assert.IsFalse(view.IsFollowingTail, "The reader scrolled up, so the view does not follow the end.");

		window.Content = null;
		Settle(window);

		transcript.AddMessage(ChatRole.System, "Arrived while away");

		HostWindow second = TestHost.ShowInHostWindow(view);
		using HostWindow __ = second;

		Settle(second);

		Assert.IsFalse(view.IsFollowingTail, "Coming back keeps the follow state of the reader.");
		Assert.IsFalse(view.IsAtEnd);
		Assert.AreEqual(2, view.ShownMessageCount, "The message that arrived meanwhile is appended and the answer stays.");
	}

	[TestMethod]
	public void Transcript_AssignedWhileTheViewIsOutOfTheTree_IsNotObservedUntilTheViewEntersIt()
	{
		var transcript = new ChatTranscript();

		transcript.AddMessage(ChatRole.User, "Hello");

		var view = new ChatTranscriptView { Width = 640.0, Height = 320.0, Transcript = transcript };

		Assert.IsFalse(view.IsObservingTranscript);

		HostWindow window = TestHost.ShowInHostWindow(view);
		using HostWindow _ = window;

		Settle(window);

		Assert.IsTrue(view.IsObservingTranscript);
		Assert.AreEqual(1, view.RealizedElements.Count);

		view.Transcript = null;

		Assert.IsFalse(view.IsObservingTranscript);
	}

	[TestMethod]
	public void AMessageElement_IsNamedByItsRoleAndState_NotByTheTypeOfItsMessage()
	{
		var transcript = new ChatTranscript();

		ChatMessage user = transcript.AddMessage(ChatRole.User, "Hello");
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		Assert.AreEqual(ChatTranscriptLabels.Default.User, NameOf(view.RealizedElements[user]));

		Assert.AreEqual(
			$"{ChatTranscriptLabels.Default.Assistant} ({ChatTranscriptLabels.Default.Streaming})",
			NameOf(view.RealizedElements[answer])
		);

		transcript.Complete(answer);
		Settle(window);

		Assert.AreEqual(ChatTranscriptLabels.Default.Assistant, NameOf(view.RealizedElements[answer]));
	}

	private static string NameOf(ChatMessageElement element)
	{
#if AVALONIA
		return ControlAutomationPeer.CreatePeerForElement(element).GetName();
#else
		return UIElementAutomationPeer.CreatePeerForElement(element).GetName();
#endif // AVALONIA
	}

	[TestMethod]
	public void Streaming_TwoThousandChunksInOneTurn_RendersEachClosedBlockOnceAndTheOpenBlockOnce()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		for (int chunk = 0; chunk < 2_000; chunk++)
			transcript.Append(answer, chunk % 20 == 19 ? "end of paragraph.\n\n" : $"word{chunk} ");

		Settle(window);

		Assert.AreEqual(99, answer.Markdown.ClosedBlocks.Count);
		Assert.AreEqual(99, view.ClosedBlockRenderCount);
		Assert.AreEqual(1, view.OpenBlockRenderCount, "The open block renders once for the turn, not once for each of the 2,000 chunks.");

		transcript.Complete(answer);
		Settle(window);

		Assert.AreEqual(100, view.ClosedBlockRenderCount);
	}

	[TestMethod]
	public void Streaming_AFlushAfterEveryChunk_RendersTheOpenBlockAgainAndNoClosedBlock()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		for (int chunk = 0; chunk < 200; chunk++)
		{
			transcript.Append(answer, chunk % 10 == 9 ? "end.\n\n" : $"w{chunk} ");
			view.FlushPendingUpdates();
		}

		Assert.AreEqual(19, answer.Markdown.ClosedBlocks.Count);
		Assert.AreEqual(19, view.ClosedBlockRenderCount, "A closed block renders when it closes and never again.");
		Assert.IsLessThanOrEqualTo(200, view.OpenBlockRenderCount);
	}

	[TestMethod]
	[DataRow("A fact[^1].\n\n[^1]: The source.\n", DisplayName = "Footnote")]
	[DataRow("See [the docs][d].\n\n[d]: https://example.com\n", DisplayName = "LinkReference")]
	public void Streaming_ACompletedMessageThatDefinesAReference_RendersOnceAsOneDocument(string text)
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		foreach (char character in text)
		{
			transcript.Append(answer, character.ToString());
			view.FlushPendingUpdates();
		}

		Assert.AreEqual(0, view.WholeMessageRenderCount, "A message that still streams renders block by block.");

		transcript.Complete(answer);
		Settle(window);

		Assert.AreEqual(1, view.WholeMessageRenderCount);

		view.FlushPendingUpdates();
		Settle(window);

		Assert.AreEqual(1, view.WholeMessageRenderCount, "A refresh of the completed message does not render it again.");
	}

	[TestMethod]
	public void Streaming_ACompletedMessageThatDefinesNothing_RendersBlockByBlock()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		transcript.Append(answer, "First [x] paragraph.\n\nSecond paragraph.\n");
		transcript.Complete(answer);
		Settle(window);

		Assert.AreEqual(0, view.WholeMessageRenderCount);
		Assert.AreEqual(2, view.ClosedBlockRenderCount);
	}

	[TestMethod]
	public void Streaming_AFenceThatNeverCloses_HandsTheLayoutEachCharacterOfTheCodeOnce_AndShowsTheWholeCode()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		transcript.Append(answer, "Here is the file:\n\n```lua\n");
		view.FlushPendingUpdates();

		for (int line = 0; line < 3_000; line++)
		{
			transcript.Append(answer, line % 7 == 6 ? $"\n  print({line}) -- indented\n\n" : $"print({line})\n");
			view.FlushPendingUpdates();
		}

		transcript.Append(answer, "tail");
		view.FlushPendingUpdates();

		string code = answer.Markdown.OpenBlock!.Text;

		Assert.AreEqual(StreamedMarkdownBlockKind.Code, answer.Markdown.OpenBlock.Kind);
		Assert.AreEqual(1, view.ClosedBlockRenderCount, "Only the paragraph before the fence is closed.");
		Assert.AreEqual(1, view.OpenBlockRenderCount, "The element of the open block is built once, and the text that arrives is added to it.");
		Assert.AreEqual(code.Length, view.OpenCodeCharacterCount, "Each character of the code reached the layout once.");
		Assert.AreEqual(code, view.RealizedElements[answer].OpenCodeText, "The block shows the whole code, as the copy of the block has it.");

		transcript.Complete(answer);
		Settle(window);

		Assert.AreEqual(2, view.ClosedBlockRenderCount, "The closed code block replaces the open one.");
		Assert.AreEqual(1, view.OpenBlockRenderCount);
	}

	[TestMethod]
	public void CodeBlock_TheButtonsOfAClosedBlock_CallTheHooksWithTheCode()
	{
		List<string> calls = [];

		var hooks = new ChatCodeBlockHooks
		{
			Copy = block => calls.Add($"copy:{block.Language}:{block.Code}"),
			Insert = block => calls.Add($"insert:{block.Code}"),
			Propose = block => calls.Add($"propose:{block.Code}"),
		};

		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript, hooks);
		using HostWindow _ = window;

		transcript.Append(answer, "Try this:\n\n```lua\nprint(1)\n```\n\nDone.");
		transcript.Complete(answer);
		Settle(window);

		Click(FindButton(view, answer, "copy"));
		Click(FindButton(view, answer, "insert"));
		Click(FindButton(view, answer, "propose"));

		Assert.AreSequenceEqual(["copy:lua:print(1)", "insert:print(1)", "propose:print(1)"], [.. calls]);
	}

	[TestMethod]
	public void CodeBlock_WithoutInsertAndProposeHooks_OffersOnlyCopy()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		transcript.Append(answer, "```\ncode\n```\n");
		transcript.Complete(answer);
		Settle(window);

		Assert.AreSequenceEqual(["stop", "copy"], [.. view.RealizedElements[answer].Buttons.Select(entry => entry.Name)]);
	}

	[TestMethod]
	public void ToolCall_ApproveAndDenyButtons_DecideTheCallsAndTellTheHost()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		List<string> decisions = [];

		transcript.ToolCallDecided += (_, e) => decisions.Add($"{e.ToolCall.Name}:{e.ToolCall.State}");

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		ChatToolCall first = transcript.AddToolCall(message: answer, id: "t1", name: "write_file", arguments: "{}", requiresApproval: true);
		ChatToolCall second = transcript.AddToolCall(message: answer, id: "t2", name: "delete_file", arguments: "{}", requiresApproval: true);

		view.FlushPendingUpdates();

		Click(FindButton(view, answer, "approve"));
		view.FlushPendingUpdates();

		Assert.AreEqual(ChatToolCallState.Approved, first.State);
		Assert.AreEqual(ChatToolCallState.AwaitingApproval, second.State);

		Click(FindButton(view, answer, "deny"));

		Assert.AreEqual(ChatToolCallState.Denied, second.State);
		Assert.AreSequenceEqual(["write_file:Approved", "delete_file:Denied"], [.. decisions]);
	}

	[TestMethod]
	public void StopButton_WhileAnswerStreams_RequestsTheCancel()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		int requests = 0;

		transcript.CancelRequested += (_, _) => requests++;

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		Click(FindButton(view, answer, "stop"));

		Assert.AreEqual(1, requests);
	}

	[TestMethod]
	public void Transcript_ALongOne_RendersOnlyTheMessagesInView()
	{
		var transcript = new ChatTranscript();

		for (int index = 0; index < 600; index++)
			transcript.AddMessage(index % 2 == 0 ? ChatRole.User : ChatRole.System, $"Message number {index}");

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		Assert.IsGreaterThan(0, view.RealizedElements.Count);
		Assert.IsLessThan(100, view.RealizedElements.Count);
	}

	[TestMethod]
	public void Streaming_AnAnswerLongerThanTheView_KeepsTheEndInViewUntilThePersonScrollsUp()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		for (int chunk = 0; chunk < 40; chunk++)
		{
			transcript.Append(answer, $"Paragraph number {chunk} of the answer, which is long enough to wrap in a narrow view.\n\n");
			Settle(window);
		}

		Assert.IsTrue(view.IsFollowingTail);
		Assert.IsTrue(view.IsAtEnd, "The end of the answer is in view.");

		view.ScrollUp();
		Settle(window);

		Assert.IsFalse(view.IsFollowingTail);

		for (int chunk = 40; chunk < 50; chunk++)
		{
			transcript.Append(answer, $"Paragraph number {chunk} of the answer, which is long enough to wrap in a narrow view.\n\n");
			Settle(window);
		}

		Assert.IsFalse(view.IsAtEnd, "A growing answer leaves the view where the person put it.");

		view.ScrollToEnd();
		Settle(window);

		Assert.IsTrue(view.IsFollowingTail);
		Assert.IsTrue(view.IsAtEnd);
	}

	[TestMethod]
	public void Members_NullAssignments_Throw()
	{
		var view = new ChatTranscriptView();

		Assert.ThrowsExactly<ArgumentNullException>(() => view.MarkdownTheme = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => view.MarkdownOptions = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => view.CodeBlockHooks = null!);
		Assert.ThrowsExactly<ArgumentNullException>(() => view.Labels = null!);
	}
}
