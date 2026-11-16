namespace Nickelony.Toolkit.Subprocess;

/// <summary>Reads the NUL-separated <c>NAME=VALUE</c> entries that <c>env -0</c> writes.</summary>
/// <remarks>
/// A value may span several lines, because the separator is a NUL and not a line terminator. A later entry of a name
/// replaces an earlier one.
/// </remarks>
internal static class LoginShellEnvironmentParser
{
	// The variables a shell sets for itself and never for the programs it starts.
	private static readonly HashSet<string> s_shellOwned = new(StringComparer.Ordinal)
	{
		"_",
		"SHLVL",
		"PWD",
		"OLDPWD",
		"TERM",
		"TERM_PROGRAM",
		"TERM_PROGRAM_VERSION",
		"TERM_SESSION_ID",
		"PS1",
		"PS2",
	};

	// The variable that names the file the shell writes its environment to, and the one that names the file for its error stream.
	internal const string EnvironmentFileVariable = "NICKELONY_LOGIN_SHELL_ENVIRONMENT_FILE";
	internal const string ErrorFileVariable = "NICKELONY_LOGIN_SHELL_ERROR_FILE";

	// The variables the read sets for the shell, so a profile can tell it runs without a terminal: VS Code and IntelliJ set them for the same
	// reason, and the profiles that skip what needs a terminal look for them.
	internal static IReadOnlyList<string> ReadMarkers { get; } = ["VSCODE_RESOLVING_ENVIRONMENT", "INTELLIJ_ENVIRONMENT_READER"];

	internal static Dictionary<string, string> Parse(string text)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		foreach (string entry in text.Split('\0', StringSplitOptions.RemoveEmptyEntries))
		{
			int equals = entry.IndexOf('=', StringComparison.Ordinal);

			if (equals <= 0)
				continue;

			string name = entry[..equals];

			if (!IsVariableName(name) || IsSetByTheRead(name) || s_shellOwned.Contains(name))
				continue;

			variables[name] = entry[(equals + 1)..];
		}

		return variables;
	}

	private static bool IsSetByTheRead(string name) => name is EnvironmentFileVariable or ErrorFileVariable || ReadMarkers.Contains(name);

	// An exported shell function appears as BASH_FUNC_name%%, which is no variable a program reads.
	private static bool IsVariableName(string name)
	{
		if (!(char.IsAsciiLetter(name[0]) || name[0] == '_'))
			return false;

		foreach (char character in name)
		{
			if (!(char.IsAsciiLetterOrDigit(character) || character == '_'))
				return false;
		}

		return true;
	}
}
