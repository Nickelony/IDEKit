namespace Nickelony.Toolkit.Localization;

/// <summary>Sets what a <see cref="Localizer"/> takes from its host.</summary>
public sealed record LocalizerOptions
{
	/// <summary>
	/// The options with every member at its default; a host overrides only the members it needs
	/// with a <c>with</c> expression.
	/// </summary>
	public static LocalizerOptions Default { get; } = new();

	/// <summary>
	/// The files to read when a language loads, so the first lookup finds them in memory; the others load
	/// on their first lookup.
	/// </summary>
	public IReadOnlyList<string> PreloadedFiles { get; init; } = [];

	/// <summary>
	/// The language every lookup ends with when the requested language and its parents lack a string,
	/// or <see langword="null"/> for none.
	/// </summary>
	/// <remarks>
	/// The default is <c>en</c>.
	/// </remarks>
	public string? FallbackLanguage { get; init; } = "en";

	/// <summary>The suffix that a type name drops when it becomes the scope of a key.</summary>
	/// <remarks>
	/// The default is <c>ViewModel</c>, so <c>SettingsViewModel</c> scopes the keys of <c>Settings</c>. A type name
	/// is otherwise used as written.
	/// </remarks>
	public string TypeNameSuffix { get; init; } = "ViewModel";
}
