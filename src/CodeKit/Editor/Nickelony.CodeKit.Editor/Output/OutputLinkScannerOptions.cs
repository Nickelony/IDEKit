namespace Nickelony.CodeKit.Editor.Output;

/// <summary>Holds the choices of an <see cref="OutputLinkScanner"/>.</summary>
public sealed record OutputLinkScannerOptions
{
	private IReadOnlyList<string> _folders = [];
	private IReadOnlyList<string> _allowedUncHosts = [];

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

	/// <summary>
	/// The names of the hosts whose UNC paths (<c>\\host\share\File.cs</c> or <c>//host/share/File.cs</c>)
	/// the scanner tests; none by default, compared without regard to case.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value or an entry is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An entry is empty or white space.</exception>
	/// <remarks>
	/// Output can echo any path, and testing a UNC path makes the machine contact its host,
	/// which can block for many seconds and send the user's credentials to a host that the output chose. A UNC path
	/// whose host is not listed is no link and is never passed to <see cref="FileExists"/>. A device path (<c>\\.\</c>,
	/// <c>\\?\</c> or the NT spelling <c>\??\</c>) is no link whatever the list holds, except an extended UNC
	/// path (<c>\\?\UNC\host\share</c>), which counts as a UNC path of its host. The test reads the written spelling,
	/// so it holds on every platform.
	/// </remarks>
	public IReadOnlyList<string> AllowedUncHosts
	{
		get => _allowedUncHosts;
		init
		{
			string[] hosts = [.. value ?? throw new ArgumentNullException(nameof(AllowedUncHosts))];

			// An empty entry would allow the empty host of a path such as ///x.
			foreach (string host in hosts)
				ArgumentException.ThrowIfNullOrWhiteSpace(host, nameof(AllowedUncHosts));

			_allowedUncHosts = Array.AsReadOnly(hosts);
		}
	}

	/// <summary>Tells whether a path names a file, or <see langword="null"/> to ask the disk.</summary>
	/// <remarks>
	/// A path is a link only to a file that exists, so a host that runs the scanner for every line
	/// of a long output supplies a function that does not touch the disk each time. A UNC or device path reaches
	/// it only as <see cref="AllowedUncHosts"/> allows.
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
