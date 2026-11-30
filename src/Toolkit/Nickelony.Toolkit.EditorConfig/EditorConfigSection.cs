namespace Nickelony.Toolkit.EditorConfig;

/// <summary>One section of an <c>.editorconfig</c> file: its glob and its properties in file order.</summary>
/// <param name="Glob">The matcher of the section header.</param>
internal sealed record EditorConfigSection(EditorConfigGlob Glob)
{
	/// <summary>
	/// The properties of the section in file order, so a later property of one key replaces an earlier one.
	/// </summary>
	internal List<(string Key, string Value)> Properties { get; } = [];
}
