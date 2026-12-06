namespace Nickelony.Toolkit.Localization;

/// <summary>Builds the key of a string from the type that owns it.</summary>
/// <remarks>
/// A scoped key is <c>{first namespace segment}.{type name}.{key}</c>, so a string
/// of <c>TombEditor.ViewModels.SettingsViewModel</c> is <c>TombEditor.Settings.{key}</c>. The type name is used
/// as written and drops the configured suffixes it ends with, one after another. A key that starts with <c>~</c> is
/// absolute: the tilde is dropped and no scope is added.
/// </remarks>
public static class LocalizationScope
{
	/// <summary>The character that marks a key as absolute.</summary>
	public static char AbsoluteKeyMarker { get; } = '~';

	/// <summary>Returns the key prefix that a type scopes.</summary>
	/// <param name="type">The type that owns the strings.</param>
	/// <param name="typeNameSuffixes">
	/// The suffixes that the type name drops from its end, one after another; an empty list keeps the name.
	/// </param>
	/// <returns>The prefix, such as <c>TombEditor.Settings</c>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="type"/> or <paramref name="typeNameSuffixes"/> is <see langword="null"/>.
	/// </exception>
	public static string PrefixOf(Type type, IReadOnlyList<string> typeNameSuffixes)
	{
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(typeNameSuffixes);

		string name = type.Name;
		int arity = name.IndexOf('`', StringComparison.Ordinal);

		return PrefixOf(type.Namespace, arity < 0 ? name : name[..arity], typeNameSuffixes);
	}

	/// <summary>Returns the key prefix that a type name scopes.</summary>
	/// <param name="fullTypeName">The type name with its namespace, such as the <c>x:Class</c> of a XAML file.</param>
	/// <param name="typeNameSuffixes">
	/// The suffixes that the type name drops from its end, one after another; an empty list keeps the name.
	/// </param>
	/// <returns>The prefix.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="fullTypeName"/> or <paramref name="typeNameSuffixes"/> is <see langword="null"/>.
	/// </exception>
	public static string PrefixOfTypeName(string fullTypeName, IReadOnlyList<string> typeNameSuffixes)
	{
		ArgumentNullException.ThrowIfNull(fullTypeName);
		ArgumentNullException.ThrowIfNull(typeNameSuffixes);

		int lastDot = fullTypeName.LastIndexOf('.');

		return lastDot < 0
			? PrefixOf(null, fullTypeName, typeNameSuffixes)
			: PrefixOf(fullTypeName[..lastDot], fullTypeName[(lastDot + 1)..], typeNameSuffixes);
	}

	/// <summary>Adds the scope of a prefix to a key, unless the key is absolute.</summary>
	/// <param name="prefix">The prefix of a scope.</param>
	/// <param name="key">The key, which starts with <c>~</c> when it is absolute.</param>
	/// <returns>The key to look up.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="prefix"/> or <paramref name="key"/> is <see langword="null"/>.
	/// </exception>
	public static string Compose(string prefix, string key)
	{
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(key);

		if (key.Length > 0 && key[0] == AbsoluteKeyMarker)
			return key.TrimStart(AbsoluteKeyMarker);

		return prefix.Length == 0 ? key : prefix + "." + key;
	}

	private static string PrefixOf(string? namespaceName, string typeName, IReadOnlyList<string> typeNameSuffixes)
	{
		string component = DropSuffix(typeName, typeNameSuffixes);

		int firstDot = namespaceName?.IndexOf('.', StringComparison.Ordinal) ?? -1;
		string? root = firstDot < 0 ? namespaceName : namespaceName?[..firstDot];

		return string.IsNullOrEmpty(root) ? component : root + "." + component;
	}

	// The suffixes stack, as in MainWindowViewModel, so the name drops one while another is left at its end: the view model of MainWindow and
	// the window share the scope Main.
	private static string DropSuffix(string typeName, IReadOnlyList<string> typeNameSuffixes)
	{
		string name = typeName;

		while (FindSuffix(name, typeNameSuffixes) is { } suffix)
			name = name[..^suffix.Length];

		return name;
	}

	// The first suffix of the list that the name ends with and that leaves something of the name.
	private static string? FindSuffix(string name, IReadOnlyList<string> typeNameSuffixes)
	{
		foreach (string suffix in typeNameSuffixes)
		{
			if (!string.IsNullOrEmpty(suffix) && name.Length > suffix.Length && name.EndsWith(suffix, StringComparison.Ordinal))
				return suffix;
		}

		return null;
	}
}
