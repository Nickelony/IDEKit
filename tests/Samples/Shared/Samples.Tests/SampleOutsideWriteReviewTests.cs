using System.IO;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Toolkit.Commands;
#if AVALONIAEDIT
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.Samples.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers how the sample reviews a write of another program to the file of an open document, inline in the tab.</summary>
[STATestClass]
public sealed class SampleOutsideWriteReviewTests
{
	private static async Task<(SamplePane Pane, string Before, string Written, SampleOutsideReview Review)> WriteOutsideAsync(SampleWorkbench workbench)
	{
		SamplePane pane = workbench.LuaPane();

		string before = pane.Editor.Text;
		string written = before.Replace("GREETINGS = 3", "GREETINGS = 4", StringComparison.Ordinal);

		await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, written), "The file could not be written.");
		await SampleTestHost.WaitUntilAsync(() => workbench.Reviews.FindOutsideReview(pane.FilePath) is not null, "The write opened no review.");

		return (pane, before, written, workbench.Reviews.FindOutsideReview(pane.FilePath)!);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task AWriteToAnOpenSavedFile_MarksTheChangeInTheTab_ThatRejectingAHunkTakesBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				(SamplePane pane, string before, string written, SampleOutsideReview review) = await WriteOutsideAsync(workbench);

				ChangeReviewDocument document = review.Session.Documents[0];

				Assert.AreEqual(written, pane.Editor.Text, "The editor shows the file at once.");
				Assert.IsTrue(document.IsApplied);
				Assert.AreEqual(before, document.BeforeText);
				Assert.IsFalse(pane.View.IsDirty);
				Assert.HasCount(2, pane.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>(), "The tab has an icon to keep and an icon to undo.");

				InlineReviewPresenter presenter = review.PresenterOf(pane) ?? throw new AssertFailedException("The tab has no presenter.");
				ChangeReviewResult result = await presenter.RejectHunkAsync(document.Diff.Hunks[0]);

				Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
				Assert.AreEqual(before, pane.Editor.Text);
				Assert.IsTrue(pane.View.IsDirty, "The earlier lines are unsaved changes of the document.");
				Assert.IsTrue(pane.Editor.CanUndo);

				await SampleTestHost.WaitUntilAsync(() => workbench.Reviews.FindOutsideReview(pane.FilePath) is null, "The settled review stayed open.");
				Assert.IsEmpty(pane.Editor.TextArea.LeftMargins.OfType<DiffHunkMargin>());
			}
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task TheKeepCommand_SettlesTheReviewAndLeavesTheText_AndTheUndoCommandRestoresTheTextBefore()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				(SamplePane pane, string before, string written, _) = await WriteOutsideAsync(workbench);

				CommandRunResult kept = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.AcceptOutsideChanges));

				Assert.AreEqual(CommandRunOutcome.Completed, kept.Outcome, kept.Message);
				Assert.AreEqual(written, pane.Editor.Text);

				await SampleTestHost.WaitUntilAsync(() => workbench.Reviews.FindOutsideReview(pane.FilePath) is null, "The settled review stayed open.");

				CommandRunResult none = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.RejectOutsideChanges));

				Assert.AreEqual(CommandRunOutcome.Unavailable, none.Outcome, "A settled review has nothing to undo.");

				await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, before), "The file could not be written.");
				await SampleTestHost.WaitUntilAsync(() => workbench.Reviews.FindOutsideReview(pane.FilePath) is not null, "The second write opened no review.");

				CommandRunResult undone = await workbench.Commands.Runner.RunAsync(new CommandRunRequest(SampleCommandIds.RejectOutsideChanges));

				Assert.AreEqual(CommandRunOutcome.Completed, undone.Outcome, undone.Message);
				Assert.AreEqual(written, pane.Editor.Text, "Undoing the second write gives the text before it, which is the first write.");
			}
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task AWriteToAFileWithUnsavedEdits_OpensNoReview()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string saved = pane.Editor.Text;

				pane.Editor.Document.Insert(0, "-- typed\n");

				await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, saved + "-- other\n"), "The file could not be written.");

				// The watcher reports a change within its debounce delay, which the wait outlasts several times over.
				await Task.Delay(1500);

				Assert.IsNull(workbench.Reviews.FindOutsideReview(pane.FilePath));
			}
		);
	}

	// The reloader can still hold the file open from an earlier change, and on Windows that refuses the write.
	private static bool TryWrite(string path, string text)
	{
		try
		{
			File.WriteAllText(path, text);
			return true;
		}
		catch (IOException)
		{
			return false;
		}
	}
}
