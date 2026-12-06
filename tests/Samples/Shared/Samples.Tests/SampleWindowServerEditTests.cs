using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Drives an edit that a language server asks for through the real window, as the server does while it runs the command
/// of a quick fix.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleWindowServerEditTests
{
	private static WorkspaceEdit Insert(DocumentUri documentUri, int line, string text) =>
		new([new TextDocumentEdit(documentUri, [new TextEdit(new TextPositionRange(new TextPosition(line, 0), new TextPosition(line, 0)), text)])]);

	[TestMethod]
	public async Task ApplyServerEditAsync_FromAConnectionThread_ChangesTheOpenDocumentAndReportsItApplied()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				// The language server asks on a thread of its own, and the documents belong to the UI thread.
				bool applied = await Task.Run(() =>
					workbench.Servers.ApplyServerEditAsync(Insert(TestDocumentUris.Of(pane.FilePath), 0, "-- from the server\n"))
				);

				Assert.IsTrue(applied);
				Assert.AreEqual("-- from the server\n" + before, pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ApplyServerEditAsync_ForAnEditTheDocumentsRefuse_AnswersNotAppliedAndLeavesTheText()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				var reports = new List<string>();

				workbench.StatusBar.StatusChanged += (_, e) => reports.Add(e.Message);

				// A document that does not exist is a plan issue, so nothing changes.
				bool applied = await Task.Run(() =>
					workbench.Servers.ApplyServerEditAsync(Insert(TestDocumentUris.Of(System.IO.Path.Combine(directory.Path, "missing.lua")), 0, "x"))
				);

				Assert.IsFalse(applied);
				Assert.AreEqual(before, pane.Editor.Text);
				Assert.Contains(static report => report.Contains("was not applied", StringComparison.Ordinal), reports);
			}
		);
	}

	[TestMethod]
	public async Task AnAnnotatedEditTheUserDeclines_IsNotApplied_ForTheServerAndForTheQuickFixHook()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				var reports = new List<string>();

				workbench.StatusBar.StatusChanged += (_, e) => reports.Add(e.Message);
				workbench.EditApplier.ConfirmAnnotatedEditAsync = (_, _) => Task.FromResult(false);

				var annotation = new ChangeAnnotation("Changes in comments") { NeedsConfirmation = true };

				var edit = new WorkspaceEdit([
					new TextDocumentEdit(
						TestDocumentUris.Of(pane.FilePath),
						[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), "-- annotated\n") { Annotation = annotation }]
					),
				]);

				// The quick fix hook answers false, which ends the run as refused, and the language server hears the same.
				Assert.IsFalse(await workbench.EditApplier.ApplyAsync(edit));
				Assert.IsFalse(await Task.Run(() => workbench.Servers.ApplyServerEditAsync(edit)));
				Assert.AreEqual(before, pane.Editor.Text);
				Assert.Contains(static report => report.Contains("did not confirm", StringComparison.Ordinal), reports);
			}
		);
	}

	[TestMethod]
	public async Task ApplyServerEditAsync_ForAFileOutsideTheSampleFolder_AnswersNotAppliedAndTouchesNothing()
	{
		using var directory = new TemporaryFolder("sample-");
		using var outside = new TemporaryFolder("sample-outside-");

		string outsideFile = System.IO.Path.Combine(outside.Path, "elsewhere.lua");

		System.IO.File.WriteAllText(outsideFile, "-- not the sample's\n");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SampleWorkbench workbench = window.Workbench;
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				var reports = new List<string>();

				workbench.StatusBar.StatusChanged += (_, e) => reports.Add(e.Message);

				bool applied = await Task.Run(() =>
					workbench.Servers.ApplyServerEditAsync(Insert(TestDocumentUris.Of(outsideFile), 0, "-- written by a server\n"))
				);

				// The edit reaches no file of the sample, and the status line says why.
				Assert.IsFalse(applied);
				Assert.AreEqual(before, pane.Editor.Text);
				Assert.AreEqual("-- not the sample's\n", System.IO.File.ReadAllText(outsideFile));
				Assert.Contains(static report => report.Contains("outside the sample folder", StringComparison.Ordinal), reports);
			}
		);
	}
}
