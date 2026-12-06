namespace Nickelony.CodeKit.Chat;

/// <summary>Says what a block of streamed Markdown holds.</summary>
/// <remarks>
/// The enum can grow as the stream learns to tell another kind of block apart, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum StreamedMarkdownBlockKind
{
	/// <summary>Markdown text, rendered as a document.</summary>
	Text = 0,

	/// <summary>The code of a fenced code block, without its fences.</summary>
	Code = 1,
}
