namespace Nickelony.Toolkit.Localization;

/// <summary>Looks up the strings of one type, so a key names only what is inside the scope of the type.</summary>
/// <remarks>
/// The scope is immutable and owns no state beyond the <see cref="Localizer"/> it reads, so one instance serves
/// every thread and a view model keeps it for its lifetime. A key that starts with <c>~</c> is absolute.
/// </remarks>
public sealed class ScopedLocalizer
{
	private readonly Localizer _localizer;

	internal ScopedLocalizer(Localizer localizer, string prefix)
	{
		_localizer = localizer;
		Prefix = prefix;
	}

	/// <summary>The prefix that this scope adds to a key.</summary>
	public string Prefix { get; }

	/// <summary>The string of a key inside the scope.</summary>
	/// <param name="key">The key inside the scope, or an absolute key that starts with <c>~</c>.</param>
	/// <returns>The string, or the last segment of the key when none resolves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public string this[string key] => _localizer[LocalizationScope.Compose(Prefix, key)];

	/// <summary>Fills the positional placeholders of a string.</summary>
	/// <param name="key">The key inside the scope, or an absolute key that starts with <c>~</c>.</param>
	/// <param name="arguments">The values of <c>{0}</c>, <c>{1}</c> and so on.</param>
	/// <returns>The string with the placeholders it could fill filled.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	public string Format(string key, params object?[] arguments) => _localizer.Format(LocalizationScope.Compose(Prefix, key), arguments);

	/// <summary>Fills the named placeholders of a string.</summary>
	/// <param name="key">The key inside the scope, or an absolute key that starts with <c>~</c>.</param>
	/// <param name="arguments">The values of <c>{name}</c>.</param>
	/// <returns>The string with the placeholders it could fill filled.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	public string Format(string key, IReadOnlyDictionary<string, object?> arguments) =>
		_localizer.Format(LocalizationScope.Compose(Prefix, key), arguments);

	/// <summary>Selects the plural form of a string for a count.</summary>
	/// <param name="key">The key inside the scope, or an absolute key that starts with <c>~</c>.</param>
	/// <param name="count">The whole count.</param>
	/// <param name="arguments">More named values, or <see langword="null"/> for none.</param>
	/// <returns>The string of the form the count selects.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public string GetPlural(string key, long count, IReadOnlyDictionary<string, object?>? arguments = null) =>
		_localizer.GetPlural(LocalizationScope.Compose(Prefix, key), count, arguments);

	/// <summary>Reads the plural forms of a string into a value that a record of texts takes.</summary>
	/// <param name="key">The key inside the scope, or an absolute key that starts with <c>~</c>.</param>
	/// <returns>The text whose forms are the strings of the key.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public PluralText GetPluralText(string key) => _localizer.GetPluralText(LocalizationScope.Compose(Prefix, key));
}
