namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Specifies indentation preferences for document formatting.</summary>
/// <remarks>
/// The record carries the indentation options the language-server client sends. Trimming trailing whitespace and inserting a final line
/// terminator are not part of it.
/// </remarks>
public sealed record FormattingOptions
{
	/// <summary>The default indentation width, used when a supplied width is less than one.</summary>
	public static int DefaultTabSize => 4;

	private readonly int _tabSize = DefaultTabSize;

	/// <summary>The options a host uses when it has no preference: a tab size of <see cref="DefaultTabSize"/>, indented with spaces.</summary>
	public static FormattingOptions Default { get; } = new();

	/// <summary>The width of a tab in spaces. A value less than one uses <see cref="DefaultTabSize"/>.</summary>
	public int TabSize
	{
		get => _tabSize;
		init => _tabSize = value > 0 ? value : DefaultTabSize;
	}

	/// <summary><see langword="true"/> to indent with spaces; otherwise, tabs.</summary>
	public bool InsertSpaces { get; init; } = true;
}
