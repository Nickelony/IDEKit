using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Maps the diagnostics a server published for a document that nothing tracks to diagnostics located by line
/// and character.
/// </summary>
/// <remarks>
/// <para>
/// The provider holds no text of such a document, so the positions
/// stay as the server numbered them. A negative coordinate collapses to zero, and a range that ends before it starts
/// collapses to its start, because the server sent an end it did not mean. A diagnostic without a range is left out.
/// </para>
/// <para>
/// The diagnostics come ordered by start position, then by severity with errors first, and finally by the order
/// the server published them, as the diagnostics of a tracked document do.
/// </para>
/// </remarks>
internal static class WorkspaceDiagnosticsParser
{
	private static readonly ReadOnlyCollection<WorkspaceDiagnostic> s_none = Array.AsReadOnly<WorkspaceDiagnostic>([]);

	/// <summary>Maps the payloads of one publication.</summary>
	/// <param name="payloads">The diagnostics the server published, or <see langword="null"/> for none.</param>
	/// <param name="policy">The language-specific mapping rules, whose fallback message replaces a blank one.</param>
	/// <param name="documentUri">
	/// The document the diagnostics belong to, or <see langword="null"/> to keep each related location's URI
	/// as the server named it.
	/// </param>
	/// <param name="relatedInformation">
	/// How a related location is read and counted, or <see langword="null"/> for the defaults.
	/// </param>
	/// <returns>The mapped diagnostics, an owned immutable snapshot.</returns>
	internal static ReadOnlyCollection<WorkspaceDiagnostic> Parse(
		IReadOnlyList<Protocol.DiagnosticPayload>? payloads,
		DiagnosticMappingPolicy policy,
		DocumentUri? documentUri = null,
		RelatedInformationContext? relatedInformation = null
	)
	{
		if (payloads is not { Count: > 0 })
			return s_none;

		var ordered = new List<(WorkspaceDiagnostic Diagnostic, int ServerOrder)>(payloads.Count);

		RelatedInformationContext related = relatedInformation ?? RelatedInformationContext.Default;
		ServerLineMapCache positions = related.Positions.Begin();

		foreach (Protocol.DiagnosticPayload payload in payloads)
		{
			if (payload.Range is not { } range)
				continue;

			var start = new TextPosition(Math.Max(0, range.Start.Line), Math.Max(0, range.Start.Character));
			TextPosition end = range.IsReversed ? start : new TextPosition(Math.Max(0, range.End.Line), Math.Max(0, range.End.Character));

			var diagnostic = new WorkspaceDiagnostic(
				DiagnosticSeverityConversion.FromProtocol(payload.Severity),
				DiagnosticsParser.GetMessage(payload, policy),
				new TextPositionRange(start, end)
			)
			{
				Source = DiagnosticsParser.GetSource(payload),
				Code = DiagnosticsParser.GetCode(payload),
				CodeLink = DiagnosticsParser.GetCodeLink(payload),
				Tags = DiagnosticsParser.GetTags(payload, policy),

				RelatedInformation = DiagnosticRelatedInformationParser.Parse(
					payloads: payload.RelatedInformation,
					documentUri,
					context: related,
					positions
				),
			};

			ordered.Add((diagnostic, ordered.Count));
		}

		if (ordered.Count == 0)
			return s_none;

		ordered.Sort(
			static (left, right) =>
			{
				int startComparison = left.Diagnostic.Range.Start.CompareTo(right.Diagnostic.Range.Start);

				if (startComparison != 0)
					return startComparison;

				int severityComparison = DiagnosticsParser
					.GetSeverityRank(left.Diagnostic.Severity)
					.CompareTo(DiagnosticsParser.GetSeverityRank(right.Diagnostic.Severity));

				return severityComparison != 0 ? severityComparison : left.ServerOrder.CompareTo(right.ServerOrder);
			}
		);

		return Array.AsReadOnly([.. ordered.Select(entry => entry.Diagnostic)]);
	}
}
