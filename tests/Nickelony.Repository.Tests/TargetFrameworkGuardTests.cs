using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A library targets the floor framework, and a WPF package targets its Windows flavor, so a host on a later .NET
/// consumes every package unchanged and a package that is not a WPF package loads on every operating system.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class TargetFrameworkGuardTests
{
	private const string Floor = "net8.0";
	private const string WindowsFloor = "net8.0-windows";

	[TestMethod]
	public void ALibraryTargetsTheFrameworkThatItsNameStates()
	{
		string fallback = DefaultTargetFramework();

		Assert.AreEqual(Floor, fallback, "Directory.Build.props sets another default target framework than the floor that the packages declare.");

		List<string> violations = [];

		foreach (ProjectFile library in RepositoryModel.SourceProjects)
		{
			XElement[] plural = [.. library.Document.Descendants("TargetFrameworks")];

			if (plural.Length > 0)
			{
				violations.Add($"{library.RelativePath}: sets TargetFrameworks, and a library targets one framework.");
				continue;
			}

			XElement[] singular = [.. library.Document.Descendants("TargetFramework")];

			string actual = singular.Length == 0 ? fallback : singular[0].Value.Trim();
			string expected = library.Name.EndsWith(".Wpf", StringComparison.Ordinal) ? WindowsFloor : Floor;

			if (singular.Length > 1 || singular.Any(element => element.Attribute("Condition") is not null) || actual != expected)
			{
				violations.Add(
					$"{library.RelativePath}: targets '{actual}' where its name puts it on '{expected}'. A package whose id ends in .Wpf targets {WindowsFloor}, and every other package targets {Floor}."
				);
			}
		}

		Assert.IsEmpty(violations, "Target frameworks:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>
	/// The framework that a project without a <c>TargetFramework</c> element of its own gets
	/// from <c>Directory.Build.props</c>.
	/// </summary>
	private static string DefaultTargetFramework()
	{
		var props = XDocument.Load(RepositoryPaths.Below("Directory.Build.props"));

		XElement? element = props.Descendants("TargetFramework").FirstOrDefault();

		Assert.IsNotNull(
			element,
			"Directory.Build.props sets no default TargetFramework, so a library without its own element has no framework to check."
		);

		return element.Value.Trim();
	}
}
