namespace Nickelony.CodeKit.Markdown.Transcripts;

/// <summary>A code block of a message that the person chose an action for.</summary>
/// <param name="Message">The message that holds the block.</param>
/// <param name="Language">
/// The first word of the info string of the block, or <see langword="null"/> when it has none.
/// </param>
/// <param name="Code">The code of the block as it is shown, without its fences.</param>
public sealed record ChatCodeBlock(ChatMessage Message, string? Language, string Code);
