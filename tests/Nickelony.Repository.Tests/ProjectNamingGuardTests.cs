using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A library names its namespace, assembly and package after its project file, and an editor binding states its engine once, so the guards that read
/// a project name find the project they mean.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class ProjectNamingGuardTests
{
	[TestMethod]
	public void ALibraryNamesItsNamespaceAssemblyAndPackageAfterItsProjectFile()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			var document = XDocument.Load(RepositoryPaths.Below(project.RelativePath.Split('/')));

			foreach (string property in new[] { "RootNamespace", "AssemblyName", "PackageId" })
			{
				foreach (XElement element in document.Descendants(property))
				{
					string value = element.Value.Trim();

					if (value.Replace("$(MSBuildProjectName)", project.Name, StringComparison.Ordinal) != project.Name)
					{
						violations.Add(
							$"{project.RelativePath}: sets {property} to '{value}'. The namespace, internals and package-list guards read the project file name '{project.Name}', so the two must agree."
						);
					}
				}
			}
		}

		Assert.IsEmpty(violations, "Project names:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnEditorBindingProjectStatesItsEngineOnceAndTheNameAgrees()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			// An editor binding or its test project is a CodeKit project that names its engine, and so is a sample head.
			string? expected =
				project.Name.StartsWith("Nickelony.CodeKit.", StringComparison.Ordinal)
				|| project.Name.StartsWith("Nickelony.Samples.", StringComparison.Ordinal)
					? ProjectGraph.EngineSegment(project.Name)
					: null;

			var document = XDocument.Load(RepositoryPaths.Below(project.RelativePath.Split('/')));
			XElement[] engineElements = [.. document.Descendants("EditorEngine")];

			if (
				engineElements.Length != (expected is null ? 0 : 1)
				|| engineElements.Any(element => element.Attribute("Condition") is not null || element.Parent?.Attribute("Condition") is not null)
			)
			{
				violations.Add(
					$"{project.RelativePath}: has {engineElements.Length} EditorEngine element(s), some conditional. An editor binding states EditorEngine exactly once and without a condition, and no other project states it."
				);
			}

			if (
				expected == "Avalonia"
				&& project.IsTestProject
				&& !document.Descendants("IsTestProject").Any(element => element.Value.Trim() == "true")
			)
			{
				violations.Add(
					$"{project.RelativePath}: is an Avalonia test project that does not set IsTestProject itself, so Directory.Build.targets cannot add the Avalonia test packages on a clean restore."
				);
			}

			if (project.EditorEngine != expected)
			{
				violations.Add(
					$"{project.RelativePath}: states EditorEngine '{project.EditorEngine ?? "none"}' where its name puts it on '{expected ?? "none"}'. State <EditorEngine>Wpf</EditorEngine> or <EditorEngine>Avalonia</EditorEngine> once, because Directory.Build.targets derives the define and the Avalonia test packages from it."
				);
			}

			if (document.Descendants("DefineConstants").Any(item => item.Value.Contains("AVALONIAEDIT", StringComparison.Ordinal)))
				violations.Add($"{project.RelativePath}: defines AVALONIAEDIT itself. State <EditorEngine>Avalonia</EditorEngine> instead.");
		}

		Assert.IsEmpty(violations, "Editor engines:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnAdapterProjectStatesItsEngineOnceAndTheNameAgrees()
	{
		List<string> violations = [];
		int adapters = 0;

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			// A toolkit adapter or its test project is a Toolkit project that names its engine.
			string? expected = project.Name.StartsWith("Nickelony.Toolkit.", StringComparison.Ordinal)
				? ProjectGraph.EngineSegment(project.Name)
				: null;

			XElement[] engineElements = [.. project.Document.Descendants("AdapterEngine")];

			if (expected is not null)
				adapters++;

			if (
				engineElements.Length != (expected is null ? 0 : 1)
				|| engineElements.Any(element => element.Attribute("Condition") is not null || element.Parent?.Attribute("Condition") is not null)
			)
			{
				violations.Add(
					$"{project.RelativePath}: has {engineElements.Length} AdapterEngine element(s), some conditional. A toolkit adapter states AdapterEngine exactly once and without a condition, and no other project states it."
				);
			}

			if (project.AdapterEngine != expected)
			{
				violations.Add(
					$"{project.RelativePath}: states AdapterEngine '{project.AdapterEngine ?? "none"}' where its name puts it on '{expected ?? "none"}'. State <AdapterEngine>Wpf</AdapterEngine> or <AdapterEngine>Avalonia</AdapterEngine> once, because Directory.Build.targets derives the define from it."
				);
			}

			foreach (
				string symbol in project
					.Document.Descendants("DefineConstants")
					.SelectMany(item => item.Value.Split(';', StringSplitOptions.TrimEntries))
			)
			{
				if (symbol.StartsWith("AVALONIA", StringComparison.Ordinal))
					violations.Add($"{project.RelativePath}: defines {symbol} itself. State <EditorEngine> or <AdapterEngine> instead.");
			}
		}

		Assert.IsGreaterThan(0, adapters, "The guard found no toolkit adapter project, so it checks nothing.");
		Assert.IsEmpty(violations, "Adapter engines:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}
}
