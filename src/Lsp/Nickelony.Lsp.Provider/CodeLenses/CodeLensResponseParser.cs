using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

internal static class CodeLensResponseParser
{
	/// <summary>Parses the lenses of a <c>textDocument/codeLens</c> response into the shared model.</summary>
	/// <remarks>
	/// A lens without a usable range is dropped individually. A lens without a command is kept, because the server resolves it when the host asks,
	/// and a command that the server does not execute leaves the lens as text that a click does nothing with.
	/// </remarks>
	internal static IReadOnlyList<CodeLens> Parse(
		IReadOnlyList<CodeLensPayload>? response,
		RequestedDocument document,
		object owner,
		long connectionGeneration,
		IReadOnlyList<string> executableCommands
	)
	{
		if (response is null || response.Count == 0)
			return [];

		var lenses = new List<CodeLens>(response.Count);

		foreach (CodeLensPayload payload in response)
		{
			if (payload is null || !ProtocolRangeConversion.TryGetOffsetRange(payload.Range, document.LineMap, out TextRange range))
				continue;

			lenses.Add(ToLens(payload, range, offer: new CodeLensOffer(payload, owner, connectionGeneration), executableCommands));
		}

		return lenses;
	}

	/// <summary>Parses the lens that a <c>codeLens/resolve</c> request answered.</summary>
	/// <param name="resolved">The resolved lens payload.</param>
	/// <param name="lens">The lens that was resolved, whose range the answer keeps.</param>
	/// <param name="offer">The offer of the lens that was resolved, whose owner and generation the answer inherits.</param>
	/// <param name="executableCommands">The commands that the server executes.</param>
	/// <returns>The resolved lens, or <see langword="null"/> when the answer carries no text.</returns>
	internal static CodeLens? ParseResolved(CodeLensPayload resolved, CodeLens lens, CodeLensOffer offer, IReadOnlyList<string> executableCommands)
	{
		// The document can change while the server computes the command, so the resolved lens keeps the range it was listed with.
		CodeLens answer = ToLens(payload: resolved, range: lens.Range, offer: offer with { Payload = resolved }, executableCommands);
		return answer.Title is null ? null : answer;
	}

	private static CodeLens ToLens(CodeLensPayload payload, TextRange range, CodeLensOffer offer, IReadOnlyList<string> executableCommands)
	{
		string? title = payload.Command?.Title;
		CodeActionCommand? command = null;

		if (payload.Command is { Command: { } name } commandPayload && executableCommands.Contains(name, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(title))
		{
			command = new CodeActionCommand(
				title,
				name,
				commandPayload.Arguments is { } arguments ? [.. arguments.Select(static argument => (object?)argument)] : null
			);
		}

		return new CodeLens(range, title, command) { Data = offer };
	}
}
