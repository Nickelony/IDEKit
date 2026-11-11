namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Says who wrote a message of a chat transcript.</summary>
public enum ChatRole
{
	/// <summary>The person who uses the application.</summary>
	User = 0,

	/// <summary>The model or agent that answers; its text is Markdown and may stream.</summary>
	Assistant = 1,

	/// <summary>The application itself, such as a notice that the conversation was cleared.</summary>
	System = 2,
}
