namespace Nickelony.Toolkit.FileAssociation;

/// <summary>Compares the program that an open command names with an executable, as the shell finds the program.</summary>
internal static class AssociatedProgramMatcher
{
	private const string DefaultWindowsExtensions = ".COM;.EXE;.BAT;.CMD";

	/// <summary>
	/// Tells whether <paramref name="associated"/>, the program of an open command as written, is the executable at
	/// <paramref name="executablePath"/>.
	/// </summary>
	/// <param name="associated">The program as the open command writes it: a full path, or a bare file name.</param>
	/// <param name="executablePath">The path of the executable.</param>
	/// <param name="findOnPath">Resolves a bare file name through <c>PATH</c>, or returns <see langword="null"/>.</param>
	/// <param name="comparison">How two paths compare on this platform.</param>
	/// <returns>
	/// <see langword="true"/> when a rooted program has the same full path, a bare file name that <c>PATH</c> resolves
	/// resolves to the same full path, or a program that <c>PATH</c> does not hold has the same file name.
	/// </returns>
	/// <remarks>
	/// A relative path is never resolved against the working directory, because the answer would then depend on the
	/// folder the host runs in.
	/// </remarks>
	internal static bool Matches(string associated, string executablePath, Func<string, string?> findOnPath, StringComparison comparison)
	{
		if (Path.IsPathRooted(associated))
			return HaveSameFullPath(associated, executablePath, comparison);

		bool isBareName = associated.AsSpan().IndexOfAny(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) < 0;

		if (isBareName && findOnPath(associated) is { } found)
			return HaveSameFullPath(found, executablePath, comparison);

		return string.Equals(Path.GetFileName(associated), Path.GetFileName(executablePath), comparison);
	}

	/// <summary>Finds a bare file name in the folders of the <c>PATH</c> variable of the process.</summary>
	/// <returns>The path of the first match, or <see langword="null"/> when no folder of <c>PATH</c> holds the program.</returns>
	internal static string? FindOnPath(string program) =>
		FindOnPath(
			program,
			Environment.GetEnvironmentVariable("PATH"),
			Environment.GetEnvironmentVariable("PATHEXT"),
			OperatingSystem.IsWindows(),
			File.Exists
		);

	/// <summary>
	/// Finds a bare file name in the folders of a <c>PATH</c> value, and on Windows tries the program with each of the
	/// extensions of a <c>PATHEXT</c> value after the name as given. A folder that is not rooted is skipped, because
	/// it would name a place that depends on the working directory.
	/// </summary>
	internal static string? FindOnPath(string program, string? path, string? pathExtensions, bool isWindows, Func<string, bool> fileExists)
	{
		if (string.IsNullOrEmpty(path))
			return null;

		string[] extensions = isWindows ? SplitExtensions(pathExtensions) : [];

		foreach (string folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			// A relative folder names a place that depends on the working directory.
			if (!Path.IsPathRooted(folder))
				continue;

			string candidate = Path.Combine(folder, program);

			if (fileExists(candidate))
				return candidate;

			foreach (string extension in extensions)
			{
				if (fileExists(candidate + extension))
					return candidate + extension;
			}
		}

		return null;
	}

	private static string[] SplitExtensions(string? pathExtensions)
	{
		return string.IsNullOrWhiteSpace(pathExtensions)
			? DefaultWindowsExtensions.Split(';')
			: pathExtensions.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}

	private static bool HaveSameFullPath(string first, string second, StringComparison comparison) =>
		string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), comparison);
}
