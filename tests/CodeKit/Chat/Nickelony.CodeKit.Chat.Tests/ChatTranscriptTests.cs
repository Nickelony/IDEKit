namespace Nickelony.CodeKit.Chat.Tests;

/// <summary>
/// Covers the model of a conversation that grows while an answer streams: the messages and their states,
/// the changes a view hears, the tool calls with their approval, and the request to cancel.
/// </summary>
[TestClass]
public sealed class ChatTranscriptTests
{
	private static List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> Record(ChatTranscript transcript)
	{
		List<(ChatTranscriptChangeKind, ChatMessage?)> changes = [];

		transcript.MessagesChanged += (object? _, MessagesChangedEventArgs e) => changes.Add((e.Kind, e.Message));

		return changes;
	}

	[TestMethod]
	public void AddMessage_AUserMessage_IsCompleteAndAnnounced()
	{
		var transcript = new ChatTranscript();
		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		ChatMessage message = transcript.AddMessage(ChatRole.User, "Hello");

		Assert.AreEqual(ChatRole.User, message.Role);
		Assert.AreEqual(ChatMessageState.Completed, message.State);
		Assert.AreEqual("Hello", message.Text);
		Assert.AreSequenceEqual([message], [.. transcript.Messages]);
		Assert.AreSequenceEqual([(ChatTranscriptChangeKind.MessageAdded, (ChatMessage?)message)], [.. changes]);
		Assert.IsNull(transcript.StreamingMessage);
	}

	[TestMethod]
	public void BeginAnswer_ThenAppend_GrowsTheMessageAndAnnouncesEachChunk()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		transcript.Append(answer, "Hello ");
		transcript.Append(answer, "world.\n\nNext");

		Assert.AreEqual(ChatRole.Assistant, answer.Role);
		Assert.AreEqual(ChatMessageState.Streaming, answer.State);
		Assert.AreSame(answer, transcript.StreamingMessage);
		Assert.AreEqual("Hello world.\n\nNext", answer.Text);
		Assert.AreEqual("Next", answer.Markdown.OpenBlock!.Text);

		Assert.AreSequenceEqual(
			[(ChatTranscriptChangeKind.TextAppended, (ChatMessage?)answer), (ChatTranscriptChangeKind.TextAppended, answer)],
			[.. changes]
		);
	}

	[TestMethod]
	public void Append_AnEmptyChunk_AnnouncesNothing()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		transcript.Append(answer, string.Empty);

		Assert.IsEmpty(changes);
	}

	[TestMethod]
	public void Complete_ClosesTheLastBlockAndEndsTheStream()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		transcript.Append(answer, "Only paragraph.");
		transcript.Complete(answer);

		Assert.AreEqual(ChatMessageState.Completed, answer.State);
		Assert.HasCount(1, answer.Markdown.ClosedBlocks);
		Assert.IsNull(answer.Markdown.OpenBlock);
		Assert.IsNull(transcript.StreamingMessage);
		Assert.ThrowsExactly<InvalidOperationException>(() => transcript.Append(answer, "late"));
		Assert.ThrowsExactly<InvalidOperationException>(() => transcript.Complete(answer));
	}

	[TestMethod]
	public void Cancel_KeepsTheTextAndCancelsTheCallsThatCouldNotFinish()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		transcript.Append(answer, "Partial");

		ChatToolCall waiting = transcript.AddToolCall(message: answer, id: "t1", name: "read_file", arguments: "{}", requiresApproval: true);
		ChatToolCall done = transcript.AddToolCall(message: answer, id: "t2", name: "list", arguments: "{}", requiresApproval: false);
		ChatToolCall approved = transcript.AddToolCall(message: answer, id: "t3", name: "stat", arguments: "{}", requiresApproval: false);

		transcript.SetToolCallState(done, ChatToolCallState.Completed, "ok");
		transcript.Cancel(answer);

		Assert.AreEqual(ChatMessageState.Canceled, answer.State);
		Assert.AreEqual("Partial", answer.Text);
		Assert.AreEqual(ChatToolCallState.Canceled, waiting.State);
		Assert.AreEqual(ChatToolCallState.Completed, done.State);
		Assert.AreEqual(ChatToolCallState.Canceled, approved.State);
	}

	[TestMethod]
	public void Fail_CancelsAnApprovedCallThatTheHostHasNotStarted_AndKeepsTheOnesThatEnded()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		ChatToolCall approved = transcript.AddToolCall(message: answer, id: "t1", name: "list", arguments: "{}", requiresApproval: false);
		ChatToolCall denied = transcript.AddToolCall(message: answer, id: "t2", name: "read_file", arguments: "{}", requiresApproval: true);
		ChatToolCall failed = transcript.AddToolCall(message: answer, id: "t3", name: "stat", arguments: "{}", requiresApproval: false);

		transcript.Deny(denied);
		transcript.SetToolCallState(failed, ChatToolCallState.Failed, "no such file");
		transcript.Fail(answer, "The connection dropped.");

		Assert.AreEqual(ChatToolCallState.Canceled, approved.State);
		Assert.AreEqual(ChatToolCallState.Denied, denied.State);
		Assert.AreEqual(ChatToolCallState.Failed, failed.State);
	}

	[TestMethod]
	public void Cancel_AnnouncesEachCallThatItCanceled_BeforeTheStateOfTheMessage()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		ChatToolCall waiting = transcript.AddToolCall(message: answer, id: "t1", name: "read_file", arguments: "{}", requiresApproval: true);
		ChatToolCall running = transcript.AddToolCall(message: answer, id: "t2", name: "list", arguments: "{}", requiresApproval: false);
		ChatToolCall done = transcript.AddToolCall(message: answer, id: "t3", name: "stat", arguments: "{}", requiresApproval: false);
		ChatToolCall approved = transcript.AddToolCall(message: answer, id: "t4", name: "find", arguments: "{}", requiresApproval: false);

		transcript.SetToolCallState(running, ChatToolCallState.Running);
		transcript.SetToolCallState(done, ChatToolCallState.Completed, "ok");

		List<(ChatTranscriptChangeKind Kind, ChatToolCall? ToolCall)> changes = [];

		transcript.MessagesChanged += (object? _, MessagesChangedEventArgs e) => changes.Add((e.Kind, e.ToolCall));

		transcript.Cancel(answer);

		Assert.AreSequenceEqual(
			[
				(ChatTranscriptChangeKind.ToolCallChanged, (ChatToolCall?)waiting),
				(ChatTranscriptChangeKind.ToolCallChanged, (ChatToolCall?)running),
				(ChatTranscriptChangeKind.ToolCallChanged, (ChatToolCall?)approved),
				(ChatTranscriptChangeKind.MessageStateChanged, null),
			],

			[.. changes]
		);
	}

	[TestMethod]
	public void Complete_RaisesNoToolCallChange()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		transcript.AddToolCall(message: answer, id: "t1", name: "list", arguments: "{}", requiresApproval: false);

		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		transcript.Complete(answer);

		Assert.AreSequenceEqual([(ChatTranscriptChangeKind.MessageStateChanged, (ChatMessage?)answer)], [.. changes]);
	}

	[TestMethod]
	public void Fail_KeepsTheTextAndTheReason()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		transcript.Append(answer, "Partial");
		transcript.Fail(answer, "The connection dropped.");

		Assert.AreEqual(ChatMessageState.Failed, answer.State);
		Assert.AreEqual("The connection dropped.", answer.FailureReason);
		Assert.AreEqual("Partial", answer.Text);
	}

	[TestMethod]
	public void BeginAnswer_WhileAnotherAnswerStreams_Throws()
	{
		var transcript = new ChatTranscript();

		transcript.BeginAnswer();

		Assert.ThrowsExactly<InvalidOperationException>(transcript.BeginAnswer);
	}

	[TestMethod]
	public void Append_AMessageOfAnotherTranscript_Throws()
	{
		var other = new ChatTranscript();
		ChatMessage foreign = other.BeginAnswer();

		Assert.ThrowsExactly<InvalidOperationException>(() => new ChatTranscript().Append(foreign, "x"));
	}

	[TestMethod]
	public void AddToolCall_ThatNeedsApproval_WaitsAndAnApprovedOneDoesNot()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		ChatToolCall waiting = transcript.AddToolCall(
			message: answer,
			id: "t1",
			name: "write_file",
			arguments: "{\"path\":\"a\"}",
			requiresApproval: true
		);

		ChatToolCall free = transcript.AddToolCall(message: answer, id: "t2", name: "read_file", arguments: "{}", requiresApproval: false);

		Assert.AreEqual(ChatToolCallState.AwaitingApproval, waiting.State);
		Assert.AreEqual(ChatToolCallState.Approved, free.State);
		Assert.AreEqual("write_file", waiting.Name);
		Assert.AreEqual("{\"path\":\"a\"}", waiting.Arguments);
		Assert.AreSequenceEqual([waiting, free], [.. answer.ToolCalls]);
		Assert.AreEqual(2, changes.Count(change => change.Kind == ChatTranscriptChangeKind.ToolCallAdded));
	}

	[TestMethod]
	public void ApproveAndDeny_RecordTheDecisionAndTellTheHost()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();

		ChatToolCall first = transcript.AddToolCall(message: answer, id: "t1", name: "a", arguments: "{}", requiresApproval: true);
		ChatToolCall second = transcript.AddToolCall(message: answer, id: "t2", name: "b", arguments: "{}", requiresApproval: true);

		List<(string Name, ChatToolCallState State)> decisions = [];

		transcript.ToolCallDecided += (object? _, ToolCallDecidedEventArgs e) => decisions.Add((e.ToolCall.Name, e.ToolCall.State));

		transcript.Approve(first);
		transcript.Deny(second);

		Assert.AreSequenceEqual([("a", ChatToolCallState.Approved), ("b", ChatToolCallState.Denied)], [.. decisions]);
		Assert.ThrowsExactly<InvalidOperationException>(() => transcript.Approve(first));
	}

	[TestMethod]
	public void SetToolCallState_TheHostMovesTheCallOnAndKeepsTheResultItHas()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		ChatToolCall call = transcript.AddToolCall(message: answer, id: "t1", name: "a", arguments: "{}", requiresApproval: false);

		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		transcript.SetToolCallState(call, ChatToolCallState.Running);
		transcript.SetToolCallState(call, ChatToolCallState.Completed, "42");
		transcript.SetToolCallState(call, ChatToolCallState.Failed);

		Assert.AreEqual("42", call.Result);
		Assert.AreEqual(ChatToolCallState.Failed, call.State);
		Assert.AreEqual(3, changes.Count(change => change.Kind == ChatTranscriptChangeKind.ToolCallChanged));
	}

	[TestMethod]
	public void RequestCancel_WhileAnAnswerStreams_RaisesCancelRequestedAndChangesNothing()
	{
		var transcript = new ChatTranscript();

		ChatMessage answer = transcript.BeginAnswer();
		int requests = 0;

		transcript.CancelRequested += (_, _) => requests++;

		transcript.RequestCancel();

		Assert.AreEqual(1, requests);
		Assert.AreEqual(ChatMessageState.Streaming, answer.State);

		transcript.Cancel(answer);
		transcript.RequestCancel();

		Assert.AreEqual(1, requests);
	}

	[TestMethod]
	public void Clear_RemovesEveryMessageAndReleasesThem()
	{
		var transcript = new ChatTranscript();

		ChatMessage message = transcript.AddMessage(ChatRole.System, "Notice");
		List<(ChatTranscriptChangeKind Kind, ChatMessage? Message)> changes = Record(transcript);

		transcript.Clear();

		Assert.IsEmpty(transcript.Messages);
		Assert.AreSequenceEqual([(ChatTranscriptChangeKind.Cleared, (ChatMessage?)null)], [.. changes]);

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			transcript.AddToolCall(message, id: "t", name: "n", arguments: "{}", requiresApproval: false)
		);
	}

	[TestMethod]
	public void Clear_WhileAMessageStreams_Throws_AndWorksOnceTheMessageEnded()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		transcript.Append(answer, "Partial");

		Assert.ThrowsExactly<InvalidOperationException>(transcript.Clear);
		Assert.AreSequenceEqual([answer], [.. transcript.Messages]);

		transcript.Append(answer, " and more");
		transcript.Cancel(answer);
		transcript.Clear();

		Assert.IsEmpty(transcript.Messages);
	}

	[TestMethod]
	public void CodeBlockHooks_AreOptionalAndTheBlockCarriesItsMessageLanguageAndCode()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();
		var block = new ChatCodeBlock(answer, "lua", "print(1)");
		ChatCodeBlock? inserted = null;

		var hooks = new ChatCodeBlockHooks { Insert = code => inserted = code };

		hooks.Insert(block);

		Assert.AreSame(answer, inserted!.Message);
		Assert.AreEqual("lua", inserted.Language);
		Assert.AreEqual("print(1)", inserted.Code);
		Assert.IsNull(new ChatCodeBlockHooks().Copy);
		Assert.IsNull(new ChatCodeBlockHooks().Propose);
	}

	[TestMethod]
	public void Members_NullArguments_Throw()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.AddMessage(ChatRole.User, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.Append(null!, "x"));
		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.Append(answer, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.Fail(answer, null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			transcript.AddToolCall(message: answer, id: null!, name: "n", arguments: "{}", requiresApproval: true)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.Approve(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => transcript.SetToolCallState(null!, ChatToolCallState.Running));
	}

	[TestMethod]
	public void AppendingTwoThousandChunks_ClosesBlocksOnceAndKeepsTheTextWhole()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();
		var expected = new System.Text.StringBuilder();

		for (int chunk = 0; chunk < 2_000; chunk++)
		{
			string text = chunk % 20 == 19 ? "end.\n\n" : $"w{chunk} ";

			transcript.Append(answer, text);
			expected.Append(text);
		}

		transcript.Complete(answer);

		Assert.AreEqual(expected.ToString(), answer.Text);
		Assert.HasCount(100, answer.Markdown.ClosedBlocks);
	}
}
