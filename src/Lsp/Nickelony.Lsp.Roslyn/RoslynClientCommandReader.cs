using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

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
	/// show, with its position in the line numbering of the server.
	/// </summary>
	/// <param name="command">The command of a lens.</param>
	/// <param name="fileUriAuthority">
	/// The policy that reads the URI of the document, such as the <see cref="LanguageServerFeatureProviderOptions.FileUriAuthority"/>
	/// of the provider.
	/// </param>
	/// <param name="documentUri">Receives the document the lens belongs to.</param>
	/// <param name="position">Receives the position of the declaration in that document.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="command"/> is <see cref="PeekReferencesCommandName"/> with the
	/// arguments the server sends, the document and the position, and the document is a URI that
	/// <paramref name="fileUriAuthority"/> accepts; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The position is the one the server sent. The Roslyn server also ends a line at U+0085, U+2028 and U+2029, so in
	/// a document that holds one of them its line numbers differ from those of an editor that ends a line at a line feed
	/// and a carriage return only. Read the offset with the overload that takes the document text for such a host.
	/// </remarks>
	public static bool TryReadPeekReferences(
		CodeActionCommand command,
		FileUriAuthorityPolicy fileUriAuthority,
		[NotNullWhen(true)] out DocumentUri? documentUri,
		out TextPosition position
	)
	{
		ArgumentNullException.ThrowIfNull(command);

		documentUri = null;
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

		if (!DocumentUri.TryParse(document.GetString(), fileUriAuthority, out documentUri))
			return false;

		position = new TextPosition(lineNumber, characterNumber);

		return true;
	}

	/// <summary>
	/// Reads the declaration whose references a <see cref="PeekReferencesCommandName"/> command asks the client to
	/// show, as an offset into the text of the document.
	/// </summary>
	/// <param name="command">The command of a lens.</param>
	/// <param name="documentText">The text of the document the lens belongs to, in the host's own numbering of offsets.</param>
	/// <param name="fileUriAuthority">
	/// The policy that reads the URI of the document, such as the <see cref="LanguageServerFeatureProviderOptions.FileUriAuthority"/>
	/// of the provider.
	/// </param>
	/// <param name="documentUri">Receives the document the lens belongs to.</param>
	/// <param name="offset">Receives the offset of the declaration in <paramref name="documentText"/>.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="command"/> is a command that the other overload reads;
	/// otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="command"/> or <paramref name="documentText"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The position of the server is counted over the text with the line terminators of the Roslyn server, which include
	/// U+0085, U+2028 and U+2029, so the offset lies on the line the server meant. A position beyond the text
	/// clamps to the end of its line or of the text, as every position conversion does.
	/// </remarks>
	public static bool TryReadPeekReferences(
		CodeActionCommand command,
		string documentText,
		FileUriAuthorityPolicy fileUriAuthority,
		[NotNullWhen(true)] out DocumentUri? documentUri,
		out int offset
	)
	{
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(documentText);

		offset = 0;

		if (!TryReadPeekReferences(command, fileUriAuthority, out documentUri, out TextPosition position))
			return false;

		offset = TextLineMap.Build(documentText, RoslynLanguageServerProfileFactory.ServerLineTerminators).GetOffset(position);

		return true;
	}
}
