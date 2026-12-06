namespace Nickelony.CodeKit.Chat;

/// <summary>
/// The model of a conversation that grows while an answer streams: messages, their roles, streamed chunks,
/// tool calls and a cancel.
/// </summary>
/// <remarks>
/// <para>
/// The host owns the conversation: it adds the messages,
/// appends each chunk the agent streams, and answers a tool call after the user approved it. The user acts
/// through a view, which calls <see cref="Approve"/>, <see cref="Deny"/> and <see cref="RequestCancel"/>
/// and which the host hears as <see cref="ToolCallDecided"/> and <see cref="CancelRequested"/>. Every change raises
/// <see cref="MessagesChanged"/> with the part that changed, so a view renders the part and no other.
/// </para>
/// <para>
/// The transcript has no thread of its own and takes no lock: the host calls it and listens to it on the thread
/// of the view. A message that is not streaming takes no more chunks, so the host stops its stream before it cancels
/// the message.
/// </para>
/// </remarks>
public sealed class ChatTranscript
{
	private readonly List<ChatMessage> _messages = [];

	/// <summary>Raised after the messages of the transcript or one of them changed, with what changed.</summary>
	public event EventHandler<MessagesChangedEventArgs>? MessagesChanged;

	/// <summary>
	/// Raised when the user asks to stop the answer that streams, so the host cancels its stream
	/// and then calls <see cref="Cancel"/>.
	/// </summary>
	public event EventHandler? CancelRequested;

	/// <summary>Raised after the user approved or denied a tool call.</summary>
	public event EventHandler<ToolCallDecidedEventArgs>? ToolCallDecided;

	/// <summary>The messages in the order they were added.</summary>
	public IReadOnlyList<ChatMessage> Messages => _messages;

	/// <summary>The message that streams now, or <see langword="null"/> when none does.</summary>
	public ChatMessage? StreamingMessage => _messages.LastOrDefault(message => message.State == ChatMessageState.Streaming);

	/// <summary>Adds a complete message.</summary>
	/// <param name="role">Who wrote the message.</param>
	/// <param name="text">The text of the message.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public ChatMessage AddMessage(ChatRole role, string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		var message = new ChatMessage(role, ChatMessageState.Completed);

		message.Append(text);
		message.Markdown.Complete();

		return Add(message);
	}

	/// <summary>
	/// Adds an empty assistant message that the host fills with <see cref="Append"/> while the answer streams.
	/// </summary>
	/// <returns>The message, whose state is <see cref="ChatMessageState.Streaming"/>.</returns>
	/// <exception cref="InvalidOperationException">Another message still streams.</exception>
	public ChatMessage BeginAnswer()
	{
		if (StreamingMessage is not null)
			throw new InvalidOperationException("An answer still streams. Complete or cancel it first.");

		return Add(new ChatMessage(ChatRole.Assistant, ChatMessageState.Streaming));
	}

	/// <summary>Appends the next chunk of a streaming message.</summary>
	/// <param name="message">The message that streams.</param>
	/// <param name="chunk">The chunk, which may end anywhere.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="chunk"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The message is not streaming, or it belongs to another transcript.
	/// </exception>
	public void Append(ChatMessage message, string chunk)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(chunk);

		ValidateStreaming(message);

		if (chunk.Length == 0)
			return;

		message.Append(chunk);

		Raise(ChatTranscriptChangeKind.TextAppended, message);
	}

	/// <summary>Ends a streaming message, so its last block closes.</summary>
	/// <param name="message">The message that streams.</param>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The message is not streaming, or it belongs to another transcript.
	/// </exception>
	public void Complete(ChatMessage message)
	{
		ArgumentNullException.ThrowIfNull(message);
		Finish(message, ChatMessageState.Completed, failureReason: null);
	}

	/// <summary>Ends a streaming message that failed, so it keeps the text that arrived and shows the reason.</summary>
	/// <param name="message">The message that streams.</param>
	/// <param name="reason">What went wrong, in words for the user.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/> or <paramref name="reason"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The message is not streaming, or it belongs to another transcript.
	/// </exception>
	/// <remarks>
	/// Every call of the message that is not completed, failed or denied becomes <see cref="ChatToolCallState.Canceled"/>,
	/// an approved call that the host has not started included, and each raises <see cref="MessagesChanged"/>.
	/// </remarks>
	public void Fail(ChatMessage message, string reason)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(reason);

		Finish(message, ChatMessageState.Failed, reason);
	}

	/// <summary>Ends a streaming message that the user stopped, so it keeps the text that arrived.</summary>
	/// <param name="message">The message that streams.</param>
	/// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The message is not streaming, or it belongs to another transcript.
	/// </exception>
	/// <remarks>
	/// Every call of the message that is not completed, failed or denied becomes <see cref="ChatToolCallState.Canceled"/>,
	/// an approved call that the host has not started included, and each raises <see cref="MessagesChanged"/>.
	/// </remarks>
	public void Cancel(ChatMessage message)
	{
		ArgumentNullException.ThrowIfNull(message);
		Finish(message, ChatMessageState.Canceled, failureReason: null);
	}

	/// <summary>Adds a tool call to a message.</summary>
	/// <param name="message">The assistant message that asks for the tool.</param>
	/// <param name="id">The id the assistant gave the call.</param>
	/// <param name="name">The name of the tool.</param>
	/// <param name="arguments">The arguments of the call as the assistant wrote them.</param>
	/// <param name="requiresApproval">Whether the user must approve the call before the host runs it.</param>
	/// <returns>
	/// The call, awaiting approval when <paramref name="requiresApproval"/> is <see langword="true"/>
	/// and approved otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="message"/>, <paramref name="id"/>, <paramref name="name"/> or <paramref name="arguments"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The message belongs to another transcript.</exception>
	public ChatToolCall AddToolCall(ChatMessage message, string id, string name, string arguments, bool requiresApproval)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentNullException.ThrowIfNull(id);
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(arguments);

		ValidateOwned(message);

		var toolCall = new ChatToolCall(
			id,
			name,
			arguments,
			state: requiresApproval ? ChatToolCallState.AwaitingApproval : ChatToolCallState.Approved
		);

		message.AddToolCall(toolCall);
		Raise(ChatTranscriptChangeKind.ToolCallAdded, message, toolCall);

		return toolCall;
	}

	/// <summary>
	/// Moves a tool call on: the host starts it, finishes it with a result or fails it with an error.
	/// </summary>
	/// <param name="toolCall">The call.</param>
	/// <param name="state">The new state.</param>
	/// <param name="result">The result or the error, or <see langword="null"/> to keep the result it has.</param>
	/// <exception cref="ArgumentNullException"><paramref name="toolCall"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The call belongs to no message of this transcript.</exception>
	/// <remarks>
	/// The host moves an approved call to <see cref="ChatToolCallState.Running"/>, and a running call to
	/// <see cref="ChatToolCallState.Completed"/> or <see cref="ChatToolCallState.Failed"/>. The states
	/// <see cref="ChatToolCallState.AwaitingApproval"/>, <see cref="ChatToolCallState.Approved"/> and
	/// <see cref="ChatToolCallState.Denied"/> belong to <see cref="AddToolCall"/>, <see cref="Approve"/> and
	/// <see cref="Deny"/>: setting one here raises <see cref="ChatTranscriptChangeKind.ToolCallChanged"/> and no
	/// <see cref="ToolCallDecided"/>. A <see langword="null"/> <paramref name="result"/> keeps the result the call has.
	/// The transcript does not check the move, so a host keeps to the sequence above.
	/// </remarks>
	public void SetToolCallState(ChatToolCall toolCall, ChatToolCallState state, string? result = null)
	{
		ArgumentNullException.ThrowIfNull(toolCall);

		ChatMessage message = FindOwner(toolCall);

		toolCall.State = state;

		if (result is not null)
			toolCall.Result = result;

		Raise(ChatTranscriptChangeKind.ToolCallChanged, message, toolCall);
	}

	/// <summary>Records that the user approved a call that waited for it, and tells the host.</summary>
	/// <param name="toolCall">The call.</param>
	/// <exception cref="ArgumentNullException"><paramref name="toolCall"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The call does not wait for approval, or it belongs to no message of this transcript.
	/// </exception>
	public void Approve(ChatToolCall toolCall)
	{
		ArgumentNullException.ThrowIfNull(toolCall);
		Decide(toolCall, ChatToolCallState.Approved);
	}

	/// <summary>Records that the user denied a call that waited for it, and tells the host.</summary>
	/// <param name="toolCall">The call.</param>
	/// <exception cref="ArgumentNullException"><paramref name="toolCall"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The call does not wait for approval, or it belongs to no message of this transcript.
	/// </exception>
	public void Deny(ChatToolCall toolCall)
	{
		ArgumentNullException.ThrowIfNull(toolCall);
		Decide(toolCall, ChatToolCallState.Denied);
	}

	/// <summary>Asks the host to stop the answer that streams, when one does.</summary>
	/// <remarks>
	/// The transcript changes nothing: the host cancels its stream and then calls <see cref="Cancel"/> for the message.
	/// </remarks>
	public void RequestCancel()
	{
		if (StreamingMessage is not null)
			CancelRequested?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Removes every message.</summary>
	/// <exception cref="InvalidOperationException">A message still streams.</exception>
	/// <remarks>
	/// A message that streams when the transcript clears would belong to no transcript, so the host's next
	/// chunk would fail. The host stops its stream and calls <see cref="Cancel"/> first.
	/// </remarks>
	public void Clear()
	{
		if (StreamingMessage is not null)
			throw new InvalidOperationException("An answer still streams. Complete or cancel it first.");

		foreach (ChatMessage message in _messages)
			message.Owner = null;

		_messages.Clear();

		Raise(ChatTranscriptChangeKind.Cleared, message: null);
	}

	private ChatMessage Add(ChatMessage message)
	{
		message.Owner = this;
		_messages.Add(message);

		Raise(ChatTranscriptChangeKind.MessageAdded, message);

		return message;
	}

	private void Finish(ChatMessage message, ChatMessageState state, string? failureReason)
	{
		ValidateStreaming(message);

		message.Markdown.Complete();

		message.State = state;
		message.FailureReason = failureReason;

		// A call that was not decided, not started or not finished cannot go on once its answer ended, and a view hears each call it ended.
		if (state != ChatMessageState.Completed)
		{
			ChatToolCall[] unfinished =
			[
				.. message.ToolCalls.Where(call =>
					call.State is ChatToolCallState.AwaitingApproval or ChatToolCallState.Approved or ChatToolCallState.Running
				),
			];

			foreach (ChatToolCall call in unfinished)
				call.State = ChatToolCallState.Canceled;

			foreach (ChatToolCall call in unfinished)
				Raise(ChatTranscriptChangeKind.ToolCallChanged, message, call);
		}

		Raise(ChatTranscriptChangeKind.MessageStateChanged, message);
	}

	private void Decide(ChatToolCall toolCall, ChatToolCallState state)
	{
		ChatMessage message = FindOwner(toolCall);

		if (toolCall.State != ChatToolCallState.AwaitingApproval)
			throw new InvalidOperationException($"The call '{toolCall.Name}' does not wait for approval.");

		toolCall.State = state;

		Raise(ChatTranscriptChangeKind.ToolCallChanged, message, toolCall);
		ToolCallDecided?.Invoke(this, new ToolCallDecidedEventArgs(toolCall));
	}

	private ChatMessage FindOwner(ChatToolCall toolCall)
	{
		return toolCall.Message is { } message && message.Owner == this
			? message
			: throw new InvalidOperationException("The call belongs to no message of this transcript.");
	}

	private void ValidateOwned(ChatMessage message)
	{
		if (message.Owner != this)
			throw new InvalidOperationException("The message belongs to another transcript.");
	}

	private void ValidateStreaming(ChatMessage message)
	{
		ValidateOwned(message);

		if (message.State != ChatMessageState.Streaming)
			throw new InvalidOperationException("The message is not streaming.");
	}

	private void Raise(ChatTranscriptChangeKind kind, ChatMessage? message, ChatToolCall? toolCall = null) =>
		MessagesChanged?.Invoke(this, new MessagesChangedEventArgs(kind, message, toolCall));
}
