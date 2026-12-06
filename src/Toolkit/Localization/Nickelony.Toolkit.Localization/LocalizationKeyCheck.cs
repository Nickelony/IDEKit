using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Compares the keys an application uses with the keys of the files, so a lookup that cannot resolve fails a test
/// and not a screen.
/// </summary>
/// <remarks>
/// A test collects the keys in use, from the XAML files with <see cref="FindKeysInXaml"/> or from the code,
/// loads the language the application ships first, and calls <see cref="Check"/>. The check reads only the loaded
/// language and its fallbacks, and a plural key counts as resolved when its <c>other</c> form exists.
/// </remarks>
public static partial class LocalizationKeyCheck
{
	/// <summary>Compares the keys in use with the keys of the loaded language.</summary>
	/// <param name="localizer">The localizer with the language to check loaded.</param>
	/// <param name="keysInUse">The absolute keys the application uses.</param>
	/// <returns>The keys that do not resolve, and the keys of the language's files that nothing uses.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="localizer"/> or <paramref name="keysInUse"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// No language is loaded, so every key would read as unresolved.
	/// </exception>
	public static KeyCheckReport Check(Localizer localizer, IEnumerable<string> keysInUse)
	{
		ArgumentNullException.ThrowIfNull(localizer);
		ArgumentNullException.ThrowIfNull(keysInUse);

		if (!localizer.IsLanguageLoaded)
			throw new InvalidOperationException("Load the language before the check.");

		HashSet<string> used = new(StringComparer.Ordinal);
		List<string> unresolved = [];

		foreach (string rawKey in keysInUse)
		{
			string key = rawKey.TrimStart(LocalizationScope.AbsoluteKeyMarker);

			if (!used.Add(key))
				continue;

			if (!localizer.TryGetValue(key, out _) && !localizer.TryGetValue(key + ".other", out _))
				unresolved.Add(key);
		}

		string[] unused = [.. localizer.GetLoadedKeys().Where(key => !used.Contains(key)).Order(StringComparer.Ordinal)];

		return new KeyCheckReport([.. unresolved.Order(StringComparer.Ordinal)], unused);
	}

	/// <summary>Finds the absolute keys a XAML file uses through the <c>Localize</c> markup extension.</summary>
	/// <param name="xaml">The text of the XAML file.</param>
	/// <param name="options">
	/// The options the localizer was built with, whose <see cref="LocalizerOptions.TypeNameSuffixes"/> scope the keys,
	/// or <see langword="null"/> for <see cref="LocalizerOptions.Default"/>.
	/// </param>
	/// <returns>
	/// The keys, in the order of the file. A key without <c>~</c> gets the scope of the <c>x:Class</c> of the file,
	/// and a file without a class contributes only its absolute keys.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="xaml"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> FindKeysInXaml(string xaml, LocalizerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(xaml);

		IReadOnlyList<string> typeNameSuffixes = (options ?? LocalizerOptions.Default).TypeNameSuffixes;
		Match classMatch = ClassAttribute().Match(xaml);
		string? prefix = classMatch.Success ? LocalizationScope.PrefixOfTypeName(classMatch.Groups["class"].Value, typeNameSuffixes) : null;

		List<string> keys = [];

		foreach (Match match in LocalizeExtension().Matches(xaml))
		{
			string key = match.Groups["key"].Value;

			if (key.Length > 0 && key[0] == LocalizationScope.AbsoluteKeyMarker)
				keys.Add(key.TrimStart(LocalizationScope.AbsoluteKeyMarker));
			else if (prefix is not null)
				keys.Add(LocalizationScope.Compose(prefix, key));
		}

		return keys;
	}

	[GeneratedRegex("""x:Class\s*=\s*"(?<class>[^"]+)""", RegexOptions.CultureInvariant)]
	private static partial Regex ClassAttribute();

	[GeneratedRegex("""\{\s*(?:[\w.-]+:)?Localize(?:Extension)?\s+(?:Key\s*=\s*)?(?<key>[^\s,}]+)""", RegexOptions.CultureInvariant)]
	private static partial Regex LocalizeExtension();
}
