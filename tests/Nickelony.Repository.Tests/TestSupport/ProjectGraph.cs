using System;
using System.Collections.Generic;
using System.Linq;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The project names and the project references that several guards read, so each guard states only its own rule.
/// </summary>
internal static class ProjectGraph
{
	/// <summary>The prefix of every project name of the repository.</summary>
	internal const string Prefix = "Nickelony.";

	/// <summary>The text in a table that stands for each editor engine in turn.</summary>
	internal const string EnginePlaceholder = "{Engine}";

	/// <summary>The editor engines whose packages carry the engine as the last segment of their name.</summary>
	internal static IReadOnlyList<string> Engines { get; } = ["Wpf", "Avalonia"];

	/// <summary>Every project that a project references, directly or through another reference.</summary>
	internal static IReadOnlyCollection<string> ClosureOf(string projectName)
	{
		HashSet<string> closure = new(StringComparer.Ordinal);
		Stack<string> pending = new([projectName]);

		while (pending.Count > 0)
		{
			foreach (string reference in RepositoryModel.Project(pending.Pop()).ProjectReferences)
			{
				if (closure.Add(reference))
					pending.Push(reference);
			}
		}

		return closure;
	}

	/// <summary>
	/// The engine a project name states as one of its segments, <c>Wpf</c> or <c>Avalonia</c>,
	/// or <see langword="null"/> for an engine-free project.
	/// </summary>
	internal static string? EngineSegment(string projectName)
	{
		string[] segments = projectName.Split('.');

		return segments.Contains("Wpf", StringComparer.Ordinal) ? "Wpf"
			: segments.Contains("Avalonia", StringComparer.Ordinal) ? "Avalonia"
			: null;
	}
}
