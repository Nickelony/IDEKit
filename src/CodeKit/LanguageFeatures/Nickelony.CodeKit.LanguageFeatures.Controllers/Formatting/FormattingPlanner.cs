using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;

/// <summary>Turns a formatting provider's answer into the validated edit batch that an editor applies.</summary>
/// <remarks>
/// The provider's line and character edits, which address the document of the request, become offset edits against the text of the request,
/// and <see cref="TextEditKernel"/> validates them as one batch, so a batch with an edit outside the document or two
/// conflicting edits is rejected in full. The editor binding applies the batch.
/// </remarks>
internal static class FormattingPlanner
{
	/// <summary>Plans the edits that the answer prescribes for the document of the request.</summary>
	/// <param name="documentText">The document text that the request carried.</param>
	/// <param name="response">The provider's answer, or <see langword="null"/> when it declined.</param>
	/// <param name="edits">
	/// Receives the validated batch, or an empty batch when the method returns <see langword="false"/>.
	/// </param>
	/// <param name="failure">
	/// Receives <see cref="FormattingOutcome.NothingToApply"/> when the answer holds no effective
	/// edit for the document, or <see cref="FormattingOutcome.Rejected"/> when its edits cannot be applied together;
	/// it is only meaningful when the method returns <see langword="false"/>.
	/// </param>
	/// <returns><see langword="true"/> when the batch holds at least one effective edit.</returns>
	internal static bool TryPlan(
		string documentText,
		IReadOnlyList<TextEdit>? response,
		out PreparedTextEdits edits,
		out FormattingOutcome failure
	)
	{
		edits = TextEditKernel.Prepare([]).Edits;
		failure = FormattingOutcome.NothingToApply;

		if (response is not { Count: > 0 })
			return false;

		if (TextEditConversion.Convert(documentText, response, out PreparedTextEdits prepared) != TextEditConversionOutcome.Converted)
		{
			failure = FormattingOutcome.Rejected;
			return false;
		}

		if (prepared.Operations.Count == 0)
			return false;

		edits = prepared;
		return true;
	}
}
