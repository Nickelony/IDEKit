using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The dependency ranges a host restores come from the nuspec of a packed package, so these guards pack real packages
/// into a temporary folder and read the ranges back instead of trusting the build files that produce them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class PackedDependencyGuardTests
{
	// Under the five-minute hang detection of the runsettings, so the test reports its own timeout first.
	private static readonly TimeSpan s_packTimeout = TimeSpan.FromMinutes(4);

	// The libraries whose types appear in the public surface of a package, so a restore must not pick their next major for a host.
	private static readonly string[] s_boundedPackages = ["AvalonEdit", "Avalonia", "Avalonia.AvaloniaEdit", "Markdig", "TextMateSharp"];

	// Together these packages depend on every bounded library: the Markdown package on Markdig, the AvaloniaEdit TextMate package on
	// TextMateSharp, Avalonia and AvaloniaEdit, and the AvalonEdit editor package on AvalonEdit.
	private static readonly string[] s_packedProjects =
	[
		"Nickelony.CodeKit.Markdown",
		"Nickelony.CodeKit.TextMate.Avalonia",
		"Nickelony.CodeKit.Editor.Wpf",
	];

	private static int ParseBound(Match match, string group) => int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

	[TestMethod]
	public void EachBoundedLibraryStatesOneRangeThatStopsBelowItsNextMajor()
	{
		Dictionary<string, string> versions = CentralVersions();
		List<string> violations = [];

		foreach (string package in s_boundedPackages)
		{
			if (!versions.TryGetValue(package, out string? range))
			{
				violations.Add($"{package}: Directory.Packages.props lists no PackageVersion.");
				continue;
			}

			Match match = MajorBoundRangePattern().Match(range);

			if (!match.Success || ParseBound(match, "high") != ParseBound(match, "low") + 1)
				violations.Add($"{package}: the range '{range}' is not a floor that stops below the next major, as in [1.2.3,2.0.0).");
		}

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			foreach (XElement reference in project.Document.Descendants("PackageReference"))
			{
				string? package = (string?)reference.Attribute("Include");

				if (
					package is not null
					&& s_boundedPackages.Contains(package)
					&& (reference.Attribute("Version") is not null || reference.Attribute("VersionOverride") is not null)
				)
				{
					violations.Add($"{project.RelativePath}: states a version of {package}, which Directory.Packages.props owns.");
				}
			}
		}

		Assert.IsEmpty(
			violations,

			"Bounded libraries without one stated range:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "A restore picks a later major of an engine or parser whose types differ, and narrowing a range after publication turns away the hosts that took it."
		);
	}

	[TestMethod]
	public void APackedPackageWritesTheBoundedRangesAndTheExactVersionOfEveryRepositoryDependency()
	{
		Dictionary<string, string> versions = CentralVersions();
		string packages = Path.Combine(Path.GetTempPath(), "nickelony-pack-" + Guid.NewGuid().ToString("N"));
		List<string> violations = [];
		HashSet<string> seen = new(StringComparer.Ordinal);

		try
		{
			Directory.CreateDirectory(packages);

			foreach (string name in s_packedProjects)
			{
				Pack(RepositoryModel.Project(name), packages);

				XDocument nuspec = Nuspec(Directory.GetFiles(packages, name + ".*.nupkg").Single());
				string version = Metadata(nuspec, "version");

				foreach ((string id, string range) in Dependencies(nuspec))
				{
					if (RepositoryModel.SourceProjects.Any(project => project.Name == id))
					{
						if (range != $"[{version}]")
							violations.Add($"{name}: depends on {id} with the range '{range}', not the exact range [{version}] of its own version.");
					}
					else if (s_boundedPackages.Contains(id))
					{
						seen.Add(id);

						if (!versions.TryGetValue(id, out string? expected) || Compact(range) != Compact(expected))
						{
							violations.Add(
								$"{name}: depends on {id} with the range '{range}', not the range '{expected}' of Directory.Packages.props."
							);
						}
					}
				}
			}
		}
		finally
		{
			if (Directory.Exists(packages))
				Directory.Delete(packages, recursive: true);
		}

		foreach (string package in s_boundedPackages.Where(package => !seen.Contains(package)))
			violations.Add($"{package}: none of the packed packages depends on it, so no nuspec shows its range.");

		Assert.IsEmpty(
			violations,

			"Packed dependency ranges that differ from the build files:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "A package that depends on another package of the repository at an open range lets a host mix versions, and a bounded library without its range lets a restore pick a later major."
		);
	}

	private static Dictionary<string, string> CentralVersions()
	{
		var packages = XDocument.Load(RepositoryPaths.Below("Directory.Packages.props"));

		return packages
			.Descendants("PackageVersion")
			.Select(item => (Id: (string?)item.Attribute("Include"), Range: (string?)item.Attribute("Version")))
			.Where(item => item.Id is not null && item.Range is not null)
			.ToDictionary(item => item.Id!, item => item.Range!, StringComparer.Ordinal);
	}

	// A range as NuGet writes it has a space after the comma, and the build file has none.
	private static string Compact(string range) => range.Replace(" ", string.Empty, StringComparison.Ordinal);

	private static string Metadata(XDocument nuspec, string element) =>
		nuspec.Descendants().First(item => item.Name.LocalName == element).Value.Trim();

	private static IEnumerable<(string Id, string Range)> Dependencies(XDocument nuspec)
	{
		return nuspec
			.Descendants()
			.Where(item => item.Name.LocalName == "dependency")
			.Select(item => (Id: (string)item.Attribute("id")!, Range: (string)item.Attribute("version")!))
			.Distinct();
	}

	private static XDocument Nuspec(string package)
	{
		using ZipArchive archive = ZipFile.OpenRead(package);

		ZipArchiveEntry entry = archive.Entries.Single(item =>
			item.FullName.EndsWith(".nuspec", StringComparison.Ordinal) && !item.FullName.Contains('/', StringComparison.Ordinal)
		);

		using Stream stream = entry.Open();

		return XDocument.Load(stream);
	}

	// Pack uses the configuration the test assembly was built in, which the assembly states itself, so it finds the outputs of the run up to date
	// and rebuilds nothing whatever the layout of the output folder.
	private static void Pack(ProjectFile project, string output)
	{
		string configuration =
			typeof(PackedDependencyGuardTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration
			?? throw new InvalidOperationException("The test assembly states no build configuration.");

		ProcessStartInfo start = new("dotnet")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			WorkingDirectory = RepositoryPaths.Root(),
		};

		foreach (
			string argument in new[]
			{
				"pack",
				RepositoryPaths.Below(project.RelativePath),
				"-c",
				configuration,
				"-o",
				output,
				"-nologo",
				"-v",
				"q",
				"-nodeReuse:false",
			}
		)
		{
			start.ArgumentList.Add(argument);
		}

		if (!OperatingSystem.IsWindows())
			start.ArgumentList.Add("-p:EnableWindowsTargeting=true");

		using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");

		// Both streams are read to the end while the process runs, because a full pipe would stop it.
		Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
		Task<string> standardError = process.StandardError.ReadToEndAsync();

		if (!process.WaitForExit((int)s_packTimeout.TotalMilliseconds))
		{
			process.Kill(entireProcessTree: true);
			Assert.Fail($"dotnet pack of {project.Name} did not finish in {s_packTimeout}.");
		}

		Assert.AreEqual(
			0,
			process.ExitCode,
			$"dotnet pack of {project.Name} failed:{Environment.NewLine}{standardOutput.Result}{standardError.Result}"
		);
	}

	[GeneratedRegex(@"^\[(?<low>\d+)\.[\d.]+,(?<high>\d+)\.0\.0\)$", RegexOptions.CultureInvariant)]
	private static partial Regex MajorBoundRangePattern();
}
