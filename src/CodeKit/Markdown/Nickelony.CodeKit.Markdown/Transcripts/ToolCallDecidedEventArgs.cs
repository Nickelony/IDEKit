namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Carries the tool call that the person approved or denied.</summary>
public sealed class ToolCallDecidedEventArgs : EventArgs
{
	internal ToolCallDecidedEventArgs(ChatToolCall toolCall) => ToolCall = toolCall;

	/// <summary>
	/// The call, whose <see cref="ChatToolCall.State"/> is <see cref="ChatToolCallState.Approved"/>
	/// or <see cref="ChatToolCallState.Denied"/>.
	/// </summary>
	public ChatToolCall ToolCall { get; }
}
