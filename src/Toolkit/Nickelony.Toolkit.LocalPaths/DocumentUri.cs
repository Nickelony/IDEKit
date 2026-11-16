using System.Diagnostics.CodeAnalysis;
using LocalPathRules = Nickelony.Toolkit.LocalPaths.LocalPath;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>
/// Names one document by the URI a language server uses for it, whether the document is a file on disk or not.
/// </summary>
/// <remarks>
/// A <c>file</c> URI carries the normalized local path it names, and its text
/// is the form <see cref="FileUriConversion.FromPath"/> builds for that path. A URI of any other scheme is opaque
/// text with no local path: only the scheme is lowercased and the percent-escapes are uppercased. Equality is ordinal
/// over the normalized text, so two URIs built from one spelling are equal and hash alike, which makes the type
/// a safe key of a record or a default dictionary. Whether two different spellings name one document,
/// such as two paths that differ by case, depends on the case rules of a host, so compare, hash and order documents
/// with <see cref="DocumentIdentityPolicy.Comparer"/> wherever a host's policy applies.
/// </remarks>
public sealed class DocumentUri : IEquatable<DocumentUri>
{
	private const string FileScheme = "file";
	private const string UntitledScheme = "untitled";

	private readonly string _text;

	private DocumentUri(string scheme, string text, string? localPath)
	{
		Scheme = scheme;
		LocalPath = localPath;

		_text = text;
	}

	/// <summary>The scheme of the URI in lowercase, such as <c>file</c> or <c>untitled</c>.</summary>
	public string Scheme { get; }

	/// <summary>
	/// The normalized local path of a <c>file</c> URI, or <see langword="null"/> for any other scheme.
	/// </summary>
	public string? LocalPath { get; }

	/// <summary>
	/// Whether the URI has the <c>file</c> scheme, which is when <see cref="LocalPath"/> is not <see langword="null"/>.
	/// </summary>
	[MemberNotNullWhen(true, nameof(LocalPath))]
	public bool IsFile => LocalPath is not null;

	/// <summary>Creates the <c>file</c> URI of a fully qualified local path.</summary>
	/// <param name="filePath">The fully qualified local file path.</param>
	/// <returns>The URI, whose <see cref="LocalPath"/> is the normalized path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="filePath"/> is one of the following:
	/// <list type="bullet">
	/// <item><description>Empty or whitespace-only.</description></item>
	/// <item><description>Relative.</description></item>
	/// <item><description>Invalid on the current platform.</description></item>
	/// </list>
	/// </exception>
	/// <exception cref="PathTooLongException">
	/// The resolved absolute path exceeds the platform-specific maximum length.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// <paramref name="filePath"/> contains a colon that is not part of a volume identifier, or names a device
	/// on Windows.
	/// </exception>
	/// <exception cref="UriFormatException">The resolved path cannot be represented as a file URI.</exception>
	public static DocumentUri FromLocalPath(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		string normalizedPath = LocalPathRules.Normalize(filePath);
		return new DocumentUri(FileScheme, FileUriConversion.FromNormalizedPath(normalizedPath), normalizedPath);
	}

	/// <summary>
	/// Tries to read the text of a URI that a server, a host or a persisted state named a document with.
	/// </summary>
	/// <param name="text">The URI text.</param>
	/// <param name="authority">
	/// Whether a <c>file</c> URI with a remote authority may become a UNC path on Windows.
	/// </param>
	/// <param name="documentUri">The URI when successful; otherwise, <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the text is a URI this type can name; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A <c>file</c>
	/// URI is read through <see cref="FileUriConversion.TryGetPath(string?, FileUriAuthorityPolicy, out string)"/>,
	/// so the same text is rejected here: a remote authority under <see cref="FileUriAuthorityPolicy.LocalOnly"/>,
	/// a stream name, or a device on Windows. Any other URI needs a scheme of letters, digits, plus signs,
	/// hyphens and dots that opens with a letter, followed by a colon and a non-empty remainder without a space,
	/// a backslash or a control character. A single-letter scheme is the drive of a Windows path, whether a separator
	/// follows it or not (<c>C:\a.cs</c>, <c>C:/a.cs</c>, <c>C:a.cs</c>), and no URI. The authority has no effect
	/// on a scheme other than <c>file</c>. Leading whitespace makes the text no URI.
	/// </remarks>
	public static bool TryParse(string? text, FileUriAuthorityPolicy authority, [NotNullWhen(true)] out DocumentUri? documentUri)
	{
		documentUri = null;

		if (string.IsNullOrEmpty(text))
			return false;

		int colon = text.IndexOf(':', StringComparison.Ordinal);

		// A single letter is the drive of a Windows path such as C:\a.cs, C:/a.cs or the drive-relative C:..\a.cs, which no scheme of a document
		// uses. Read as a scheme, a drive-relative path would be an opaque URI that no check against a folder can test.
		if (colon <= 1 || colon == text.Length - 1 || !IsSchemeText(text.AsSpan(0, colon)))
			return false;

		if (text.AsSpan(0, colon).Equals(FileScheme, StringComparison.OrdinalIgnoreCase))
			return TryParseFile(text, authority, out documentUri);

		if (!IsOpaqueText(text.AsSpan(colon + 1)))
			return false;

		documentUri = new DocumentUri(text[..colon].ToLowerInvariant(), NormalizeOpaque(text, colon), localPath: null);
		return true;
	}

	/// <summary>
	/// Creates the URI of a document that has no file yet, such as a new document the user has not saved.
	/// </summary>
	/// <param name="name">
	/// The name that tells the document from other untitled documents, such as <c>Untitled-1</c>.
	/// </param>
	/// <returns>
	/// The <c>untitled</c> URI, whose text escapes every character of <paramref name="name"/> that a URI reserves.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or whitespace-only.</exception>
	public static DocumentUri Untitled(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (string.IsNullOrWhiteSpace(name))
			throw new ArgumentException("The name must not be empty.", nameof(name));

		return new DocumentUri(UntitledScheme, UntitledScheme + ":" + Uri.EscapeDataString(name), localPath: null);
	}

	/// <summary>Determines whether two URIs have the same normalized text.</summary>
	/// <param name="left">The first URI, or <see langword="null"/>.</param>
	/// <param name="right">The second URI, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when both are <see langword="null"/>
	/// or their text is equal; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool operator ==(DocumentUri? left, DocumentUri? right) => left is null ? right is null : left.Equals(right);

	/// <summary>Determines whether two URIs differ in their normalized text.</summary>
	/// <param name="left">The first URI, or <see langword="null"/>.</param>
	/// <param name="right">The second URI, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when exactly one is <see langword="null"/>
	/// or their text differs; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool operator !=(DocumentUri? left, DocumentUri? right) => !(left == right);

	/// <summary>Determines whether another URI has the same normalized text.</summary>
	/// <param name="other">The URI to compare with, or <see langword="null"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the text is equal, compared ordinally; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Every <see cref="DocumentIdentityPolicy"/> treats URIs that are equal here as one document, so a policy
	/// only widens this equality.
	/// </remarks>
	public bool Equals(DocumentUri? other) =>
		other is not null && (ReferenceEquals(this, other) || string.Equals(_text, other._text, StringComparison.Ordinal));

	/// <inheritdoc cref="Equals(DocumentUri?)"/>
	public override bool Equals(object? obj) => obj is DocumentUri other && Equals(other);

	/// <summary>
	/// Returns a hash code over the normalized text, which is the same for every URI that is equal to this one.
	/// </summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_text);

	/// <summary>Returns the text a server sees as the URI of the document.</summary>
	/// <returns>
	/// The URI text, which <see cref="TryParse"/> reads back to the same document, a UNC path
	/// under <see cref="FileUriAuthorityPolicy.AllowRemote"/>.
	/// </returns>
	public override string ToString() => _text;

	private static bool TryParseFile(string text, FileUriAuthorityPolicy authority, out DocumentUri? documentUri)
	{
		documentUri = null;

		if (!FileUriConversion.TryGetPath(text, authority, out string normalizedPath))
			return false;

		try
		{
			documentUri = new DocumentUri(FileScheme, FileUriConversion.FromNormalizedPath(normalizedPath), normalizedPath);
			return true;
		}
		catch (UriFormatException)
		{
			// A path that was read from a URI but cannot be written back as one is not a path this type can name.
			return false;
		}
	}

	// RFC 3986: ALPHA *( ALPHA / DIGIT / "+" / "-" / "." ).
	private static bool IsSchemeText(ReadOnlySpan<char> scheme)
	{
		if (!char.IsAsciiLetter(scheme[0]))
			return false;

		foreach (char character in scheme)
		{
			if (!char.IsAsciiLetterOrDigit(character) && character is not ('+' or '-' or '.'))
				return false;
		}

		return true;
	}

	// The remainder is opaque, so only what no URI contains is rejected: a space, a backslash and the control characters.
	private static bool IsOpaqueText(ReadOnlySpan<char> remainder)
	{
		foreach (char character in remainder)
		{
			if (character is <= ' ' or '\u007F' or '\\')
				return false;
		}

		return true;
	}

	private static string NormalizeOpaque(string text, int colon)
	{
		char[] buffer = text.ToCharArray();

		for (int i = 0; i < colon; i++)
			buffer[i] = char.ToLowerInvariant(buffer[i]);

		for (int i = colon + 1; i + 2 < buffer.Length; i++)
		{
			if (buffer[i] != '%' || !char.IsAsciiHexDigit(buffer[i + 1]) || !char.IsAsciiHexDigit(buffer[i + 2]))
				continue;

			buffer[i + 1] = char.ToUpperInvariant(buffer[i + 1]);
			buffer[i + 2] = char.ToUpperInvariant(buffer[i + 2]);

			i += 2;
		}

		return new string(buffer);
	}
}
