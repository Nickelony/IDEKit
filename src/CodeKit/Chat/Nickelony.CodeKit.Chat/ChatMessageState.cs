namespace Nickelony.CodeKit.Chat;

/// <summary>Says how far a message of a chat transcript has come.</summary>
/// <remarks>
/// The enum can grow as a message gains another stage, so a host that switches over it keeps a default branch.
/// </remarks>
public enum ChatMessageState
{
	/// <summary>The message is complete.</summary>
	Completed = 0,

	/// <summary>The message grows by streamed chunks and is not complete.</summary>
	Streaming = 1,

	/// <summary>The user stopped the stream, so the message keeps the text that arrived.</summary>
	Canceled = 2,

	/// <summary>The stream failed, so the message keeps the text that arrived and the reason.</summary>
	Failed = 3,
}
