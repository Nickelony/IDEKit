using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.Testing;
using Nickelony.Toolkit.Commands;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the command that proposes a change for the person to review, with the review window replaced by a scripted decision.</summary>
[STATestClass]
public sealed class SampleReviewCommandTests
{
	private static Task<CommandRunResult> ProposeAsync(SampleWorkbench workbench, string path, params ProposedEdit[] edits) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.ProposeChange, new ProposeChangeArguments(edits, "Test change")));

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
					pane.FilePath,
					new ProposedEdit(pane.FilePath, "GREETINGS = 3", "GREETINGS = 4"),
					new ProposedEdit(pane.FilePath, "prnt(", "print(")
				);

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

				ProposedChangeResult answer = result.ReadValue<ProposedChangeResult>() ?? throw new AssertFailedException("The command answered nothing.");
				ReviewedFile file = Assert.ContainsSingle(answer.Files);

				Assert.AreEqual(1, file.Accepted);
				Assert.AreEqual(1, file.Rejected);
				Assert.AreEqual(0, file.Pending);
				Assert.IsTrue(answer.Resolved);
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

				CommandRunResult result = await ProposeAsync(workbench, pane.FilePath, new ProposedEdit(pane.FilePath, "prnt(", "print("));

				Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
				Assert.AreEqual(0, result.ReadValue<ProposedChangeResult>()!.Files[0].Accepted);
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

				CommandRunResult result = await ProposeAsync(workbench, pane.FilePath, new ProposedEdit(pane.FilePath, "e", "E"));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("more than once", result.Message!);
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

				CommandRunResult result = await ProposeAsync(workbench, pane.FilePath, new ProposedEdit(pane.FilePath, "prnt(", "print("));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.Contains("No window", result.Message!);
			}
		);
	}
}
