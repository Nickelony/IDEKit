using System.IO;
using System.Text.Json;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Testing;
using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the editor command that proposes a change for the person to review, with the review window replaced
/// by a scripted decision.
/// </summary>
[STATestClass]
public sealed class SampleReviewCommandTests
{
	private static object Edit(string path, string oldText, string newText)
	{
		return new
		{
			path,
			oldText,
			newText,
		};
	}

	private static Task<CommandRunResult> ProposeAsync(SampleWorkbench workbench, params object[] edits)
	{
		string text = $"editor.proposeChange {JsonSerializer.Serialize(new { edits, description = "Test change" })}";

		Assert.IsTrue(CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error), error);

		return workbench.Commands.Runner.RunAsync(request);
	}

	// Stands in for the window: it decides the first hunk of the review as the test says, rejects the rest and closes.
	private static void Decide(SampleWorkbench workbench, bool acceptFirst)
	{
		workbench.Reviews.ReviewRequested += async (_, e) =>
		{
			ChangeReviewDocument document = e.Session.Documents[0];

			if (acceptFirst)
				await e.Session.AcceptHunkAsync(document.DocumentUri, document.Diff.Hunks[0]);
			else
				await e.Session.RejectHunkAsync(document.DocumentUri, document.Diff.Hunks[0]);

			await e.Session.RejectAllAsync();

			e.NotifyClosed();
		};
	}

	[TestMethod]
	public async Task ProposeChange_ApplyOnlyTheAcceptedHunk_AndAnswersWhatThePersonDecided()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				Decide(workbench, acceptFirst: true);

				CommandRunResult result = await ProposeAsync(
					workbench,
					Edit(pane.FilePath, "GREETINGS = 3", "GREETINGS = 4"),
					Edit(pane.FilePath, "prnt(", "print(")
				);

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

				JsonElement answer = result.Value ?? throw new AssertFailedException("The command answered nothing.");
				JsonElement file = answer.GetProperty("files")[0];

				Assert.AreEqual(1, answer.GetProperty("files").GetArrayLength());
				Assert.AreEqual(1, file.GetProperty("accepted").GetInt32());
				Assert.AreEqual(1, file.GetProperty("rejected").GetInt32());
				Assert.AreEqual(0, file.GetProperty("pending").GetInt32());
				Assert.IsTrue(answer.GetProperty("resolved").GetBoolean());
				Assert.AreNotEqual(before, pane.Editor.Text);
				Assert.IsTrue(pane.Editor.CanUndo);
			}
		);
	}

	[TestMethod]
	public async Task ProposeChange_RejectEverything_LeavesTheDocumentAsItWas()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				string before = pane.Editor.Text;

				Decide(workbench, acceptFirst: false);

				CommandRunResult result = await ProposeAsync(workbench, Edit(pane.FilePath, "prnt(", "print("));

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual(0, result.Value!.Value.GetProperty("files")[0].GetProperty("accepted").GetInt32());
				Assert.AreEqual(before, pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ProposeChange_ATextThatOccursTwice_IsRefusedBeforeAnyReview()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				workbench.Reviews.ReviewRequested += (_, _) => Assert.Fail("A refused proposal opens no review.");

				CommandRunResult result = await ProposeAsync(workbench, Edit(pane.FilePath, "e", "E"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("more than once", result.Message!);
			}
		);
	}

	[TestMethod]
	public async Task ProposeChange_ToAFileThatNoTabShows_OpensItInTheBackgroundAndReviewsIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(directory.Path, "notes.txt");

				await File.WriteAllTextAsync(path, "alpha\nbeta\n");

				Assert.IsNull(workbench.Tabs.Panes.Find(path));

				Decide(workbench, acceptFirst: true);

				CommandRunResult result = await ProposeAsync(workbench, Edit(path, "beta", "BETA"));

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual(1, result.Value!.Value.GetProperty("files")[0].GetProperty("accepted").GetInt32());
				Assert.AreEqual("alpha\nBETA\n", workbench.Tabs.Panes.Find(path)!.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task ProposeChange_WithNoWindowToShowTheReview_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				CommandRunResult result = await ProposeAsync(workbench, Edit(pane.FilePath, "prnt(", "print("));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("No window", result.Message!);
			}
		);
	}
}
