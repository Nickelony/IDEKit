using System.Buffers;
using System.Text.RegularExpressions;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Validates the name of a state file and the name of a state folder inside a workspace.</summary>
/// <remarks>
/// The check is the same on every platform, so a state folder that is copied between systems keeps names
/// that every system can hold. A name has no path separator, no control character and none of <c>:*?"&lt;&gt;|</c>,
/// does not end in a dot or a space, and is not <c>.</c> or <c>..</c>. A Windows device name (<c>CON</c>, <c>PRN</c>,
/// <c>AUX</c>, <c>NUL</c>, <c>COM0</c> to <c>COM9</c>, <c>LPT0</c> to <c>LPT9</c>, their superscript forms,
/// <c>CONIN$</c> or <c>CONOUT$</c>) is refused in any case, with spaces after it and with any extension, because Windows
/// resolves it to the device and not to a file.
/// </remarks>
internal static partial class StateFileNameValidation
{
	private static readonly SearchValues<char> s_reservedCharacters = SearchValues.Create(":*?\"<>|\\/");

	/// <summary>Throws when a name cannot be a single file or folder name.</summary>
	/// <param name="name">The name to check.</param>
	/// <param name="parameterName">The parameter name that the exception reports.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank or not a portable single name.</exception>
	internal static void Validate(string? name, string parameterName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name, parameterName);

		if (
			name is "." or ".."
			|| name.EndsWith('.')
			|| name.EndsWith(' ')
			|| name.AsSpan().IndexOfAny(s_reservedCharacters) >= 0
			|| HasControlCharacter(name)
			|| IsDeviceName(name)
		)
		{
			throw new ArgumentException($"'{name}' is not a usable single file or folder name.", parameterName);
		}
	}

	/// <summary>
	/// Throws when a name cannot be the name of a state file: it is no single portable name, or it is a recovery
	/// file name.
	/// </summary>
	/// <param name="name">The name to check.</param>
	/// <param name="parameterName">The parameter name that the exception reports.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is blank, not a portable single name, or ends in the recovery suffix.
	/// </exception>
	internal static void ValidateFile(string? name, string parameterName)
	{
		Validate(name, parameterName);

		if (name is not null && StateFileRecovery.IsRecoveryName(name))
		{
			throw new ArgumentException(
				$"'{name}' ends in '{StateFileRecovery.Suffix}', which the store reserves for the recovery copy of a file.",
				parameterName
			);
		}
	}

	// A device name is reserved when it stands alone, when spaces follow it and when an extension follows it. The pattern is the rule of
	// FileNamePolicy in Nickelony.Toolkit.FileOperations, which this package does not reference; a test in this project's tests pins the
	// three copies of it to the same answers.
	private static bool IsDeviceName(string name) => ReservedDeviceName().IsMatch(name);

	[GeneratedRegex(
		@"^(CON|PRN|AUX|NUL|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3]|CONIN\$|CONOUT\$)\s*(\..*)?$",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
	)]
	private static partial Regex ReservedDeviceName();

	private static bool HasControlCharacter(string name)
	{
		foreach (char character in name)
		{
			if (char.IsControl(character))
				return true;
		}

		return false;
	}
}
