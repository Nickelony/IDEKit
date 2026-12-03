using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Reads the commands that the Roslyn language server leaves to the client in the code lenses it lists.
/// </summary>
/// <remarks>
/// The reference count of a declaration carries the command <see cref="PeekReferencesCommandName"/>,
/// which the server's <c>executeCommandProvider</c> does not list, because the client shows
/// the references itself. The lens keeps the command, so the host's run hook receives it and reads it here.
/// </remarks>
public static class RoslynClientCommandReader
{
	/// <summary>
	/// The name of the command of a reference-count lens, which asks the client to show the references
	/// of the declaration.
	/// </summary>
	public static string PeekReferencesCommandName { get; } = "roslyn.client.peekReferences";

	/// <summary>
	/// Reads the declaration whose references a <see cref="PeekReferencesCommandName"/> command asks the client to
	/// show.
	/// </summary>
	/// <param name="command">The command of a lens.</param>
	/// <param name="uri">Receives the URI of the document the lens belongs to, as the server names it.</param>
	/// <param name="position">Receives the position of the declaration in that document.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="command"/> is <see cref="PeekReferencesCommandName"/> with the
	/// arguments the server sends, the document and the position; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	public static bool TryReadPeekReferences(CodeActionCommand command, [NotNullWhen(true)] out string? uri, out TextPosition position)
	{
		ArgumentNullException.ThrowIfNull(command);

		uri = null;
		position = default;

		if (
			!string.Equals(command.Name, PeekReferencesCommandName, StringComparison.Ordinal)
			|| command.Arguments
				is not [JsonElement { ValueKind: JsonValueKind.String } document, JsonElement { ValueKind: JsonValueKind.Object } at, ..]
			|| !at.TryGetProperty("line", out JsonElement line)
			|| line.ValueKind != JsonValueKind.Number
			|| !line.TryGetInt32(out int lineNumber)
			|| !at.TryGetProperty("character", out JsonElement character)
			|| character.ValueKind != JsonValueKind.Number
			|| !character.TryGetInt32(out int characterNumber)
		)
		{
			return false;
		}

		uri = document.GetString();
		position = new TextPosition(lineNumber, characterNumber);

		return uri is not null;
	}
}
