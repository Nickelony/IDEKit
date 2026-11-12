using System.IO;
using Nickelony.CodeKit.Documents.Views.Review;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers how the sample reviews a write of another program to the file of an open document.</summary>
[STATestClass]
public sealed class SampleOutsideWriteReviewTests
{
	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	public async Task AWriteToAnOpenSavedFile_OpensAReviewOfTheChange_ThatRejectingAHunkTakesBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				string before = pane.Editor.Text;
				string written = before.Replace("GREETINGS = 3", "GREETINGS = 4", StringComparison.Ordinal);

				ChangeReviewSession? session = null;

				workbench.Reviews.ReviewRequested += (_, e) => session = e.Session;

				await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, written), "The file could not be written.");
				await SampleTestHost.WaitUntilAsync(() => session is not null, "The write opened no review.");

				ChangeReviewDocument document = session!.Documents[0];

				Assert.AreEqual(written, pane.Editor.Text, "The editor shows the file at once.");
				Assert.IsTrue(document.IsApplied);
				Assert.AreEqual(before, document.BeforeText);
				Assert.IsFalse(pane.View.IsDirty);

				ChangeReviewResult result = await session.RejectHunkAsync(document.DocumentUri, document.Diff.Hunks[0]);

				Assert.AreEqual(ChangeReviewOutcome.Completed, result.Outcome);
				Assert.AreEqual(before, pane.Editor.Text);
				Assert.IsTrue(pane.View.IsDirty, "The earlier lines are unsaved changes of the document.");
				Assert.IsTrue(pane.Editor.CanUndo);
				Assert.IsTrue(session.IsResolved);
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
				int requests = 0;

				workbench.Reviews.ReviewRequested += (_, _) => requests++;

				pane.Editor.Document.Insert(0, "-- typed\n");

				await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, pane.Editor.Text.Replace("-- typed\n", string.Empty, StringComparison.Ordinal) + "-- other\n"), "The file could not be written.");

				// The watcher reports a change within its debounce delay, which the wait outlasts several times over.
				await Task.Delay(1500);

				Assert.AreEqual(0, requests);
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
