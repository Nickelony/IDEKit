namespace Nickelony.CodeKit.Chat;

/// <summary>Says who wrote a message of a chat transcript.</summary>
/// <remarks>
/// The enum can grow as a transcript shows another author, such as a sub-agent, so a host that switches over it
/// keeps a default branch.
/// </remarks>
public enum ChatRole
{
	/// <summary>The user who uses the application.</summary>
	User = 0,

	/// <summary>The model or agent that answers; its text is Markdown and may stream.</summary>
	Assistant = 1,

	/// <summary>The application itself, such as a notice that the conversation was cleared.</summary>
	System = 2,
}
