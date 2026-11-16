namespace Nickelony.Toolkit.FileAssociation;

/// <summary>Reads the program out of a command line as a registry command or a desktop entry stores it.</summary>
internal static class ExecutableCommandLine
{
	/// <summary>
	/// Takes the first token, which is quoted when the path holds a space, and expands environment variables.
	/// </summary>
	/// <returns>The program, or <see langword="null"/> when the command line is blank.</returns>
	internal static string? ExtractExecutable(string commandLine)
	{
		string trimmed = commandLine.Trim();

		if (trimmed.Length == 0)
			return null;

		string token;

		if (trimmed[0] == '"')
		{
			int closing = trimmed.IndexOf('"', 1);
			token = closing < 0 ? trimmed[1..] : trimmed[1..closing];
		}
		else
		{
			int space = trimmed.IndexOf(' ');
			token = space < 0 ? trimmed : trimmed[..space];
		}

		return token.Length == 0 ? null : Environment.ExpandEnvironmentVariables(token);
	}
}
