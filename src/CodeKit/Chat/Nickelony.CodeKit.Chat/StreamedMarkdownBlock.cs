namespace Nickelony.CodeKit.Chat;

/// <summary>
/// One block of a Markdown text that arrives in chunks: a run of Markdown text or the code of a fenced code block.
/// </summary>
/// <param name="Kind">What the block holds.</param>
/// <param name="Text">
/// The Markdown of a text block, or the code of a code block without its fences and without the line terminators
/// that end it, so empty lines at its end are dropped too.
/// </param>
/// <param name="Language">
/// The first word of the info string of a code block, or <see langword="null"/> when it has none.
/// </param>
public sealed record StreamedMarkdownBlock(StreamedMarkdownBlockKind Kind, string Text, string? Language = null);
