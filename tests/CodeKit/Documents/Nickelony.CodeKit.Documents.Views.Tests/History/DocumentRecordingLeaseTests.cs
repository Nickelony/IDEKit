using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

[TestClass]
public sealed class DocumentRecordingLeaseTests
{
	private string? _author;

	public required TestContext TestContext { get; set; }

	// A dispatcher of another window runs the refresh later, when the author and the group of the publisher are the current ones.
	[TestMethod]
	public async Task Record_InAnotherWindowThanTheTyping_IsTheStepOfWhoeverTyped()
	{
		using var window = new DedicatedThreadDispatcher("window");

		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", window);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		await window.InvokeAsync(() => recorder.Join(histories, () => _author), TestContext.CancellationToken);
		typist.Join(histories, () => _author);

		_author = "ada";
		typist.Type("typed");
		_author = "agent";

		using (histories.UndoTracker.BeginGroup("Format", "agent"))
			await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.AreEqual("typed", recorder.Text);
		Assert.AreSequenceEqual(["Edit by ada"], Steps(history));
	}

	// The view implements the contract itself, so nothing but its edit event tells who typed.
	[TestMethod]
	public async Task Record_OfTypingInAViewWithoutTheBaseClass_IsTheStepOfWhoeverTypedLast()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new FakePublishingView("typist");

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		using DocumentRecordingLease lease = histories.JoinRecording(DocumentUri.FromLocalPath(host.DocumentPath), typist, _ => { }, () => _author);

		_author = "ada";
		typist.Type("typed");
		_author = "agent";

		using (histories.UndoTracker.BeginGroup("Format", "agent"))
			await histories.PublishAsync(history, TestContext.CancellationToken);

		Assert.AreSequenceEqual(["Edit by ada"], Steps(history));
	}

	[TestMethod]
	public async Task Record_OfAReplacementThatNobodyTyped_IsTheStepOfWhoeverMadeIt()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var recorder = new RecordingWindowView("recorder", host.Dispatcher);
		var typist = new RecordingWindowView("typist", host.Dispatcher);

		UndoHistory history = await OpenAsync(host, histories, recorder, typist);

		recorder.Join(histories, () => _author);
		typist.Join(histories, () => _author);

		_author = "ada";
		typist.Type("typed");
		await histories.PublishAsync(history, TestContext.CancellationToken);

		_author = "agent";

		Assert.IsTrue(host.Coordinator.Documents.TryGetSnapshot(DocumentUri.FromLocalPath(host.DocumentPath), out DocumentSnapshot? snapshot));

		_ = await host.Coordinator.ReplaceAsync(
			new DocumentReplaceRequest(snapshot.Identity, "formatted", snapshot.FileFormat),
			TestContext.CancellationToken
		);

		Assert.AreSequenceEqual(["Edit by agent", "Edit by ada"], Steps(history));
	}

	[TestMethod]
	public async Task ABlankAuthor_IsRefusedWhereTheResolverIsAsked()
	{
		await using var host = new CoordinatorTestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var typist = new RecordingWindowView("typist", host.Dispatcher);

		_ = await OpenAsync(host, histories, new RecordingWindowView("recorder", host.Dispatcher), typist);
		typist.Join(histories, () => " ");

		_ = Assert.ThrowsExactly<ArgumentException>(() => typist.Type("typed"));
	}

	private async Task<UndoHistory> OpenAsync(CoordinatorTestHost host, DocumentHistoryTracker histories, params IDocumentView[] views)
	{
		foreach (IDocumentView view in views)
			_ = await host.Coordinator.OpenWithViewAsync(host.DocumentPath, view, cancellationToken: TestContext.CancellationToken);

		return histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.DocumentPath));
	}

	private static string[] Steps(UndoHistory history) =>
		[.. history.UndoSteps.Select(step => $"{step.Description} by {string.Join("+", step.Authors)}")];
}
