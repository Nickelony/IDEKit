namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Says how far a message of a chat transcript has come.</summary>
public enum ChatMessageState
{
	/// <summary>The message is complete.</summary>
	Completed = 0,

	/// <summary>The message grows by streamed chunks and is not complete.</summary>
	Streaming = 1,

	/// <summary>The person stopped the stream, so the message keeps the text that arrived.</summary>
	Canceled = 2,

	/// <summary>The stream failed, so the message keeps the text that arrived and the reason.</summary>
	Failed = 3,
}
