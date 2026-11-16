using System.Text;

namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>
/// One message of a chat transcript: the text of a person, a system notice, or an answer that may still stream.
/// </summary>
/// <remarks>
/// The transcript changes a message, so a view reads it and listens to the transcript for the change.
/// The text of an assistant message is Markdown, which <see cref="Markdown"/> splits into blocks as the chunks arrive.
/// </remarks>
public sealed class ChatMessage
{
	private readonly StringBuilder _text = new();
	private readonly List<ChatToolCall> _toolCalls = [];

	private string? _textCache;

	internal ChatMessage(ChatRole role, ChatMessageState state)
	{
		Role = role;
		State = state;
	}

	/// <summary>Who wrote the message.</summary>
	public ChatRole Role { get; }

	/// <summary>How far the message has come.</summary>
	public ChatMessageState State { get; internal set; }

	/// <summary>The reason the stream failed, or <see langword="null"/> when it did not.</summary>
	public string? FailureReason { get; internal set; }

	/// <summary>The whole text that has arrived, which is Markdown for an assistant message.</summary>
	public string Text => _textCache ??= _text.ToString();

	/// <summary>The text that has arrived, split into the blocks that closed and the block that still grows.</summary>
	public StreamedMarkdown Markdown { get; } = new();

	/// <summary>The tools the message asks to run, in the order they arrived.</summary>
	public IReadOnlyList<ChatToolCall> ToolCalls => _toolCalls;

	internal void Append(string chunk)
	{
		_text.Append(chunk);
		_textCache = null;

		Markdown.Append(chunk);
	}

	/// <summary>
	/// The transcript that holds the message, or <see langword="null"/> before it joined one and after it was cleared.
	/// </summary>
	internal ChatTranscript? Owner { get; set; }

	internal void AddToolCall(ChatToolCall toolCall)
	{
		toolCall.Message = this;
		_toolCalls.Add(toolCall);
	}
}
