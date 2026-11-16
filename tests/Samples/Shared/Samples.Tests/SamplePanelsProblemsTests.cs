using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers how the problems list orders, counts and filters the rows that its tracker holds.</summary>
[TestClass]
public sealed class SamplePanelsProblemsTests
{
	private static WorkspaceDiagnostic Problem(DiagnosticSeverity severity, string message, string? source = null) =>
		new(severity, message, new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1))) { Source = source };

	[TestMethod]
	public void ProblemsTitle_WithNoProblems_IsJustTheName()
	{
		using var directory = new TemporaryDirectory("sample-");
		Assert.AreEqual("Problems", new SamplePanels(directory.Path).ProblemsTitle);
	}

	[TestMethod]
	public void ProblemsTitle_WithProblems_NamesTheCountsOfErrorsAndWarnings()
	{
		using var directory = new TemporaryDirectory("sample-");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[
				(
					Path.Combine(directory.Path, "other.lua"),

					[
						Problem(DiagnosticSeverity.Error, "Broken."),
						Problem(DiagnosticSeverity.Warning, "Unused."),
						Problem(DiagnosticSeverity.Warning, "Shadowed."),
					]
				),
			],

			readText: _ => "text",
			isShown: _ => false
		);

		Assert.AreEqual("Problems (1 error, 2 warnings)", panels.ProblemsTitle);
	}

	[TestMethod]
	public void ProblemFilterText_CutsTheRowsAndTheTitleSaysHowManyAreShown()
	{
		using var directory = new TemporaryDirectory("sample-");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[
				(
					Path.Combine(directory.Path, "other.lua"),
					[Problem(DiagnosticSeverity.Error, "Broken."), Problem(DiagnosticSeverity.Warning, "Unused local.")]
				),
			],

			readText: _ => "text",
			isShown: _ => false
		);

		int changes = 0;
		panels.ProblemsChanged += (_, _) => changes++;

		panels.ProblemFilterText = "UNUSED";

		Assert.Contains("Unused local.", Assert.ContainsSingle(panels.Problems).Text);
		Assert.AreEqual("Problems (0 errors, 1 warning; 1 of 2 shown)", panels.ProblemsTitle);
		Assert.AreEqual(1, changes);

		panels.ProblemFilterText = string.Empty;

		Assert.HasCount(2, panels.Problems);
		Assert.AreEqual("Problems (1 error, 1 warning)", panels.ProblemsTitle);
	}

	[TestMethod]
	public void Problems_OfSeveralSourcesAndFiles_ComeSourceByFileByPlace()
	{
		using var directory = new TemporaryDirectory("sample-");

		string first = Path.Combine(directory.Path, "a.lua");
		string second = Path.Combine(directory.Path, "b.lua");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[
				(
					first,

					[
						Problem(DiagnosticSeverity.Warning, "Warn.", source: "lua"),
						Problem(DiagnosticSeverity.Error, "Err.", source: "lua"),
						Problem(DiagnosticSeverity.Warning, "Roslyn.", source: "roslyn"),
					]
				),

				(second, [Problem(DiagnosticSeverity.Warning, "Other.", source: "lua")]),
			],

			readText: _ => "text",
			isShown: _ => false
		);

		// The sources come in name order, the files of a source in name order, and an error comes before a warning in a file.
		Assert.AreSequenceEqual(["Err.", "Warn.", "Other.", "Roslyn."], [.. panels.Problems.Select(row => row.Text.Split("  ")[^1])]);
	}

	[TestMethod]
	public void Problems_AfterTheFilterHidesAFile_ReturnWhenTheFilterClears()
	{
		using var directory = new TemporaryDirectory("sample-");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[
				(Path.Combine(directory.Path, "a.lua"), [Problem(DiagnosticSeverity.Error, "In a.")]),
				(Path.Combine(directory.Path, "b.lua"), [Problem(DiagnosticSeverity.Error, "In b.")]),
			],

			readText: _ => "text",
			isShown: _ => false
		);

		panels.ProblemFilterText = "b.lua";

		Assert.AreEqual("In b.", Assert.ContainsSingle(panels.Problems).Text.Split("  ")[^1]);

		panels.ProblemFilterText = string.Empty;

		Assert.HasCount(2, panels.Problems);
	}
}
