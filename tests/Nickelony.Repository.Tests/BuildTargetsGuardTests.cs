using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// <c>Directory.Build.targets</c> fails the build of a package that takes a dependency it must not, pins the version of each project reference,
/// and tells a library's engine from its name, so the build enforces the rules that the project files cannot show.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class BuildTargetsGuardTests
{
	private const string DocumentsPackage = "Nickelony.CodeKit.Documents";
	private const string ViewsPackage = "Nickelony.CodeKit.Documents.Views";

	private enum Engine
	{
		None,
		Wpf,
		Avalonia,
	}

	[TestMethod]
	public void TheBuildHoldsATargetThatFailsADocumentsReference()
	{
		// The target fails the build of a package that references the documents package, so a reference the project files hide from
		// ProjectReferenceGuardTests (a conditional item, a package reference) still stops the build.
		XElement target = BuildTargets.Target("GuardNoDocumentsPackageReferences", "AfterTargets", "ResolveProjectReferences");

		string[] scope =
		[
			"$(MSBuildProjectName.StartsWith('Nickelony.CodeKit.'))",
			"$(MSBuildProjectName.StartsWith('Nickelony.Lsp.'))",
			"$(MSBuildProjectName.StartsWith('Nickelony.Toolkit.'))",
			"!$(MSBuildProjectName.EndsWith('.Tests'))",
			$"!$(MSBuildProjectName.StartsWith('{ViewsPackage}'))",
		];

		Assert.IsTrue(
			BuildTargets.ConditionHolds(target, scope),
			$"The condition of the GuardNoDocumentsPackageReferences target lacks one of {string.Join(", ", scope)}, so the target guards the wrong projects."
		);

		foreach (string reference in new[] { "'%(ProjectReference.Filename)'", "'%(PackageReference.Identity)'" })
		{
			Assert.IsTrue(
				target.Elements("Error").Any(error => BuildTargets.ConditionHolds(error, $"{reference} == '{DocumentsPackage}'")),
				$"The GuardNoDocumentsPackageReferences target holds no Error whose condition compares {reference} with {DocumentsPackage}, so that kind of reference passes the build."
			);
		}
	}

	[TestMethod]
	public void TheBuildHoldsATargetThatFailsAUiFrameworkNeutralPackageWithAUiFramework()
	{
		XElement target = BuildTargets.Target("GuardUiFrameworkNeutralPackages", "BeforeTargets", "CoreCompile");

		string[] scope =
		[
			"'$(IsSourceLibrary)' == 'true'",
			"!$(MSBuildProjectName.EndsWith('.Wpf'))",
			"!$(MSBuildProjectName.EndsWith('.Avalonia'))",
		];

		Assert.IsTrue(
			BuildTargets.ConditionHolds(target, scope),
			$"The condition of the GuardUiFrameworkNeutralPackages target lacks one of {string.Join(", ", scope)}, so the target guards the wrong libraries."
		);

		string[] checks =
		[
			"'$(UseWPF)' == 'true'",
			"'$(UseWindowsForms)' == 'true'",
			"$(TargetFramework.Contains('-windows'))",
			"$([System.String]::new('%(ProjectReference.Filename)').EndsWith('.Wpf'))",
			"$([System.String]::new('%(ProjectReference.Filename)').EndsWith('.Avalonia'))",
			"$(UiFrameworkPackageNames.Contains(';%(PackageReference.Identity);'))",
		];

		foreach (string check in checks)
		{
			Assert.IsTrue(
				target.Elements("Error").Any(error => BuildTargets.ConditionHolds(error, check)),
				$"The GuardUiFrameworkNeutralPackages target holds no Error whose condition is {check}, so a UI-framework-neutral package can break that part of the rule."
			);
		}
	}

	[TestMethod]
	public void AUiFrameworkNeutralLibraryEnablesNoUiFrameworkAndReferencesNoEnginePackage()
	{
		XDocument targets = BuildTargets.Load();

		IReadOnlyList<ProjectFile> libraries = [.. RepositoryModel.SourceProjects];
		string[] agnostic = [.. libraries.Where(library => EngineOf(library) == Engine.None).Select(library => library.Name)];
		HashSet<string> enginePackages = [.. libraries.Where(library => EngineOf(library) != Engine.None).Select(library => library.Name)];

		HashSet<string> uiFrameworks = [.. ReadList(targets, "UiFrameworkPackageNames")];

		Assert.IsNotEmpty(agnostic, "No library under src is UI-framework-neutral, so the guard checks nothing.");
		Assert.IsNotEmpty(enginePackages, "No library under src is typed to an engine, so the guard checks nothing.");
		Assert.IsNotEmpty(uiFrameworks, "Directory.Build.targets lists no UI-framework package, so the guard checks nothing.");

		List<string> violations = [];

		foreach (string name in agnostic)
		{
			ProjectFile project = RepositoryModel.Project(name);

			foreach (string property in new[] { "UseWPF", "UseWindowsForms" })
			{
				if (project.Document.Descendants(property).Any(element => element.Value.Trim() == "true"))
					violations.Add($"{project.RelativePath}: sets {property} to true.");
			}

			foreach (
				XElement framework in project
					.Document.Descendants()
					.Where(element => element.Name.LocalName is "TargetFramework" or "TargetFrameworks")
			)
			{
				if (framework.Value.Contains("-windows", StringComparison.Ordinal))
					violations.Add($"{project.RelativePath}: targets '{framework.Value.Trim()}', a -windows framework.");
			}

			foreach (string reference in project.ProjectReferences.Where(enginePackages.Contains))
				violations.Add($"{project.RelativePath}: references '{reference}', a package typed to one editor engine.");

			foreach (
				string package in project.Document.Descendants("PackageReference").Select(item => (string?)item.Attribute("Include")).OfType<string>()
			)
			{
				if (uiFrameworks.Contains(package))
					violations.Add($"{project.RelativePath}: references the UI-framework package '{package}'.");
			}
		}

		Assert.IsEmpty(
			violations,

			"UI-framework-neutral libraries that take a UI framework:"
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, violations)
				+ Environment.NewLine
				+ "A library whose name ends in neither .Wpf nor .Avalonia runs on any host and operating system, so a UI framework belongs in an engine package."
		);
	}

	[TestMethod]
	public void TheBuildPinsEveryProjectReferenceToItsExactVersion()
	{
		XElement target = BuildTargets.Target("PinProjectReferenceVersions", "AfterTargets", "_GetProjectReferenceVersions");

		XElement? pin = target.Descendants("_ProjectReferencesWithVersions").FirstOrDefault();

		Assert.IsNotNull(
			pin,
			"The PinProjectReferenceVersions target changes no _ProjectReferencesWithVersions item, so a pack writes an open version range."
		);

		Assert.AreEqual(
			"[%(ProjectVersion)]",
			pin.Element("ProjectVersion")?.Value.Trim(),
			"The PinProjectReferenceVersions target does not write the version of a project reference as the exact range [version], so a host can mix package versions."
		);
	}

	[TestMethod]
	public void TheSourceBuildPropsMarkEveryLibraryUnderSrc()
	{
		var props = XDocument.Load(RepositoryPaths.Below("src", "Directory.Build.props"));

		Assert.IsTrue(
			props.Descendants("IsSourceLibrary").Any(element => element.Value.Trim() == "true" && element.Attribute("Condition") is null),
			"src/Directory.Build.props does not set IsSourceLibrary to true without a condition, so the UI-framework-neutral guard of Directory.Build.targets skips every library."
		);
	}

	[TestMethod]
	public void TheBuildFileDerivesTheEditorEngineGroups()
	{
		const string avalonia = "'$(EditorEngine)' == 'Avalonia'";

		XElement[] groups = [.. BuildTargets.Load().Root!.Elements().Where(group => BuildTargets.ConditionHolds(group, avalonia))];

		Assert.IsTrue(
			groups.Any(group =>
				group.Name.LocalName == "PropertyGroup"
				&& group
					.Elements("DefineConstants")
					.Any(define => define.Value.Split(';', StringSplitOptions.TrimEntries).Contains("AVALONIAEDIT", StringComparer.Ordinal))
			),

			$"Directory.Build.targets holds no property group with the condition {avalonia} that defines AVALONIAEDIT, which the project model of the guards mirrors."
		);

		foreach (string package in new[] { "Avalonia.Headless", "Avalonia.Skia", "Avalonia.Themes.Fluent" })
		{
			Assert.IsTrue(
				groups.Any(group =>
					group.Name.LocalName == "ItemGroup"
					&& BuildTargets.ConditionHolds(group, "'$(IsTestProject)' == 'true'")
					&& group.Elements("PackageReference").Any(item => (string?)item.Attribute("Include") == package)
				),

				$"Directory.Build.targets gives no Avalonia test project the package {package}, which the project model of the guards mirrors."
			);
		}
	}

	[TestMethod]
	public void TheBuildFileDerivesTheAdapterEngineSymbol()
	{
		const string avalonia = "'$(AdapterEngine)' == 'Avalonia'";

		XElement[] groups = [.. BuildTargets.Load().Root!.Elements().Where(group => BuildTargets.ConditionHolds(group, avalonia))];

		Assert.IsTrue(
			groups.Any(group =>
				group.Name.LocalName == "PropertyGroup"
				&& group
					.Elements("DefineConstants")
					.Any(define => define.Value.Contains("AVALONIA$(AdapterGroup.ToUpperInvariant())", StringComparison.Ordinal))
			),

			$"Directory.Build.targets holds no property group with the condition {avalonia} that defines AVALONIA followed by the group in capitals, which the project model of the guards mirrors."
		);

		Assert.IsTrue(
			groups.Any(group =>
				group.Name.LocalName == "PropertyGroup"
				&& group
					.Elements("AdapterGroup")
					.Any(element => element.Value.Contains("GetDirectoryName($(MSBuildProjectDirectory))", StringComparison.Ordinal))
			),

			"Directory.Build.targets does not derive AdapterGroup from the folder that holds the project folder, which the project model of the guards mirrors."
		);
	}

	/// <summary>The engine of a library, which its name states: a name that ends in <c>.Wpf</c> or <c>.Avalonia</c> is typed to that engine.</summary>
	private static Engine EngineOf(ProjectFile project)
	{
		if (project.Name.EndsWith(".Avalonia", StringComparison.Ordinal))
			return Engine.Avalonia;

		return project.Name.EndsWith(".Wpf", StringComparison.Ordinal) ? Engine.Wpf : Engine.None;
	}

	/// <summary>The package names of one list property, which holds them between semicolons.</summary>
	private static IEnumerable<string> ReadList(XDocument targets, string property)
	{
		XElement? element = targets.Descendants(property).FirstOrDefault();

		Assert.IsNotNull(element, $"Directory.Build.targets defines no {property} property, so the build guard that reads it protects no package.");

		return element.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
	}
}
