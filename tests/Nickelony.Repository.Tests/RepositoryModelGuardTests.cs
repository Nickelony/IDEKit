using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The folders, packages and names that the guard model spells out exist and hold something, so a renamed folder fails
/// a run instead of leaving a guard that reads nothing and passes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class RepositoryModelGuardTests
{
	[TestMethod]
	public void ASourceFolderThatDoesNotExistFailsTheHelperAndNamesTheFolder() =>
		AssertFailureNames("src/NoSuchFolder", () => RepositoryModel.SourcePathsUnder("src/NoSuchFolder"));

	[TestMethod]
	public void ASubfolderListOfAFolderThatDoesNotExistFailsTheHelperAndNamesTheFolder() =>
		AssertFailureNames("src/NoSuchFolder", () => RepositoryModel.SubfoldersOf("src/NoSuchFolder"));

	[TestMethod]
	public void AFolderWithoutLibraryProjectsFailsTheHelperAndNamesTheFolder() =>
		AssertFailureNames("src/NoSuchFolder", () => RepositoryModel.SourceProjectsUnder("src/NoSuchFolder"));

	[TestMethod]
	public void ATemporaryProjectOfTheMarkupCompilerIsNoProjectOfTheRepository()
	{
		string folder = Path.Combine(Path.GetTempPath(), "nickelony-transient-" + Guid.NewGuid().ToString("N"));

		try
		{
			_ = Directory.CreateDirectory(folder);

			string project = Path.Combine(folder, "Nickelony.Sample.Wpf.csproj");
			string temporary = Path.Combine(folder, "Nickelony.Sample.Wpf_wre1x0cu_wpftmp.csproj");

			File.WriteAllText(project, "<Project />");
			File.WriteAllText(temporary, "<Project />");

			Assert.AreEqual(project, Assert.ContainsSingle(RepositoryModel.EnumerateFiles(folder, "*.csproj")));
			Assert.IsTrue(RepositoryPaths.IsTransient(temporary));
			Assert.IsFalse(RepositoryPaths.IsTransient(project));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public void EverySharedHomeFolderExistsAndHoldsASourceFile()
	{
		IReadOnlyList<string> paths = RepositoryModel.SourcePathsUnder([.. RepositoryModel.SharedHomes.Select(home => home.Folder)]);
		Assert.IsNotEmpty(paths, $"{nameof(RepositoryModel.SharedHomes)} names no folder that holds a source file.");
	}

	[TestMethod]
	public void EverySharedTestTreeFolderHoldsASubfolder()
	{
		foreach (string folder in RepositoryModel.SharedTreeFolders)
			Assert.IsNotEmpty(RepositoryModel.SubfoldersOf(folder), $"The shared test tree folder '{folder}' holds no subfolder.");
	}

	[TestMethod]
	public void EveryInternalOnlyFolderExistsAndHoldsASourceFile()
	{
		IReadOnlyList<string> paths = RepositoryModel.SourcePathsUnder([.. RepositoryModel.InternalOnlyFolders]);
		Assert.IsNotEmpty(paths, $"{nameof(RepositoryModel.InternalOnlyFolders)} names no folder that holds a source file.");
	}

	[TestMethod]
	public void EveryFlatNamespaceFamilyHoldsALibraryProject() =>
		Assert.IsNotEmpty(RepositoryModel.FlatNamespacePackages, "No library sits in a family folder whose packages declare one flat namespace.");

	[TestMethod]
	public void TheProviderPackageIsAProjectThatALanguagePackageReferences()
	{
		Assert.IsTrue(
			RepositoryModel.HasProject(RepositoryModel.ProviderPackage),
			$"The repository holds no project named '{RepositoryModel.ProviderPackage}'. If it was renamed, update {nameof(RepositoryModel.ProviderPackage)}."
		);

		Assert.IsNotEmpty(RepositoryModel.LanguagePackages, $"No library references '{RepositoryModel.ProviderPackage}'.");
	}

	[TestMethod]
	public void EveryProjectReferenceNamesAProjectOfTheRepository()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.Projects)
		{
			foreach (string reference in project.ProjectReferences.Where(reference => !RepositoryModel.HasProject(reference)))
			{
				violations.Add(
					$"{project.RelativePath}: references '{reference}', which no project file below src, samples, benchmarks or tests defines. "
						+ "Fix the reference, or the folder name that the project moved to."
				);
			}
		}

		Assert.IsEmpty(violations, "Project references:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void TheLibrariesDeclarePublicApiBaselines() =>
		Assert.IsNotEmpty(RepositoryModel.PublicApiBaselines(), "No public API baseline sits below src.");

	private static void AssertFailureNames(string folder, Action call)
	{
		AssertFailedException failure = Assert.Throws<AssertFailedException>(call);

		Assert.Contains(folder, failure.Message, $"The failure message does not name '{folder}'.");
		Assert.Contains("update", failure.Message, "The failure message does not tell the reader to update the literal.");
	}
}
