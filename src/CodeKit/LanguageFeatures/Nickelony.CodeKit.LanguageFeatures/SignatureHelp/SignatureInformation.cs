using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

/// <summary>Represents one callable signature option within a signature-help payload.</summary>
/// <remarks>
/// A host navigates the payload's signature
/// options through <see cref="SignatureHelpInformation.WithActiveSignature"/>. A host that highlights the active
/// parameter asks <see cref="GetParameterLabelRange"/> for its span in <see cref="Label"/>; a parameter label that is
/// not a literal fragment of <see cref="Label"/> cannot be located; see the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorBindingPatternsGuide.md#66-signature-parameter-highlight">editor-binding patterns guide</see>.
/// Uses reference equality, so a caller compares the members it needs.
/// </remarks>
public sealed class SignatureInformation
{
	/// <param name="label">The full signature label shown to the user.</param>
	/// <param name="documentation">
	/// Optional documentation shown beside or below the signature, with its markup kind; blank content is treated
	/// as absent.
	/// </param>
	/// <param name="activeParameter">
	/// The active parameter
	/// selection for this signature. <see cref="SignatureActiveParameterSelection.NotSpecified"/> (the default)
	/// means the signature does not override the selection, so the payload-level
	/// selection applies instead. <see cref="SignatureActiveParameterSelection.None"/> means no parameter is active
	/// (for example an unmatched named argument), and a signature without parameters reports no active parameter
	/// regardless of the selection. An index at or beyond the parameter count falls back to the first parameter.
	/// </param>
	/// <param name="parameters">
	/// The parameters that compose the signature; the list must not contain <see langword="null"/> elements.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="label"/> is blank, or <paramref name="parameters"/> contains a <see langword="null"/> element.
	/// </exception>
	public SignatureInformation(
		string label,
		MarkupContent? documentation = null,
		SignatureActiveParameterSelection activeParameter = default,
		IReadOnlyList<ParameterInformation>? parameters = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(label);

		Label = label;
		Documentation = documentation is { IsBlank: true } ? null : documentation;
		Parameters = CollectionSnapshots.Capture(parameters, "parameters", nameof(parameters));

		ActiveParameterSelection = activeParameter;
	}

	/// <summary>The full signature label shown to the user.</summary>
	public string Label { get; }

	/// <summary>
	/// The optional documentation shown beside or below the signature, or <see langword="null"/> when there is none.
	/// </summary>
	public MarkupContent? Documentation { get; }

	/// <summary>
	/// Returns the normalized active parameter index for this signature, or <see langword="null"/> when the signature
	/// does not name one or has no parameters.
	/// </summary>
	/// <remarks>
	/// A specified value outside the parameter range falls back to the first parameter. The property ignores
	/// the payload-level selection; see <see cref="SignatureHelpInformation.ActiveParameterIndex"/> for the effective
	/// active parameter of the payload, and <see cref="ActiveParameterSelection"/> for the selection as it was given.
	/// </remarks>
	public int? ActiveParameterIndex => SignatureHelpInformation.ResolveParameterIndex(ActiveParameterSelection, Parameters.Count);

	/// <summary>The owned immutable snapshot of parameters that compose the signature.</summary>
	public IReadOnlyList<ParameterInformation> Parameters { get; }

	/// <summary>
	/// The active parameter selection this signature carries; the payload uses its own selection
	/// instead when this one is <see cref="SignatureActiveParameterSelection.NotSpecified"/>.
	/// </summary>
	/// <remarks>
	/// The value is the one the constructor received, not normalized into the parameter range as
	/// <see cref="ActiveParameterIndex"/> is, so a host that decorates or serializes a signature reads back
	/// what it constructed.
	/// </remarks>
	public SignatureActiveParameterSelection ActiveParameterSelection { get; }

	/// <summary>Returns the span of a parameter within <see cref="Label"/>, so a host can highlight it.</summary>
	/// <param name="parameterIndex">The zero-based index of the parameter in <see cref="Parameters"/>.</param>
	/// <returns>
	/// The <see cref="ParameterInformation.LabelRange"/> of the parameter when it has one; otherwise, the first
	/// whole-word occurrence of its label text at or after the end of the previous parameter's span (see the
	/// remarks); or <see langword="null"/> when the label is blank or the text is not found.
	/// </returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="parameterIndex"/> is negative or not less than the number of <see cref="Parameters"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The search matches the label text ordinally. It starts after the span of the previous parameter, which is
	/// located the same way, so a label that repeats (<c>f(a, a)</c>) resolves to the occurrence of its own
	/// parameter. A previous parameter that cannot be located leaves the start of the search where it was. The
	/// search starts after the signature name, the run of letters, digits and underscores at the start of
	/// <see cref="Label"/> unless a comma, a semicolon or the end follows it, so a parameter whose text also occurs in
	/// the name (<c>Slot</c> in <c>AnimationSlot</c>) resolves to its own occurrence.
	/// </para>
	/// <para>
	/// A match counts only where it is not glued to word characters: the character before it is the start of
	/// <see cref="Label"/> or not a word character, and the character after it is the end or not a word character.
	/// A label whose own first or last character is not a word character (<c>...</c>, <c>[x]</c>) checks only the
	/// sides that are word characters. When no whole-word match exists after the start, the search retries from the
	/// start of <see cref="Label"/> for every parameter until one is located, so a label without a name still
	/// resolves at offset zero, and then falls back to a plain ordinal search from the floor (offset zero, or the end
	/// of the previous parameter's span), so a label that resolved before still resolves.
	/// </para>
	/// <para>
	/// The whole parameter list is resolved twice, once skipping the name and once from offset zero, and the
	/// skipping result is kept unless the other locates more parameters, so a label without a name
	/// (<c>x = 1, y = x</c>, <c>int x, int y</c>) does not lose parameters. A label that stays ambiguous
	/// (<c>a -> a -> a</c>) needs explicit <see cref="ParameterInformation.LabelRange"/> values. The search is a
	/// fallback and not an exact position, so a host that cannot rely on it shows the signature without a highlight
	/// when the result is <see langword="null"/>.
	/// </para>
	/// </remarks>
	public TextRange? GetParameterLabelRange(int parameterIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(parameterIndex);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(parameterIndex, Parameters.Count);

		int nameEnd = GetNameEnd();
		TextRange? skipping = ResolveParameters(nameEnd, parameterIndex, out int skippingCount);

		if (nameEnd == 0)
			return skipping;

		TextRange? fromStart = ResolveParameters(0, parameterIndex, out int fromStartCount);

		return fromStartCount > skippingCount ? fromStart : skipping;
	}

	// Resolves every parameter in order and returns the range of the one at the index; the count is the number located.
	private TextRange? ResolveParameters(int start, int parameterIndex, out int locatedCount)
	{
		int floor = 0;
		int searchStart = start;

		TextRange? range = null;
		locatedCount = 0;

		for (int i = 0; i < Parameters.Count; i++)
		{
			TextRange? located = LocateParameterLabel(Parameters[i], searchStart, floor);

			if (located is { } value)
			{
				floor = value.EndOffset;
				searchStart = floor;
				locatedCount++;
			}

			if (i == parameterIndex)
				range = located;
		}

		return range;
	}

	// A leading word followed by a list separator or by nothing is the first parameter of a label without a name, not a name.
	private int GetNameEnd()
	{
		int end = 0;

		while (end < Label.Length && IsWordCharacter(Label[end]))
			end++;

		return end == Label.Length || Label[end] is ',' or ';' ? 0 : end;
	}

	private static bool IsWordCharacter(char value) => char.IsLetterOrDigit(value) || value == '_';

	private TextRange? LocateParameterLabel(ParameterInformation parameter, int searchStart, int floor)
	{
		if (parameter.LabelRange is { } labelRange)
			return labelRange;

		string text = parameter.Label;

		if (string.IsNullOrWhiteSpace(text) || searchStart > Label.Length)
			return null;

		int index = IndexOfWholeWord(text, searchStart);

		if (index < 0 && floor < searchStart)
			index = IndexOfWholeWord(text, floor);

		if (index < 0)
			index = Label.IndexOf(text, floor, StringComparison.Ordinal);

		return index < 0 ? null : new TextRange(index, text.Length);
	}

	private int IndexOfWholeWord(string text, int start)
	{
		bool checkBefore = IsWordCharacter(text[0]);
		bool checkAfter = IsWordCharacter(text[^1]);

		int index = Label.IndexOf(text, start, StringComparison.Ordinal);

		while (index >= 0)
		{
			int end = index + text.Length;

			bool glued = (checkBefore && index > 0 && IsWordCharacter(Label[index - 1]))
				|| (checkAfter && end < Label.Length && IsWordCharacter(Label[end]));

			if (!glued)
				return index;

			index = Label.IndexOf(text, index + 1, StringComparison.Ordinal);
		}

		return -1;
	}
}
