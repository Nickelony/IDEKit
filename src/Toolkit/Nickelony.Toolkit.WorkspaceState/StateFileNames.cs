using System.Buffers;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Validates the name of a state file and the name of a state folder inside a workspace.</summary>
/// <remarks>
/// The check is the same on every platform, so a state folder that is copied between systems keeps names that every system can hold:
/// a name has no path separator, no control character and none of <c>:*?"&lt;&gt;|</c>, does not end in a dot or a space, and is not <c>.</c>
/// or <c>..</c>.
/// </remarks>
internal static class StateFileNames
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
		)
		{
			throw new ArgumentException($"'{name}' is not a usable single file or folder name.", parameterName);
		}
	}

	/// <summary>Throws when a name cannot be the name of a state file: it is no single portable name, or it is a recovery file name.</summary>
	/// <param name="name">The name to check.</param>
	/// <param name="parameterName">The parameter name that the exception reports.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is blank, not a portable single name, or ends in the recovery suffix.</exception>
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
