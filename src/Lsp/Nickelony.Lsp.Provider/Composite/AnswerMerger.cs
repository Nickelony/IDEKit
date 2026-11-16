using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Markup;

namespace Nickelony.Lsp.Provider;

/// <summary>Merges the answers of several members of a composite provider that do not merge as a plain list.</summary>
internal static class AnswerMerger
{
	/// <summary>
	/// Joins the contents of the hovers, in member order, and keeps the symbol and the range of the first.
	/// </summary>
	/// <remarks>
	/// The result is Markdown when a hover is Markdown. A single hover comes back unchanged, and no hover
	/// gives <see langword="null"/>.
	/// </remarks>
	internal static HoverInformation? MergeHovers(IReadOnlyList<HoverInformation> hovers)
	{
		if (hovers.Count < 2)
			return hovers.Count == 1 ? hovers[0] : null;

		bool isMarkdown = hovers.Any(static hover => hover.Content.Kind == MarkupKind.Markdown);
		string separator = isMarkdown ? "\n\n---\n\n" : "\n\n";

		var content = new MarkupContent(
			string.Join(separator, hovers.Select(static hover => hover.Content.Value)),
			isMarkdown ? MarkupKind.Markdown : MarkupKind.PlainText
		);

		return new HoverInformation(content)
		{
			SymbolName = hovers[0].SymbolName,
			Range = hovers[0].Range,
			DefinitionDiscriminator = hovers[0].DefinitionDiscriminator,
		};
	}

	/// <summary>Lists the steps of the edits in member order as one edit.</summary>
	/// <remarks>
	/// The members computed their edits against the same text, and the host that applies the result
	/// checks the edits of one document together, so edits that overlap fail there and never apply half. A single edit
	/// comes back unchanged, and no edit gives <see langword="null"/>.
	/// </remarks>
	internal static WorkspaceEdit? MergeEdits(IEnumerable<WorkspaceEdit?> edits)
	{
		WorkspaceEdit[] present = [.. edits.OfType<WorkspaceEdit>()];

		return present.Length switch
		{
			0 => null,
			1 => present[0],
			_ => new WorkspaceEdit([.. present.SelectMany(static edit => edit.Changes)]),
		};
	}
}
