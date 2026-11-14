namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>A tool that the assistant asks to run, with the approval of the person and the result.</summary>
/// <remarks>
/// The transcript changes the state and the result, so a view reads them and listens to the transcript for the change.
/// </remarks>
public sealed class ChatToolCall
{
	internal ChatToolCall(string id, string name, string arguments, ChatToolCallState state)
	{
		Id = id;
		Name = name;
		Arguments = arguments;
		State = state;
	}

	/// <summary>The message that asks for the tool, or <see langword="null"/> before it joined one.</summary>
	internal ChatMessage? Message { get; set; }

	/// <summary>The id the assistant gave the call, which the host matches the result to.</summary>
	public string Id { get; }

	/// <summary>The name of the tool.</summary>
	public string Name { get; }

	/// <summary>The arguments of the call as the assistant wrote them, usually JSON text.</summary>
	public string Arguments { get; }

	/// <summary>Where the call stands.</summary>
	public ChatToolCallState State { get; internal set; }

	/// <summary>The result of the call, or the error when it failed; empty until the call ends.</summary>
	public string Result { get; internal set; } = string.Empty;
}
