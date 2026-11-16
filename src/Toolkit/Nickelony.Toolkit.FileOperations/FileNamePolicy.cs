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
	/// The strictest union of the rules, which also rejects two names of one batch that differ only by case
	/// or normalization.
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
	public LocalPathComparisonPolicy Comparison => new(Style != FileNameStyle.Linux);

	/// <summary>Tells whether two names are the same name on a file system of this style.</summary>
	/// <param name="left">The first name.</param>
	/// <param name="right">The second name.</param>
	/// <returns>
	/// <see langword="true"/> when the names are equal ignoring case on Windows, macOS and in the portable style,
	/// which also compares the names in Unicode normalization form C, because macOS stores a name in a form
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

	/// <summary>Checks a name.</summary>
	/// <param name="name">One name, without a separator.</param>
	/// <returns>
	/// The first issue with the name, or <see langword="null"/> when the name is valid on a system of this style.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public FileOperationIssue? Validate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		bool strict = Style is FileNameStyle.Windows or FileNameStyle.Portable;

		if (string.IsNullOrWhiteSpace(name))
			return Error("A name must contain a character other than a space.");

		if (name is "." or "..")
			return Error($"\"{name}\" is not a valid name.");

		FileOperationIssue? character = ValidateCharacters(name, strict);

		if (character is not null)
			return character;

		FileOperationIssue? shape = strict ? ValidateWindowsShape(name) : null;

		if (shape is not null)
			return shape;

		if (strict && name.Length > MaxNameLength)
			return Error($"A name is limited to {MaxNameLength} characters.");

		if (Style != FileNameStyle.Windows && Encoding.UTF8.GetByteCount(name) > MaxNameLength)
			return Error($"A name is limited to {MaxNameLength} bytes in UTF-8.");

		return Style switch
		{
			FileNameStyle.MacOS when name.Contains(':', StringComparison.Ordinal) => Warning("The colon of this name shows as a slash in Finder."),
			FileNameStyle.MacOS or FileNameStyle.Linux when name[0] == '.' => Warning("A name that starts with a dot hides the item."),
			_ => null,
		};
	}

	/// <summary>
	/// Finds the first name of the series "name copy.ext", "name copy 2.ext" that a folder does not hold.
	/// </summary>
	/// <param name="name">The name to copy.</param>
	/// <param name="exists">Tells whether the folder holds a name.</param>
	/// <param name="isDirectory">
	/// Whether the item is a folder, whose whole name is the stem, so <c>my.folder</c> becomes <c>my.folder copy</c>;
	/// defaults to <see langword="false"/>, where the text after the last dot is the extension.
	/// </param>
	/// <returns>The name itself when it is free; otherwise, the first free name of the series.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="name"/> or <paramref name="exists"/> is <see langword="null"/>.
	/// </exception>
	public static string GetUniqueName(string name, Func<string, bool> exists, bool isDirectory = false)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(exists);

		if (!exists(name))
			return name;

		int dot = isDirectory ? -1 : name.LastIndexOf('.');

		string stem = dot > 0 ? name[..dot] : name;
		string extension = dot > 0 ? name[dot..] : string.Empty;

		for (int number = 1; ; number++)
		{
			string candidate = number == 1 ? $"{stem} copy{extension}" : $"{stem} copy {number.ToString(CultureInfo.InvariantCulture)}{extension}";

			if (!exists(candidate))
				return candidate;
		}
	}

	[GeneratedRegex(
		@"^(CON|PRN|AUX|NUL|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3]|CONIN\$|CONOUT\$)\s*(\..*)?$",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
	)]
	private static partial Regex ReservedDeviceName();

	private static FileOperationIssue Error(string message) => new(FileOperationSeverity.Error, message);

	private static FileOperationIssue Warning(string message) => new(FileOperationSeverity.Warning, message);

	private static string Normalize(string name) => name.Normalize(NormalizationForm.FormC);

	private static FileOperationIssue? ValidateCharacters(string name, bool strict)
	{
		bool hasControl = false;

		for (int index = 0; index < name.Length; index++)
		{
			char character = name[index];

			if (character == '\0')
				return Error("A name cannot contain a NUL character.");

			if (character == '/')
				return Error("A name cannot contain a slash.");

			if (char.IsHighSurrogate(character) && index + 1 < name.Length && char.IsLowSurrogate(name[index + 1]))
			{
				index++;
				continue;
			}

			if (char.IsSurrogate(character))
				return Error("A name cannot contain an unpaired surrogate.");

			if (strict && "\\<>:\"|?*".Contains(character, StringComparison.Ordinal))
				return Error($"A name cannot contain \"{character}\".");

			hasControl |= char.IsControl(character);
		}

		if (!hasControl)
			return null;

		return strict ? Error("A name cannot contain a control character.") : Warning("This name contains a control character.");
	}

	private static FileOperationIssue? ValidateWindowsShape(string name)
	{
		if (name[^1] is '.' or ' ')
			return Error("A name cannot end with a dot or a space.");

		if (name[0] == ' ')
			return Error("A name cannot start with a space.");

		return ReservedDeviceName().IsMatch(name) ? Error($"\"{name}\" is a reserved device name.") : null;
	}
}
