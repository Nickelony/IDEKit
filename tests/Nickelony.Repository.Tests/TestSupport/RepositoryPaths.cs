using System;
using System.Collections.Generic;
using System.IO;

namespace Nickelony.Repository.Tests;

/// <summary>Locates the repository root that the guard reads.</summary>
internal static class RepositoryPaths
{
	private const string SolutionFile = "Nickelony.slnx";

	/// <summary>
	/// The folder names that hold version control, tool state, build output and test output, which no guard reads.
	/// Parallel test hosts create and delete folders below <c>TestResults</c> while a guard walks, so a walk
	/// that descended into one could fail on a folder that vanished. An agent worktree below <c>.claude</c> holds
	/// a whole copy of the repository, which each guard would otherwise read twice.
	/// </summary>
	internal static IReadOnlyList<string> SkippedFolders { get; } =
	[".git", ".vs", ".claude", "bin", "obj", "artifacts", "node_modules", "TestResults"];

	/// <summary>
	/// Tells whether a path is a file that the WPF markup compiler creates beside a project, such as
	/// <c>Nickelony.Toolkit.MessageBox.Wpf_wre1x0cu_wpftmp.csproj</c>, for the time that project builds. A test host runs
	/// while another project of the same run builds, so a guard that read such a file would see a project that does not
	/// exist, or fail on a file that vanished.
	/// </summary>
	/// <param name="path">The path of a file.</param>
	/// <returns><see langword="true"/> for a file that exists only while a build runs.</returns>
	internal static bool IsTransient(string path) => Path.GetFileName(path).Contains("_wpftmp.", StringComparison.OrdinalIgnoreCase);

	/// <summary>Finds the root by walking up for the solution file, and fails when it is absent.</summary>
	internal static string Root()
	{
		DirectoryInfo? directory = new(AppContext.BaseDirectory);

		while (directory is not null)
		{
			if (File.Exists(Path.Combine(directory.FullName, SolutionFile)))
				return directory.FullName;

			directory = directory.Parent;
		}

		Assert.Fail(
			$"The repository root could not be found above '{AppContext.BaseDirectory}', so the repository "
				+ "guards cannot run and this build proves nothing about them. A full checkout is needed."
		);

		return string.Empty;
	}

	internal static string Below(params string[] segments) => Path.Combine([Root(), .. segments]);
}
