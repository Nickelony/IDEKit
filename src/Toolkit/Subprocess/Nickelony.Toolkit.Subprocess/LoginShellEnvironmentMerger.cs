namespace Nickelony.Toolkit.Subprocess;

/// <summary>
/// Works out which variables of the process change when the variables of a login shell join its environment.
/// </summary>
internal static class LoginShellEnvironmentMerger
{
	private const string PathName = "PATH";

	/// <summary>Merges the variables of the shell into the environment of the process.</summary>
	/// <param name="current">The environment of the process.</param>
	/// <param name="fromShell">The variables the shell set.</param>
	/// <param name="pathSeparator">The character that separates the entries of <c>PATH</c>.</param>
	/// <returns>
	/// The variables to set, each with the value it takes; a variable that already has that value is left out.
	/// </returns>
	/// <remarks>
	/// A variable takes the value of the shell. <c>PATH</c> keeps the order of the shell and then adds
	/// the entries of the process that the shell lacks, so a folder the host put there stays and a tool of the terminal
	/// comes first.
	/// </remarks>
	internal static IReadOnlyDictionary<string, string> Merge(
		IReadOnlyDictionary<string, string> current,
		IReadOnlyDictionary<string, string> fromShell,
		char pathSeparator
	)
	{
		Dictionary<string, string> changes = new(StringComparer.Ordinal);

		foreach ((string name, string value) in fromShell)
		{
			string merged =
				name == PathName && current.TryGetValue(PathName, out string? currentPath) ? MergePath(value, currentPath, pathSeparator) : value;

			if (!current.TryGetValue(name, out string? existing) || !string.Equals(existing, merged, StringComparison.Ordinal))
				changes[name] = merged;
		}

		return changes;
	}

	private static string MergePath(string fromShell, string current, char separator)
	{
		List<string> entries = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		foreach (string entry in fromShell.Split(separator).Concat(current.Split(separator)))
		{
			if (entry.Length > 0 && seen.Add(entry))
				entries.Add(entry);
		}

		return string.Join(separator, entries);
	}
}
