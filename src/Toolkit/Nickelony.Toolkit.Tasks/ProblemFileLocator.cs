using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.Tasks;

/// <summary>Turns the file name that a tool printed into a normalized full path by the rule of a matcher.</summary>
internal static class ProblemFileLocator
{
	/// <summary>Finds the full path that a printed file name names.</summary>
	/// <param name="text">The file name as the tool printed it.</param>
	/// <param name="mode">The rule that reads the name.</param>
	/// <param name="baseDirectory">
	/// The folder that a relative name is relative to, or <see langword="null"/> when there is none.
	/// </param>
	/// <returns>The normalized path, or <see langword="null"/> when the rule forms none.</returns>
	internal static string? Find(string text, ProblemFileLocationMode mode, string? baseDirectory)
	{
		string name = text.Trim();

		if (name.Length == 0)
			return null;

		return mode switch
		{
			ProblemFileLocationMode.Absolute => Normalize(AsFullPath(name)),
			ProblemFileLocationMode.Relative => Normalize(AsFullPath(name) ?? JoinToRoot(name, baseDirectory)),
			_ => FindAutoDetect(name, baseDirectory),
		};
	}

	private static string? FindAutoDetect(string name, string? baseDirectory)
	{
		string? asFullPath = Normalize(AsFullPath(name));
		string? underRoot = Normalize(JoinToRoot(name, baseDirectory));

		if (asFullPath is not null && File.Exists(asFullPath))
			return asFullPath;

		if (underRoot is not null && File.Exists(underRoot))
			return underRoot;

		return asFullPath ?? underRoot;
	}

	private static string? AsFullPath(string name) => Path.IsPathFullyQualified(name) ? name : null;

	// A name that opens with a separator is still relative to the folder here, because a rooted name would make Path.Combine drop the folder.
	private static string? JoinToRoot(string name, string? baseDirectory)
	{
		return baseDirectory is { Length: > 0 } && Path.IsPathFullyQualified(baseDirectory)
			? Path.Combine(baseDirectory, name.TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
			: null;
	}

	private static string? Normalize(string? path) => path is not null && LocalPath.TryNormalize(path, out string normalized) ? normalized : null;
}
