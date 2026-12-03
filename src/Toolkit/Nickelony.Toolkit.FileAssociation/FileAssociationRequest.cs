namespace Nickelony.Toolkit.FileAssociation;

/// <summary>Describes the association of one file extension with an application.</summary>
/// <remarks>
/// <para>
/// Every platform reads the same fields,
/// so a host fills one request and passes it to <see cref="FileAssociationService"/> everywhere. The extension,
/// the executable and the description are required. A string that ends up in a registry value, a desktop entry
/// or a property list rejects a control character, so a description cannot add a line to a file.
/// </para>
/// <para>
/// <see cref="IconPath"/> names the icon of the files on Windows, and the icon of the application entry on Linux,
/// where the file manager picks a file icon from the icon theme. <see cref="IconName"/> names a theme icon
/// for the Linux entry instead.
/// </para>
/// </remarks>
public sealed record FileAssociationRequest
{
	private const int MaxExtensionCharacters = 32;
	private const int MaxIdentifierCharacters = 64;
	private const int MaxIconNameCharacters = 128;

	private static readonly HashSet<string> s_reservedIdentifiers = new(StringComparer.OrdinalIgnoreCase)
	{
		"AllFilesystemObjects",
		"Applications",
		"CLSID",
		"Directory",
		"Drive",
		"Folder",
		"Interface",
		"SystemFileAssociations",
		"TypeLib",
	};

	private readonly string _extension = string.Empty;
	private readonly string _executablePath = string.Empty;
	private readonly string _description = string.Empty;

	private readonly string? _iconPath;
	private readonly string? _iconName;
	private readonly string? _identifier;

	/// <summary>The extension with its leading dot, such as <c>.prj2</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The value is one of the following:
	/// <list type="bullet">
	/// <item><description>Lacks the leading dot.</description></item>
	/// <item><description>Is longer than 32 characters.</description></item>
	/// <item>
	/// <description>
	/// Holds a character other than a letter, a digit, <c>_</c>, <c>-</c>, <c>+</c> or <c>~</c> after the dot.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public required string Extension
	{
		get => _extension;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Extension));
			_extension = ValidateExtension(value, nameof(Extension));
		}
	}

	/// <summary>The full path of the executable that opens the files.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The value is one of the following:
	/// <list type="bullet">
	/// <item><description>Blank.</description></item>
	/// <item><description>Not a fully qualified path.</description></item>
	/// <item><description>Holds a control character.</description></item>
	/// </list>
	/// </exception>
	public required string ExecutablePath
	{
		get => _executablePath;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(ExecutablePath));
			_executablePath = ValidatePath(value, nameof(ExecutablePath));
		}
	}

	/// <summary>The name of the file type that a file manager shows, such as <c>TombEditor Project File</c>.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is blank or holds a control character.</exception>
	public required string Description
	{
		get => _description;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Description));
			_description = ValidateText(value, nameof(Description));
		}
	}

	/// <summary>The full path of the icon file, or <see langword="null"/> to show the icon of the executable.</summary>
	/// <exception cref="ArgumentException">
	/// The value is one of the following:
	/// <list type="bullet">
	/// <item><description>Blank.</description></item>
	/// <item><description>Not a fully qualified path.</description></item>
	/// <item><description>Holds a control character.</description></item>
	/// </list>
	/// </exception>
	public string? IconPath
	{
		get => _iconPath;
		init => _iconPath = value is null ? null : ValidatePath(value, nameof(IconPath));
	}

	/// <summary>
	/// The name of an icon of the icon theme, such as the one that <c>Nickelony.Toolkit.NativeIcons</c> installs,
	/// or <see langword="null"/> to use <see cref="IconPath"/>.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The value is one of the following:
	/// <list type="bullet">
	/// <item><description>Empty.</description></item>
	/// <item><description>Longer than 128 characters.</description></item>
	/// <item>
	/// <description>
	/// Holds a character other than a letter, a digit, <c>.</c>, <c>_</c>, <c>-</c> or <c>+</c>.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// Linux writes the name as the <c>Icon</c> key of the desktop entry, and the entry
	/// then ignores <see cref="IconPath"/>, because the theme holds the icon at every size. Windows and macOS ignore
	/// the name.
	/// </remarks>
	public string? IconName
	{
		get => _iconName;
		init => _iconName = value is null ? null : ValidateIconName(value, nameof(IconName));
	}

	/// <summary>
	/// The name that identifies the association in the operating system: the programmatic identifier on Windows
	/// and the stem of the desktop entry on Linux.
	/// </summary>
	/// <exception cref="ArgumentException">
	/// The value is one of the following:
	/// <list type="bullet">
	/// <item><description>Longer than 64 characters.</description></item>
	/// <item>
	/// <description>Holds a character other than a letter, a digit, <c>.</c>, <c>_</c> or <c>-</c>.</description>
	/// </item>
	/// <item><description>Starts with a dot.</description></item>
	/// <item><description>Names a key that the system keeps, such as <c>CLSID</c>.</description></item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// <see langword="null"/> derives it from the executable name and the extension.
	/// </remarks>
	public string? Identifier
	{
		get => _identifier;
		init => _identifier = value is null ? null : ValidateIdentifier(value, nameof(Identifier));
	}

	/// <summary>
	/// Whether <see cref="FileAssociationService.Set"/> on Windows deletes
	/// the choice that the user made for the extension in the Windows settings, so that this association takes effect;
	/// the default is <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The shell stores the program that a user picked for an extension
	/// apart from the classes registration, and that choice overrides every registration. Without this opt-in,
	/// <see cref="FileAssociationService.Set"/> registers the association, leaves the choice alone,
	/// and ends as <see cref="FileAssociationOutcome.OverriddenByUserChoice"/> when the choice names another program.
	/// </para>
	/// <para>
	/// Set it after the user asked this application to become the program for the extension. A choice that names
	/// this association is never deleted. Platforms other than Windows ignore it.
	/// </para>
	/// </remarks>
	public bool ReplaceUserChoice { get; init; }

	/// <summary>Validates an extension the way <see cref="Extension"/> does.</summary>
	/// <param name="extension">The extension to check.</param>
	/// <param name="parameterName">The name of the parameter that the exception reports.</param>
	/// <returns>The extension.</returns>
	/// <exception cref="ArgumentException">The extension is not valid.</exception>
	internal static string ValidateExtension(string extension, string parameterName)
	{
		if (extension.Length is < 2 or > MaxExtensionCharacters || extension[0] != '.')
			throw new ArgumentException($"The extension must be a dot and from 1 to {MaxExtensionCharacters - 1} characters.", parameterName);

		foreach (char character in extension.AsSpan(1))
		{
			if (!(char.IsAsciiLetterOrDigit(character) || character is '_' or '-' or '+' or '~'))
				throw new ArgumentException($"The extension '{extension}' holds the character '{character}'.", parameterName);
		}

		return extension;
	}

	/// <summary>
	/// Resolves the identifier of this request as <see cref="ResolveIdentifier(string, string, string?)"/> does.
	/// </summary>
	internal string ResolveIdentifier() => ResolveIdentifier(_executablePath, _extension, _identifier);

	/// <summary>
	/// Resolves the identifier that names an association: <paramref name="identifier"/> when given,
	/// otherwise the one composed from the executable name and the extension.
	/// </summary>
	/// <param name="executablePath">The full path of the executable.</param>
	/// <param name="extension">The extension with its leading dot.</param>
	/// <param name="identifier">The explicit identifier, or <see langword="null"/>.</param>
	/// <returns>The identifier.</returns>
	/// <exception cref="ArgumentException">The extension, the path or the identifier is not valid.</exception>
	internal static string ResolveIdentifier(string executablePath, string extension, string? identifier)
	{
		_ = ValidateExtension(extension, nameof(extension));
		_ = ValidatePath(executablePath, nameof(executablePath));

		if (identifier is not null)
			return ValidateIdentifier(identifier, nameof(identifier));

		string name = $"{Path.GetFileNameWithoutExtension(executablePath)}.{extension[1..]}";
		char[] characters = [.. name.Select(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' ? character : '_')];

		string composed =
			characters.Length > MaxIdentifierCharacters
				? new string(characters, characters.Length - MaxIdentifierCharacters, MaxIdentifierCharacters)
				: new string(characters);

		return ValidateIdentifier(composed, nameof(executablePath));
	}

	private static string ValidateIdentifier(string value, string parameterName)
	{
		if (value.Length is 0 or > MaxIdentifierCharacters)
			throw new ArgumentException($"The identifier must be from 1 to {MaxIdentifierCharacters} characters.", parameterName);

		foreach (char character in value)
		{
			if (!(char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
				throw new ArgumentException($"The identifier '{value}' holds the character '{character}'.", parameterName);
		}

		// A name that starts with a dot is the key of an extension, and a reserved name is a key that the system keeps.
		if (value[0] == '.' || s_reservedIdentifiers.Contains(value))
			throw new ArgumentException($"The identifier '{value}' is the key of an extension or a key that the system keeps.", parameterName);

		return value;
	}

	private static string ValidateIconName(string value, string parameterName)
	{
		if (value.Length is 0 or > MaxIconNameCharacters)
			throw new ArgumentException($"The icon name must be from 1 to {MaxIconNameCharacters} characters.", parameterName);

		foreach (char character in value)
		{
			if (!(char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-' or '+'))
				throw new ArgumentException($"The icon name '{value}' holds the character '{character}'.", parameterName);
		}

		return value;
	}

	private static string ValidateText(string value, string parameterName)
	{
		if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl))
			throw new ArgumentException("The text must not be blank or hold a control character.", parameterName);

		return value;
	}

	private static string ValidatePath(string value, string parameterName)
	{
		if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl) || !Path.IsPathFullyQualified(value))
			throw new ArgumentException("The path must be fully qualified and hold no control character.", parameterName);

		return value;
	}
}
