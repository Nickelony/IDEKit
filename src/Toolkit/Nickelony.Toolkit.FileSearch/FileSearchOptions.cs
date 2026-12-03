using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>What the host adds to a search: the text of its open documents and the encodings of its files.</summary>
public sealed record FileSearchOptions
{
	private readonly IReadOnlyList<TextEncoding> _noBomEncodings = [TextEncoding.Utf8];

	/// <summary>
	/// The options that read every file from disk and decode a file without a byte-order mark as UTF-8 only.
	/// </summary>
	public static FileSearchOptions Default { get; } = new();

	/// <summary>
	/// Returns the unsaved text of the open document that shows a file, or <see langword="null"/> to read
	/// the file from disk; defaults to <see langword="null"/>, which reads every file from disk.
	/// </summary>
	/// <remarks>
	/// The search calls it on a thread of the pool, once per file the walk lists, so it must be thread-safe and quick.
	/// A host that must read its editors on the UI thread copies their text into a dictionary before the search
	/// and answers from it.
	/// </remarks>
	public Func<string, string?>? GetUnsavedText { get; init; }

	/// <summary>
	/// The candidate encodings for a file without a byte-order mark, in order of preference;
	/// defaults to <c>UTF-8</c> only.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The list is empty or names an encoding twice.</exception>
	/// <remarks>
	/// A file that none of the candidates decodes is skipped. A host that opens its documents with an ANSI fallback
	/// passes the same list, so the search reads a file the way the editor does.
	/// </remarks>
	public IReadOnlyList<TextEncoding> NoBomEncodings
	{
		get => _noBomEncodings;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			TextFileCodec.ValidateNoBomEncodings(value);
			_noBomEncodings = value;
		}
	}
}
