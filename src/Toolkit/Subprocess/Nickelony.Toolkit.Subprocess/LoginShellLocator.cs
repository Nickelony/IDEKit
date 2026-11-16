namespace Nickelony.Toolkit.Subprocess;

/// <summary>Picks the shell whose environment a read asks for.</summary>
internal static class LoginShellLocator
{
	/// <summary>Picks the login shell of the user.</summary>
	/// <param name="named">
	/// The shell the <c>SHELL</c> variable or the options name, or <see langword="null"/> or empty for none.
	/// </param>
	/// <param name="fileExists">Tells whether a file exists at a path.</param>
	/// <param name="isMacOS">Whether the host runs on macOS, where the shell of a new account is zsh.</param>
	/// <returns>
	/// The named shell where it is a file; otherwise <c>/bin/zsh</c> on macOS,
	/// otherwise <c>/bin/bash</c> where it exists, otherwise <c>/bin/sh</c>.
	/// </returns>
	internal static string Resolve(string? named, Func<string, bool> fileExists, bool isMacOS)
	{
		if (!string.IsNullOrEmpty(named) && fileExists(named))
			return named;

		if (isMacOS)
			return "/bin/zsh";

		return fileExists("/bin/bash") ? "/bin/bash" : "/bin/sh";
	}
}
