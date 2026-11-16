namespace Nickelony.CodeKit.Editor.Output;

/// <summary>Holds the choices of an <see cref="OutputLinkScanner"/>.</summary>
public sealed record OutputLinkScannerOptions
{
	private IReadOnlyList<string> _folders = [];
	private int _maxLineCharacters = 4096;

	/// <summary>The options that resolve relative paths against nothing and test files on disk.</summary>
	public static OutputLinkScannerOptions Default { get; } = new();

	/// <summary>
	/// The folders a relative path is looked for in, in order; the project that wrote the output comes first.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public IReadOnlyList<string> Folders
	{
		get => _folders;
		init => _folders = Array.AsReadOnly([.. value ?? throw new ArgumentNullException(nameof(Folders))]);
	}

	/// <summary>Tells whether a path names a file, or <see langword="null"/> to ask the disk.</summary>
	/// <remarks>
	/// A path is a link only to a file that exists, so a host that runs the scanner for every line of a long output
	/// supplies a function that does not touch the disk each time.
	/// </remarks>
	public Func<string, bool>? FileExists { get; init; }

	/// <summary>The longest line the scanner reads; a longer line has no links. 4,096 by default.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below one.</exception>
	public int MaxLineCharacters
	{
		get => _maxLineCharacters;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_maxLineCharacters = value;
		}
	}
}
