namespace Nickelony.CodeKit.Text.Diagnostics;

/// <summary>Names the annotations that change how an editor draws the text of a diagnostic.</summary>
/// <remarks>
/// A diagnostic can carry both tags. The values are stable identifiers for persistence and equality checks,
/// and a protocol package maps its own tag numbers explicitly instead of casting them into this enum.
/// The flags can grow as a protocol adds another annotation of a diagnostic, and an existing flag keeps its value.
/// </remarks>
[Flags]
public enum DiagnosticTags
{
	/// <summary>The diagnostic has no tag.</summary>
	None = 0,

	/// <summary>The text is unused or unnecessary, so an editor fades it.</summary>
	Unnecessary = 1,

	/// <summary>The text is deprecated, so an editor strikes it through.</summary>
	Deprecated = 2,
}
