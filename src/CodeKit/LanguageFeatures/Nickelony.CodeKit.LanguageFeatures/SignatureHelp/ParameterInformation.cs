using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

/// <summary>Represents one parameter entry within a signature-help payload.</summary>
/// <remarks>
/// Labels are pre-resolved by the provider: an extracted label is a plain-text fragment of the signature label
/// and an unresolved one is empty, while an offset-form label carries <see cref="LabelRange"/> for unambiguous
/// highlighting. The type uses reference equality, so a caller compares the members it needs.
/// </remarks>
public sealed class ParameterInformation
{
	/// <param name="label">
	/// The parameter label shown in the signature UI, or an empty value when the provider
	/// could not resolve one. A blank label is never locatable inside the signature label, so a host that highlights
	/// the active parameter must treat it as unresolved and present the signature without a highlight (see the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorBindingPatternsGuide.md#66-signature-parameter-highlight">editor-binding patterns guide</see>).
	/// </param>
	/// <param name="documentation">
	/// Optional parameter documentation with its markup kind; blank content is treated as absent.
	/// </param>
	/// <param name="labelRange">
	/// The exact range of the parameter in its signature label, or <see langword="null"/> when the provider
	/// gave only a plain label. A host reads the range of the parameter through
	/// <see cref="SignatureInformation.GetParameterLabelRange"/>, which returns this range when it is present and
	/// otherwise searches for the label.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public ParameterInformation(string label, MarkupContent? documentation = null, TextRange? labelRange = null)
	{
		ArgumentNullException.ThrowIfNull(label);

		Label = label;
		Documentation = documentation is { IsBlank: true } ? null : documentation;
		LabelRange = labelRange;
	}

	/// <summary>The parameter label shown in the signature UI.</summary>
	public string Label { get; }

	/// <summary>The optional parameter documentation, or <see langword="null"/> when there is none.</summary>
	public MarkupContent? Documentation { get; }

	/// <summary>
	/// The exact range of the parameter within its signature label, or <see langword="null"/> when the provider
	/// supplied only a plain label.
	/// </summary>
	/// <remarks>
	/// When the range is present a host highlights the active parameter by this offset range.
	/// When it is absent, the label is a literal fragment of the signature label, which
	/// <see cref="SignatureInformation.GetParameterLabelRange"/> locates by a whole-word search; see the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorBindingPatternsGuide.md#66-signature-parameter-highlight">editor-binding patterns guide</see>.
	/// </remarks>
	public TextRange? LabelRange { get; }
}
