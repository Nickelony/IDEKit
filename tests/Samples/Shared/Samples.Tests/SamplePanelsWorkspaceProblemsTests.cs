using System.IO;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the rows that the problems list shows for files which no tab shows.</summary>
[TestClass]
public sealed class SamplePanelsWorkspaceProblemsTests
{
	private static WorkspaceDiagnostic Problem(string message, int line, int character) =>
		new(DiagnosticSeverity.Warning, message, new TextPositionRange(new TextPosition(line, character), new TextPosition(line, character + 3)));

	[TestMethod]
	public void ShowWorkspaceProblems_ListsEachProblemOfAFileNoTabShowsWithItsPlaceAndOffset()
	{
		using var directory = new TemporaryDirectory("sample-");

		string path = Path.Combine(directory.Path, "other.lua");
		const string text = "local a = 1\nlocal unused = 2\n";

		var panels = new SamplePanels(directory.Path);
		int changes = 0;

		panels.ProblemsChanged += (_, _) => changes++;

		panels.ShowWorkspaceProblems([(path, [Problem("Unused local.", 1, 6)])], readText: _ => text, isShown: _ => false);

		SampleLocation row = Assert.ContainsSingle(panels.Problems);

		Assert.AreEqual(1, changes);
		Assert.AreEqual("Warning  other.lua:2:7  Unused local.", row.Text);
		Assert.AreEqual(path, row.DocumentId);
		Assert.AreEqual(text.IndexOf("unused", StringComparison.Ordinal), row.Range.Offset);
	}

	[TestMethod]
	public void ShowWorkspaceProblems_SkipsAFileATabShowsAndAFileThatCannotBeRead()
	{
		using var directory = new TemporaryDirectory("sample-");

		string shown = Path.Combine(directory.Path, "shown.lua");
		string missing = Path.Combine(directory.Path, "missing.lua");
		string other = Path.Combine(directory.Path, "other.lua");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[(shown, [Problem("In a tab.", 0, 0)]), (missing, [Problem("Unreadable.", 0, 0)]), (other, [Problem("Listed.", 0, 0)])],
			readText: path => path == missing ? null : "text",
			isShown: path => path == shown
		);

		Assert.AreEqual("Warning  other.lua:1:1  Listed.", Assert.ContainsSingle(panels.Problems).Text);
	}

	[TestMethod]
	public void ShowWorkspaceProblems_WithNoFiles_ClearsTheRows()
	{
		using var directory = new TemporaryDirectory("sample-");

		var panels = new SamplePanels(directory.Path);

		panels.ShowWorkspaceProblems(
			[(Path.Combine(directory.Path, "other.lua"), [Problem("Unused local.", 0, 0)])],
			readText: _ => "text",
			isShown: _ => false
		);

		panels.ShowWorkspaceProblems([], readText: _ => "text", isShown: _ => false);

		Assert.IsEmpty(panels.Problems);
	}
}
