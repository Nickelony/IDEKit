using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Checks one file name against the rules of a file system, and compares two names the way that file system does.
/// </summary>
/// <remarks>
/// A name that breaks a rule of the system is an error, and a name that works but surprises, such as a leading dot
/// that hides the item on Unix, is a warning. A name is never trimmed or changed silently. The preset for the current
/// platform is a guess about the volume; a host that knows better picks the style of the volume,
/// or <see cref="Portable"/> for a name that must be valid everywhere.
/// </remarks>
public sealed partial class FileNamePolicy
{
	private const int MaxNameLength = 255;

	private FileNamePolicy(FileNameStyle style) => Style = style;

	/// <summary>The rules of Windows.</summary>
	public static FileNamePolicy Windows { get; } = new(FileNameStyle.Windows);

	/// <summary>The rules of Linux.</summary>
	public static FileNamePolicy Linux { get; } = new(FileNameStyle.Linux);

	/// <summary>The rules of macOS.</summary>
	public static FileNamePolicy MacOS { get; } = new(FileNameStyle.MacOS);

	/// <summary>
	/// The strictest union of the rules, which compares names ignoring case and in Unicode normalization form C, so two
	/// names that differ only that way are one name.
	/// </summary>
	public static FileNamePolicy Portable { get; } = new(FileNameStyle.Portable);

	/// <summary>The rules of the operating system that runs the process.</summary>
	public static FileNamePolicy ForCurrentPlatform =>
		OperatingSystem.IsWindows() ? Windows
		: OperatingSystem.IsMacOS() ? MacOS
		: Linux;

	/// <summary>Which rules the policy applies.</summary>
	public FileNameStyle Style { get; }

	/// <summary>
	/// The comparison of file names that matches the style: case-insensitive on Windows,
	/// macOS and in the portable style.
	/// </summary>
	public LocalPathComparisonPolicy PathComparison => new(Style != FileNameStyle.Linux);

	/// <summary>Tells whether two names are the same name on a file system of this style.</summary>
	/// <param name="left">The first name.</param>
	/// <param name="right">The second name.</param>
	/// <returns>
	/// <see langword="true"/> when the names are equal ignoring case on Windows, macOS and in the portable style,
	/// which also compares names in Unicode normalization form C, because macOS stores a name in a form
	/// of its own; Linux compares the code units.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="left"/> or <paramref name="right"/> is <see langword="null"/>.
	/// </exception>
	public bool NamesAreEqual(string left, string right)
	{
		ArgumentNullException.ThrowIfNull(left);
		ArgumentNullException.ThrowIfNull(right);

		if (Style == FileNameStyle.Linux)
			return string.Equals(left, right, StringComparison.Ordinal);

		if (Style == FileNameStyle.Windows)
			return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

		return string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Checks a name against the rules of the style and reports the first issue it finds, if any.</summary>
	/// <param name="name">One name, without a separator.</param>
	/// <param name="messages">
	/// The texts of the issues, or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	/// <returns>
	/// The first issue with the name: an error when it breaks a rule of the system, or a warning when it works but
	/// surprises, such as a leading dot or a control character on Linux and macOS, or a colon on macOS;
	/// <see langword="null"/> when there is no issue. A caller tells an invalid name by
	/// <see cref="FileOperationIssue.Severity"/> being <see cref="FileOperationSeverity.Error"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public FileOperationIssue? Validate(string name, FileOperationMessages? messages = null)
	{
		ArgumentNullException.ThrowIfNull(name);

		messages ??= FileOperationMessages.Default;

		bool strict = Style is FileNameStyle.Windows or FileNameStyle.Portable;

		if (string.IsNullOrWhiteSpace(name))
			return Error(messages.BlankName);

		if (name is "." or "..")
			return Error(FileOperationMessages.Format(messages.InvalidNameFormat, name));

		FileOperationIssue? character = ValidateCharacters(name, strict, messages);

		if (character is not null)
			return character;

		FileOperationIssue? shape = strict ? ValidateWindowsShape(name, messages) : null;

		if (shape is not null)
			return shape;

		if (strict && name.Length > MaxNameLength)
			return Error(FileOperationMessages.Format(messages.NameTooLongFormat, MaxNameLength));

		if (Style != FileNameStyle.Windows && Encoding.UTF8.GetByteCount(name) > MaxNameLength)
			return Error(FileOperationMessages.Format(messages.NameTooLongInBytesFormat, MaxNameLength));

		return Style switch
		{
			FileNameStyle.MacOS when name.Contains(':', StringComparison.Ordinal) => Warning(messages.ColonWarning),
			FileNameStyle.MacOS or FileNameStyle.Linux when name[0] == '.' => Warning(messages.LeadingDotWarning),
			_ => null,
		};
	}

	/// <summary>
	/// Finds the first name of the series "name copy.ext", "name copy 2.ext" that a folder does not hold.
	/// </summary>
	/// <param name="name">The name to copy.</param>
	/// <param name="exists">Tells whether the folder holds a name.</param>
	/// <param name="isFolder">
	/// Whether the item is a folder, whose whole name is the stem, so <c>my.folder</c> becomes <c>my.folder copy</c>;
	/// defaults to <see langword="false"/>, where the text after the last dot is the extension.
	/// </param>
	/// <param name="messages">
	/// The formats of the names of a copy, or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	/// <returns>The name itself when it is free; otherwise, the first free name of the series.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="name"/> or <paramref name="exists"/> is <see langword="null"/>.
	/// </exception>
	public static string GetUniqueName(string name, Func<string, bool> exists, bool isFolder = false, FileOperationMessages? messages = null)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(exists);

		if (!exists(name))
			return name;

		messages ??= FileOperationMessages.Default;

		int dot = isFolder ? -1 : name.LastIndexOf('.');

		string stem = dot > 0 ? name[..dot] : name;
		string extension = dot > 0 ? name[dot..] : string.Empty;

		for (int number = 1; ; number++)
		{
			string candidate =
				number == 1
					? string.Format(CultureInfo.InvariantCulture, messages.CopyNameFormat, stem, extension)
					: string.Format(CultureInfo.InvariantCulture, messages.CopyNumberedNameFormat, stem, number, extension);

			if (!exists(candidate))
				return candidate;
		}
	}

	// ConfinedPathResolver and StateFileNameValidation keep a private copy of this pattern; StateFileNameValidationTests pins the three to equal text.
	[GeneratedRegex(
		@"^(CON|PRN|AUX|NUL|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3]|CONIN\$|CONOUT\$)\s*(\..*)?$",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
	)]
	private static partial Regex ReservedDeviceName();

	private static FileOperationIssue Error(string message) => new(FileOperationSeverity.Error, message);

	private static FileOperationIssue Warning(string message) => new(FileOperationSeverity.Warning, message);

	private static string Normalize(string name) => name.Normalize(NormalizationForm.FormC);

	private static FileOperationIssue? ValidateCharacters(string name, bool strict, FileOperationMessages messages)
	{
		bool hasControl = false;

		for (int index = 0; index < name.Length; index++)
		{
			char character = name[index];

			if (character == '\0')
				return Error(messages.NulCharacter);

			if (character == '/')
				return Error(messages.SlashInName);

			if (char.IsHighSurrogate(character) && index + 1 < name.Length && char.IsLowSurrogate(name[index + 1]))
			{
				index++;
				continue;
			}

			if (char.IsSurrogate(character))
				return Error(messages.UnpairedSurrogate);

			if (strict && "\\<>:\"|?*".Contains(character, StringComparison.Ordinal))
				return Error(FileOperationMessages.Format(messages.ForbiddenCharacterFormat, character));

			hasControl |= char.IsControl(character);
		}

		if (!hasControl)
			return null;

		return strict ? Error(messages.ControlCharacter) : Warning(messages.ControlCharacterWarning);
	}

	private static FileOperationIssue? ValidateWindowsShape(string name, FileOperationMessages messages)
	{
		if (name[^1] is '.' or ' ')
			return Error(messages.NameEndsWithDotOrSpace);

		if (name[0] == ' ')
			return Error(messages.NameStartsWithSpace);

		return ReservedDeviceName().IsMatch(name) ? Error(FileOperationMessages.Format(messages.ReservedDeviceNameFormat, name)) : null;
	}
}
