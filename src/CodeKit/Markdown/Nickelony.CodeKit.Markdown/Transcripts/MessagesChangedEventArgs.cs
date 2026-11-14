namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Describes one change of a chat transcript, so a view updates the element it changed and no other.</summary>
public sealed class MessagesChangedEventArgs : EventArgs
{
	internal MessagesChangedEventArgs(ChatTranscriptChangeKind kind, ChatMessage? message, ChatToolCall? toolCall)
	{
		Kind = kind;
		Message = message;
		ToolCall = toolCall;
	}

	/// <summary>What the change did.</summary>
	public ChatTranscriptChangeKind Kind { get; }

	/// <summary>The message the change concerns, or <see langword="null"/> when every message was removed.</summary>
	public ChatMessage? Message { get; }

	/// <summary>The tool call the change concerns, or <see langword="null"/> when it concerns no tool call.</summary>
	public ChatToolCall? ToolCall { get; }
}
