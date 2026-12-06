namespace Nickelony.Toolkit.Subprocess;

/// <summary>How a read of the login shell's environment ended.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch, which keeps the environment it has.
/// </remarks>
public enum LoginShellEnvironmentOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The shell answered, and the result holds its variables.</summary>
	Read = 1,

	/// <summary>The read did nothing, because the host already has the environment that a read would give.</summary>
	/// <remarks>
	/// On Windows a program starts with the whole environment of the user, and a host started from a terminal
	/// has the environment of that shell.
	/// </remarks>
	NotNeeded = 2,

	/// <summary>
	/// The shell did not answer within <see cref="LoginShellEnvironmentOptions.Timeout"/>, and the host keeps
	/// the environment it has.
	/// </summary>
	TimedOut = 3,

	/// <summary>
	/// The shell could not be started, ended with a failure, or wrote no environment, and the host keeps
	/// the environment it has.
	/// </summary>
	Failed = 4,

	/// <summary>The token canceled the read.</summary>
	Canceled = 5,
}

/// <summary>The variables a login shell sets, and how the read that asked for them ended.</summary>
/// <param name="Outcome">How the read ended.</param>
/// <param name="Variables">
/// The variables of the shell without the ones a shell sets for itself (such as <c>PWD</c> and <c>TERM</c>);
/// empty unless the outcome is <see cref="LoginShellEnvironmentOutcome.Read"/>.
/// </param>
/// <param name="ShellPath">The shell that was asked, or <see langword="null"/> when none was started.</param>
/// <param name="StandardError">
/// The end of what the shell wrote to its error stream,
/// from the start of a line, or <see langword="null"/> when none was read. A profile that traces its commands can echo
/// a secret into it, so a host masks the text before it logs it.
/// </param>
/// <param name="Exception">The exception behind a failed read, or <see langword="null"/> when there was none.</param>
public sealed record LoginShellEnvironmentResult(
	LoginShellEnvironmentOutcome Outcome,
	IReadOnlyDictionary<string, string> Variables,
	string? ShellPath = null,
	string? StandardError = null,
	Exception? Exception = null
)
{
	/// <summary>
	/// Sets the variables of the shell in the environment of this process, so every program it starts inherits them.
	/// </summary>
	/// <returns>The names of the variables that changed, which is empty for a result that holds none.</returns>
	/// <remarks>
	/// <para>
	/// A variable takes the value the shell gave it, except <c>PATH</c>:
	/// the entries of the shell come first, and the entries this process had that the shell lacks follow, so a folder
	/// the host added stays. A process that starts a program by a bare name searches the <c>PATH</c> of this process
	/// and not one in a request, so the call is how a host started from the Finder finds a tool on the <c>PATH</c>
	/// of a terminal.
	/// </para>
	/// <para>
	/// The change is global to the process, and a host calls it once, before it starts a language server or a tool.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> ApplyToCurrentProcess()
	{
		Dictionary<string, string> current = [];

		foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
			current[(string)entry.Key] = (string?)entry.Value ?? string.Empty;

		IReadOnlyDictionary<string, string> changes = LoginShellEnvironmentMerger.Merge(current, Variables, Path.PathSeparator);

		foreach ((string name, string value) in changes)
			Environment.SetEnvironmentVariable(name, value);

		return [.. changes.Keys];
	}
}
