using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>The outcome of reading a color theme file: the theme, or the issue that stopped the read.</summary>
public sealed class ColorThemeReadResult
{
	internal ColorThemeReadResult(ColorTheme? theme, ColorThemeIssue? issue)
	{
		Theme = theme;
		Issue = issue;
	}

	/// <summary>The theme that the file describes, or <see langword="null"/> when <see cref="Issue"/> is set.</summary>
	public ColorTheme? Theme { get; }

	/// <summary>The problem that stopped the read, or <see langword="null"/> when <see cref="Theme"/> is set.</summary>
	public ColorThemeIssue? Issue { get; }

	/// <summary>Whether the read produced a theme.</summary>
	[MemberNotNullWhen(true, nameof(Theme))]
	[MemberNotNullWhen(false, nameof(Issue))]
	public bool Succeeded => Theme is not null;
}
