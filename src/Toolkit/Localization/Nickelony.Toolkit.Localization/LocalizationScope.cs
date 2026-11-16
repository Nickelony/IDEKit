namespace Nickelony.Toolkit.Localization;

/// <summary>Builds the key of a string from the type that owns it.</summary>
/// <remarks>
/// A scoped key is <c>{first namespace segment}.{type name}.{key}</c>, so a string
/// of <c>TombEditor.ViewModels.SettingsViewModel</c> is <c>TombEditor.Settings.{key}</c>. The type name is used
/// as written and drops only the configured suffix. A key that starts with <c>~</c> is absolute: the tilde is dropped
/// and no scope is added.
/// </remarks>
public static class LocalizationScope
{
	/// <summary>The character that marks a key as absolute.</summary>
	public static char AbsoluteKeyMarker { get; } = '~';

	/// <summary>Returns the key prefix that a type scopes.</summary>
	/// <param name="type">The type that owns the strings.</param>
	/// <param name="typeNameSuffix">
	/// The suffix that the type name drops, or <see langword="null"/> to keep the name.
	/// </param>
	/// <returns>The prefix, such as <c>TombEditor.Settings</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
	public static string PrefixOf(Type type, string? typeNameSuffix)
	{
		ArgumentNullException.ThrowIfNull(type);

		string name = type.Name;
		int arity = name.IndexOf('`', StringComparison.Ordinal);

		return PrefixOf(type.Namespace, arity < 0 ? name : name[..arity], typeNameSuffix);
	}

	/// <summary>Returns the key prefix that a type name scopes.</summary>
	/// <param name="fullTypeName">The type name with its namespace, such as the <c>x:Class</c> of a XAML file.</param>
	/// <param name="typeNameSuffix">
	/// The suffix that the type name drops, or <see langword="null"/> to keep the name.
	/// </param>
	/// <returns>The prefix.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="fullTypeName"/> is <see langword="null"/>.</exception>
	public static string PrefixOfTypeName(string fullTypeName, string? typeNameSuffix)
	{
		ArgumentNullException.ThrowIfNull(fullTypeName);

		int lastDot = fullTypeName.LastIndexOf('.');

		return lastDot < 0
			? PrefixOf(null, fullTypeName, typeNameSuffix)
			: PrefixOf(fullTypeName[..lastDot], fullTypeName[(lastDot + 1)..], typeNameSuffix);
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

	private static string PrefixOf(string? namespaceName, string typeName, string? typeNameSuffix)
	{
		string component =
			!string.IsNullOrEmpty(typeNameSuffix)
			&& typeName.Length > typeNameSuffix.Length
			&& typeName.EndsWith(typeNameSuffix, StringComparison.Ordinal)
				? typeName[..^typeNameSuffix.Length]
				: typeName;

		int firstDot = namespaceName?.IndexOf('.', StringComparison.Ordinal) ?? -1;
		string? root = firstDot < 0 ? namespaceName : namespaceName?[..firstDot];

		return string.IsNullOrEmpty(root) ? component : root + "." + component;
	}
}
