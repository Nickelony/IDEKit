using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Converts the ranges of one response from the server's line numbering to the host's, and builds the line maps
/// of a document once.
/// </summary>
/// <param name="serverLineTerminators">The terminators that end a line for the server.</param>
/// <param name="textOf">
/// Returns the text the server holds for a document, or <see langword="null"/> when the provider has none.
/// </param>
/// <remarks>
/// The cache lives for one response and is not safe for concurrent use.
/// </remarks>
internal sealed class ServerLineMapCache(LineTerminatorMode serverLineTerminators, Func<DocumentUri, string?> textOf)
{
	private Dictionary<DocumentUri, (TextLineMap Server, TextLineMap Host)?>? _maps;

	/// <summary>Converts a range the server sent for a document to the host's line numbering.</summary>
	/// <param name="documentUri">The document the range is in.</param>
	/// <param name="range">The range as the server counts it.</param>
	/// <returns>The range as the host counts it, or <paramref name="range"/> when no conversion applies.</returns>
	internal TextPositionRange ToHost(DocumentUri documentUri, TextPositionRange range)
	{
		if (serverLineTerminators == LineTerminatorMode.Standard)
			return range;

		_maps ??= [];

		if (!_maps.TryGetValue(documentUri, out (TextLineMap Server, TextLineMap Host)? maps))
		{
			string? text = textOf(documentUri);

			maps = text is null ? null : (TextLineMap.Build(text, serverLineTerminators), TextLineMap.Build(text));
			_maps[documentUri] = maps;
		}

		if (maps is not { } known)
			return range;

		return new TextPositionRange(
			known.Host.GetPosition(known.Server.GetOffset(range.Start)),
			known.Host.GetPosition(known.Server.GetOffset(range.End))
		);
	}

	/// <summary>Converts a line number the server sent for a document to the host's line numbering.</summary>
	/// <param name="documentUri">The document the line is in.</param>
	/// <param name="lineIndex">The zero-based line as the server counts it.</param>
	/// <returns>
	/// The zero-based host line that holds the first character of the server's line,
	/// or <paramref name="lineIndex"/> when no conversion applies.
	/// </returns>
	internal int ToHostLineIndex(DocumentUri documentUri, int lineIndex) =>
		ToHost(documentUri, new TextPositionRange(new TextPosition(lineIndex, 0), new TextPosition(lineIndex, 0))).Start.Line;
}
