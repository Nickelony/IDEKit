namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>Says what a block of streamed Markdown holds.</summary>
public enum StreamedMarkdownBlockKind
{
	/// <summary>Markdown text, rendered as a document.</summary>
	Text = 0,

	/// <summary>The code of a fenced code block, without its fences.</summary>
	Code = 1,
}
