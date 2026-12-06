using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.CodeLenses;

/// <summary>
/// Represents a line of text shown above a declaration, such as a reference count or a link that runs something.
/// </summary>
/// <remarks>
/// A lens that carries a <see cref="Command"/> takes the trimmed title of the command when it is given no text of its own.
/// A provider that computes the text on demand lists a lens with neither a <see cref="Title"/> nor a command,
/// and <see cref="ICodeLensResolver"/> completes it. Instances use reference equality, and <see cref="Data"/> carries
/// an opaque provider payload that the resolver reads.
/// </remarks>
public sealed class CodeLens
{
	/// <param name="range">
	/// The span the lens belongs to in the text of the request, whose offsets are zero-based UTF-16 code units.
	/// The lens is shown above the line that holds the start of the range, and a range may be empty.
	/// </param>
	/// <param name="title">
	/// The text of the lens; a blank value is treated as absent and any other is trimmed. When it is absent, the lens
	/// takes the trimmed title of <paramref name="command"/>, and a lens with neither has no text and awaits its resolution.
	/// </param>
	/// <param name="command">
	/// The command that a click on the lens runs, or <see langword="null"/> when the lens only shows its text.
	/// </param>
	public CodeLens(TextRange range, string? title = null, CodeActionCommand? command = null)
	{
		Range = range;
		Title = OptionalTextNormalizer.Normalize(title) ?? OptionalTextNormalizer.Normalize(command?.Title);
		Command = command;
	}

	/// <summary>The span the lens belongs to in the text of the request.</summary>
	public TextRange Range { get; }

	/// <summary>
	/// The text of the lens: the title that the provider gave, else the trimmed title of <see cref="Command"/>, or
	/// <see langword="null"/> when the lens has neither and the provider resolves it through <see cref="ICodeLensResolver"/>.
	/// </summary>
	public string? Title { get; }

	/// <summary>
	/// The command that a click on the lens runs, or <see langword="null"/> when the lens only shows its text.
	/// </summary>
	/// <remarks>
	/// Running it is the host's: <see cref="ICodeActionCommandRunner"/> runs a command that the language
	/// server executes.
	/// </remarks>
	public CodeActionCommand? Command { get; }

	/// <summary>The opaque provider payload, which the provider reads again when it resolves the lens.</summary>
	public object? Data { get; init; }
}
