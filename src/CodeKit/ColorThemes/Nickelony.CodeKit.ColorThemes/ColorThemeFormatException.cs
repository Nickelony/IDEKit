namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// Carries the issue of a theme file out of the reading steps to the entry point, which turns it into a result.
/// </summary>
internal sealed class ColorThemeFormatException : Exception
{
	internal ColorThemeFormatException(ColorThemeIssue issue)
		: base(issue.Message)
	{
		Issue = issue;
	}

	internal ColorThemeIssue Issue { get; }
}
