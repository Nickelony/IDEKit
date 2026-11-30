using System.Globalization;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// The CLDR cardinal forms of one text that holds a count, written as composite format strings, and the rule that
/// picks the form of a count.
/// </summary>
/// <remarks>
/// <para>
/// A record of texts holds a <see cref="PluralText"/> where one composite format string cannot fit every count, such as
/// the label of a copy of several items in a language whose plural form depends on the number. <see cref="Other"/> is
/// required, and a form that is not set takes it.
/// </para>
/// <para>
/// In a form, <c>{0}</c> is the count and <c>{1}</c> and the indexes after it are the arguments that
/// <see cref="Format"/> receives. <see cref="Localizer.GetPluralText"/> builds a value from the plural object of a
/// language file, so a host words each count in its language and assigns the result to the record.
/// </para>
/// </remarks>
public sealed record PluralText
{
	private readonly string _other;

	/// <summary>Creates a text that has the form <see cref="Other"/> only, which every count takes.</summary>
	/// <param name="other">The composite format of the form that no other form covers.</param>
	/// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
	public PluralText(string other)
	{
		ArgumentNullException.ThrowIfNull(other);
		_other = other;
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

	/// <summary>
	/// The language tag whose plural rule picks the form, such as <c>pl</c>, or <see langword="null"/> to pick by the
	/// culture that <see cref="Format"/> receives; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="Localizer.GetPluralText"/> sets it to the loaded language, so the forms of a language are never picked
	/// by the rule of another one. A language with no rule takes the English rule, whose forms are <c>one</c> and
	/// <c>other</c>.
	/// </remarks>
	public string? Language { get; init; }

	/// <summary>Picks the form of a count and fills it.</summary>
	/// <param name="count">The whole count, which fills <c>{0}</c>.</param>
	/// <param name="culture">
	/// The culture that formats the numbers, and that picks the form when <see cref="Language"/> is unset.
	/// </param>
	/// <param name="arguments">The values of <c>{1}</c> and the indexes after it.</param>
	/// <returns>The form that the plural rule selects for the count, formatted with the count and the arguments.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="culture"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="FormatException">
	/// The selected form is no composite format string, or it names an argument that the call does not supply. A record of
	/// texts refuses such a form when it is assigned.
	/// </exception>
	public string Format(long count, CultureInfo culture, params object?[] arguments)
	{
		ArgumentNullException.ThrowIfNull(culture);
		ArgumentNullException.ThrowIfNull(arguments);

		object?[] formatted = new object?[arguments.Length + 1];

		formatted[0] = count;
		arguments.CopyTo(formatted, 1);

		return string.Format(culture, FormOf(count, culture), formatted);
	}

	internal IEnumerable<(string Form, string Text)> GetForms()
	{
		foreach (string form in PluralRules.FormNames)
		{
			if (GetForm(form) is { } text)
				yield return (form, text);
		}
	}

	private string FormOf(long count, CultureInfo culture) => GetForm(PluralRules.Select(Language ?? culture.Name, count)) ?? Other;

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
