namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>Specifies indentation and whitespace preferences for document formatting.</summary>
/// <remarks>
/// A provider that has no use for an option ignores it. A language-server provider sends the options that are set,
/// and leaves the others out of its request.
/// </remarks>
public sealed record FormattingOptions
{
	/// <summary>The default indentation width, used when a supplied width is less than one.</summary>
	public static int DefaultTabSize => 4;

	private readonly int _tabSize = DefaultTabSize;

	/// <summary>
	/// The options a host uses when it has no preference: a tab size of <see cref="DefaultTabSize"/>,
	/// indented with spaces.
	/// </summary>
	public static FormattingOptions Default { get; } = new();

	/// <summary>The width of a tab in spaces; a value less than one uses <see cref="DefaultTabSize"/>.</summary>
	public int TabSize
	{
		get => _tabSize;
		init => _tabSize = value > 0 ? value : DefaultTabSize;
	}

	/// <summary><see langword="true"/> to indent with spaces; otherwise, tabs.</summary>
	public bool InsertSpaces { get; init; } = true;

	/// <summary>
	/// <see langword="true"/> to trim trailing whitespace on each line,
	/// <see langword="false"/> to keep it, or <see langword="null"/> (the default) to leave the choice to the provider.
	/// </summary>
	public bool? TrimTrailingWhitespace { get; init; }

	/// <summary>
	/// <see langword="true"/> to insert a final line terminator, <see langword="false"/> to keep the end of the file,
	/// or <see langword="null"/> (the default) to leave the choice to the provider.
	/// </summary>
	public bool? InsertFinalNewline { get; init; }

	/// <summary>
	/// <see langword="true"/> to trim the line
	/// terminators after the final one, <see langword="false"/> to keep them, or <see langword="null"/> (the default)
	/// to leave the choice to the provider.
	/// </summary>
	public bool? TrimFinalNewlines { get; init; }
}
