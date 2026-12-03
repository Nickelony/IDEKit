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
	public string? FallbackLanguageTag { get; init; } = "en";

	/// <summary>The suffixes that a type name drops when it becomes the scope of a key.</summary>
	/// <remarks>
	/// <para>
	/// The default is <c>ViewModel</c>, so <c>SettingsViewModel</c> scopes the keys of <c>Settings</c>. A type name is
	/// otherwise used as written.
	/// </para>
	/// <para>
	/// A name drops the first suffix of the list that it ends with, and again while another suffix is left at its end,
	/// as long as something is left of the name. A host whose view types end in <c>View</c>, <c>Window</c>,
	/// <c>Page</c> or <c>Dialog</c> lists them all, so the strings of <c>SettingsDialog</c> and of
	/// <c>SettingsViewModel</c> share the scope <c>Settings</c>, and those of <c>MainWindow</c> and of
	/// <c>MainWindowViewModel</c> share the scope <c>Main</c>. The match is ordinal and case sensitive. An empty list
	/// keeps every name as written.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> TypeNameSuffixes { get; init; } = ["ViewModel"];
}
