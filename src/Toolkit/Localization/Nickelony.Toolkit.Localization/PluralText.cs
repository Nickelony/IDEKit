using System.Globalization;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// The CLDR cardinal forms of one text that holds a count, written as composite format strings in one language, and
/// the rule that picks the form of a count.
/// </summary>
/// <remarks>
/// <para>
/// A record of texts holds a <see cref="PluralText"/> where one composite format string cannot fit every count, such as
/// the label of a copy of several items in a language whose plural form depends on the number. <see cref="Other"/> is
/// required, and a form that is not set takes it.
/// </para>
/// <para>
/// The text carries the language its forms are written in, and the plural rule of that language picks the form, so a
/// host whose regional format differs from its display language still gets the right form. In a form, <c>{0}</c> is
/// the count and <c>{1}</c> and the indexes after it are the arguments that <see cref="Format"/> receives.
/// <see cref="Localizer.GetPluralText"/> builds a value from the plural object of a language file.
/// </para>
/// </remarks>
public sealed record PluralText
{
	private readonly string _languageTag;
	private readonly string _other;

	/// <summary>Creates a text that has the form <see cref="Other"/> only, which every count takes.</summary>
	/// <param name="languageTag">
	/// The language tag the forms are written in, such as <c>en</c> or <c>pl</c>; its plural rule picks the form.
	/// </param>
	/// <param name="other">The composite format of the form that no other form covers.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="languageTag"/> or <paramref name="other"/> is <see langword="null"/>.
	/// </exception>
	public PluralText(string languageTag, string other)
	{
		ArgumentNullException.ThrowIfNull(languageTag);
		ArgumentNullException.ThrowIfNull(other);

		_languageTag = languageTag;
		_other = other;
	}

	/// <summary>Builds a text from a lookup of its forms, for a host that keeps its strings in a service of its own.</summary>
	/// <param name="languageTag">The language tag the forms are written in, as the constructor takes it.</param>
	/// <param name="getForm">
	/// Returns the composite format of a CLDR form by its name (<c>zero</c>, <c>one</c>, <c>two</c>, <c>few</c>,
	/// <c>many</c> or <c>other</c>), or <see langword="null"/> when the host has none; it is called once per name, and
	/// <c>other</c> is required.
	/// </param>
	/// <returns>The text whose forms are the strings that <paramref name="getForm"/> returned.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="languageTag"/> or <paramref name="getForm"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="getForm"/> returns <see langword="null"/> for <c>other</c>.</exception>
	public static PluralText FromForms(string languageTag, Func<string, string?> getForm)
	{
		ArgumentNullException.ThrowIfNull(languageTag);
		ArgumentNullException.ThrowIfNull(getForm);

		string other = getForm("other") ?? throw new ArgumentException("The 'other' form is required.", nameof(getForm));

		return new PluralText(languageTag, other)
		{
			Zero = getForm("zero"),
			One = getForm("one"),
			Two = getForm("two"),
			Few = getForm("few"),
			Many = getForm("many"),
		};
	}

	/// <summary>
	/// The language tag the forms are written in, such as <c>pl-PL</c>; the plural rule of its language picks the form,
	/// and a language with no rule takes the English rule, whose forms are <c>one</c> and <c>other</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string LanguageTag
	{
		get => _languageTag;
		init => _languageTag = value ?? throw new ArgumentNullException(nameof(LanguageTag));
	}

	/// <summary>
	/// The composite format of the form that no other form covers, and of every count when a form is not set; required.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Other
	{
		get => _other;
		init => _other = value ?? throw new ArgumentNullException(nameof(Other));
	}

	/// <summary>
	/// The composite format of the <c>zero</c> form, or <see langword="null"/> to use <see cref="Other"/>; a language
	/// such as Arabic or Welsh selects it for a count of zero.
	/// </summary>
	public string? Zero { get; init; }

	/// <summary>
	/// The composite format of the <c>one</c> form, or <see langword="null"/> to use <see cref="Other"/>; English
	/// selects it for a count of one, and Polish for one only.
	/// </summary>
	public string? One { get; init; }

	/// <summary>
	/// The composite format of the <c>two</c> form, or <see langword="null"/> to use <see cref="Other"/>; a language
	/// with a dual, such as Hebrew or Slovenian, selects it for a count of two.
	/// </summary>
	public string? Two { get; init; }

	/// <summary>
	/// The composite format of the <c>few</c> form, or <see langword="null"/> to use <see cref="Other"/>; Polish selects
	/// it for a count that ends in 2, 3 or 4 but not in 12, 13 or 14.
	/// </summary>
	public string? Few { get; init; }

	/// <summary>
	/// The composite format of the <c>many</c> form, or <see langword="null"/> to use <see cref="Other"/>; Polish
	/// selects it for counts such as 0, 5 and 12.
	/// </summary>
	public string? Many { get; init; }

	/// <summary>Picks the form of a count by the plural rule of <see cref="LanguageTag"/> and fills it.</summary>
	/// <param name="count">The whole count, which fills <c>{0}</c>.</param>
	/// <param name="provider">
	/// The provider that formats the numbers, such as a culture, or <see langword="null"/> for the current culture; it
	/// never picks the form.
	/// </param>
	/// <param name="arguments">The values of <c>{1}</c> and the indexes after it.</param>
	/// <returns>The form that the plural rule selects for the count, formatted with the count and the arguments.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">
	/// The selected form is no composite format string, or it names an argument that the call does not supply. A record of
	/// texts refuses such a form when it is assigned.
	/// </exception>
	public string Format(long count, IFormatProvider? provider, params object?[] arguments)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		object?[] formatted = new object?[arguments.Length + 1];

		formatted[0] = count;
		arguments.CopyTo(formatted, 1);

		return string.Format(provider ?? CultureInfo.CurrentCulture, GetForm(PluralRules.Select(LanguageTag, count)) ?? Other, formatted);
	}

	internal IEnumerable<(string Form, string Text)> GetForms()
	{
		foreach (string form in PluralRules.FormNames)
		{
			if (GetForm(form) is { } text)
				yield return (form, text);
		}
	}

	private string? GetForm(string form)
	{
		return form switch
		{
			"zero" => Zero,
			"one" => One,
			"two" => Two,
			"few" => Few,
			"many" => Many,
			"other" => Other,
			_ => null,
		};
	}
}
