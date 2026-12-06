using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Covers the confirmation that an edit with a change annotation needs before the applier changes a document or a file.
/// </summary>
[TestClass]
public sealed class WorkspaceEditApplierConfirmationTests
{
	private const string FirstText = "local value = 1";
	private const string SecondText = "return value";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	private static readonly ChangeAnnotation s_confirmed = new("Changes in comments")
	{
		Description = "Touches text that is not code.",
		NeedsConfirmation = true,
	};

	private static readonly ChangeAnnotation s_unconfirmed = new("Changes in tests");

	public required TestContext TestContext { get; set; }

	private static TextEdit Insert(string text, ChangeAnnotation? annotation) =>
		new(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text) { Annotation = annotation };

	private static TextDocumentEdit InsertInto(string path, string text, ChangeAnnotation? annotation) =>
		new(TestDocumentUris.Of(path), [Insert(text, annotation)]);

	// Inserts a line at the top of both files; the annotation of the edit is the one given.
	private static WorkspaceEdit EditOfBoth(TestHost host, ChangeAnnotation? annotation) =>
		new([InsertInto(host.First, "-- a\n", annotation), InsertInto(host.Second, "-- b\n", annotation)]);

	private static WorkspaceEditApplier Applier(TestHost host, Func<IReadOnlyList<ChangeAnnotationGroup>, CancellationToken, Task<bool>>? confirm)
	{
		return new(
			host.Coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = s_openOptions,
				SaveUnattachedDocuments = true,
				ConfirmAnnotatedEditAsync = confirm,
			}
		);
	}

	private static void AssertNothingChanged(TestHost host, WorkspaceEditApplyResult result)
	{
		Assert.IsTrue(result.Plan.Succeeded);
		Assert.IsEmpty(result.Plan.Targets);
		Assert.IsEmpty(result.OpenedDocuments);
		Assert.IsEmpty(result.SavedDocuments);
		Assert.IsEmpty(result.ResourceOperations);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.Second), out _));
	}

	[TestMethod]
	public async Task ApplyAsync_AnAnnotatedEditTheHostDeclines_ChangesNothingAndOpensNothing()
	{
		using var host = new TestHost();
		int asked = 0;

		WorkspaceEditApplyResult result = await Applier(
				host,

				(_, _) =>
				{
					asked++;
					return Task.FromResult(false);
				}
			)
			.ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken);

		Assert.AreEqual(1, asked);
		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Declined, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.NotConfirmed, result.Outcome);
		Assert.IsNull(result.Replacement);

		AssertNothingChanged(host, result);
	}

	[TestMethod]
	public async Task ApplyAsync_AnAnnotatedEditTheHostAccepts_AppliesTheWholeEdit()
	{
		using var host = new TestHost();
		int asked = 0;

		WorkspaceEditApplyResult result = await Applier(
				host,

				(_, _) =>
				{
					asked++;
					return Task.FromResult(true);
				}
			)
			.ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken);

		Assert.AreEqual(1, asked);
		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Accepted, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.Applied, result.Outcome);
		Assert.AreEqual(DocumentReplacementOutcome.Applied, result.Replacement?.Outcome);
		Assert.HasCount(2, result.SavedDocuments);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
		Assert.AreEqual("-- b\n" + SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditThatNeedsConfirmationWithNoHook_IsRefusedAndChangesNothing()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await Applier(host, confirm: null).ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.NoHook, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.NotConfirmed, result.Outcome);
		Assert.IsNull(result.Replacement);

		AssertNothingChanged(host, result);
	}

	[TestMethod]
	public async Task ApplyAsync_TheDefaultOptions_RefuseAnEditThatNeedsConfirmation()
	{
		using var host = new TestHost();

		WorkspaceEditApplyResult result = await new WorkspaceEditApplier(host.Coordinator).ApplyAsync(
			EditOfBoth(host, s_confirmed),
			TestContext.CancellationToken
		);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.NoHook, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.NotConfirmed, result.Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AnAnnotationThatNeedsNoConfirmation_AppliesWithoutAskingAndWithoutAHook()
	{
		using var host = new TestHost();
		int asked = 0;

		WorkspaceEditApplyResult asking = await Applier(
				host,

				(_, _) =>
				{
					asked++;
					return Task.FromResult(false);
				}
			)
			.ApplyAsync(EditOfBoth(host, s_unconfirmed), TestContext.CancellationToken);

		Assert.AreEqual(0, asked);
		Assert.AreEqual(WorkspaceEditConfirmationOutcome.NotRequired, asking.Confirmation);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));

		WorkspaceEditApplyResult silent = await Applier(host, confirm: null)
			.ApplyAsync(new WorkspaceEdit([InsertInto(host.Second, "-- c\n", s_unconfirmed)]), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.NotRequired, silent.Confirmation);
		Assert.AreEqual("-- c\n" + "-- b\n" + SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AnEditWithoutAnnotations_NeverAsks()
	{
		using var host = new TestHost();
		int asked = 0;

		WorkspaceEditApplyResult result = await Applier(
				host,

				(_, _) =>
				{
					asked++;
					return Task.FromResult(false);
				}
			)
			.ApplyAsync(EditOfBoth(host, annotation: null), TestContext.CancellationToken);

		Assert.AreEqual(0, asked);
		Assert.AreEqual(WorkspaceEditConfirmationOutcome.NotRequired, result.Confirmation);
		Assert.AreEqual("-- a\n" + FirstText, File.ReadAllText(host.First));
	}

	[TestMethod]
	public async Task ApplyAsync_HandsTheHookTheAnnotatedChangesGroupedByLabel()
	{
		using var host = new TestHost();
		IReadOnlyList<ChangeAnnotationGroup>? received = null;

		var edit = new WorkspaceEdit([InsertInto(host.First, "-- a\n", s_unconfirmed), InsertInto(host.Second, "-- b\n", s_confirmed)]);

		WorkspaceEditApplyResult result = await Applier(
				host,

				(groups, _) =>
				{
					received = groups;
					return Task.FromResult(true);
				}
			)
			.ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Accepted, result.Confirmation);
		Assert.IsNotNull(received);
		Assert.AreSequenceEqual(["Changes in tests", "Changes in comments"], [.. received.Select(group => group.Label)]);
		Assert.IsFalse(received[0].NeedsConfirmation);
		Assert.IsTrue(received[1].NeedsConfirmation);
		Assert.AreSequenceEqual(["Touches text that is not code."], received[1].Descriptions);
		Assert.AreSequenceEqual([host.First], [.. received[0].DocumentUris.Select(uri => uri.LocalPath)]);
		Assert.AreSequenceEqual([host.Second], [.. received[1].DocumentUris.Select(uri => uri.LocalPath)]);
	}

	[TestMethod]
	public async Task ApplyAsync_AsksBeforeItFirstAwaits_SoTheHookRunsOnTheThreadOfTheCaller()
	{
		using var host = new TestHost();

		int callerThread = Environment.CurrentManagedThreadId;
		int? hookThread = null;

		Task<WorkspaceEditApplyResult> pending = Applier(
				host,

				(_, _) =>
				{
					hookThread = Environment.CurrentManagedThreadId;
					return Task.FromResult(true);
				}
			)
			.ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken);

		Assert.AreEqual(callerThread, hookThread);

		await pending;
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledBeforeTheApply_NeverAsksAndReportsCanceled()
	{
		using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		int asked = 0;

		await cancellation.CancelAsync();

		WorkspaceEditApplyResult result = await Applier(
				host,

				(_, _) =>
				{
					asked++;
					return Task.FromResult(true);
				}
			)
			.ApplyAsync(EditOfBoth(host, s_confirmed), cancellation.Token);

		Assert.AreEqual(0, asked);
		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Canceled, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Replacement?.Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_ATokenCanceledWhileTheHostAnswers_ReportsCanceledAndChangesNothing()
	{
		using var host = new TestHost();
		using var cancellation = new CancellationTokenSource();

		WorkspaceEditApplyResult result = await Applier(
				host,

				async (_, token) =>
				{
					await cancellation.CancelAsync();
					token.ThrowIfCancellationRequested();

					return true;
				}
			)
			.ApplyAsync(EditOfBoth(host, s_confirmed), cancellation.Token);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Canceled, result.Confirmation);
		Assert.AreEqual(WorkspaceEditApplyOutcome.Canceled, result.Outcome);
		Assert.AreEqual(DocumentReplacementOutcome.Canceled, result.Replacement?.Outcome);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_AHookThatThrows_EndsTheApplyWithItsExceptionAndChangesNothing()
	{
		using var host = new TestHost();

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
			await Applier(host, (_, _) => throw new InvalidOperationException("The dialog failed."))
				.ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken)
		);

		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
		Assert.IsFalse(host.Store.TryGetSnapshot(TestDocumentUris.Of(host.First), out _));
	}

	[TestMethod]
	public async Task ApplyAsync_ADeclinedCreate_LeavesTheFileUncreated_AndAnAcceptedOneCreatesIt()
	{
		using var host = new TestHost();
		string path = host.PathOf("created.lua");

		var edit = new WorkspaceEdit([
			new CreateFile(TestDocumentUris.Of(path)) { Annotation = s_confirmed },
			InsertInto(path, "return 1", s_confirmed),
		]);

		WorkspaceEditApplyResult declined = await Applier(host, (_, _) => Task.FromResult(false)).ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Declined, declined.Confirmation);
		Assert.IsEmpty(declined.ResourceOperations);
		Assert.IsFalse(File.Exists(path));

		WorkspaceEditApplyResult accepted = await Applier(host, (_, _) => Task.FromResult(true)).ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Accepted, accepted.Confirmation);
		Assert.AreEqual(ResourceOperationOutcome.Applied, Assert.ContainsSingle(accepted.ResourceOperations).Outcome);
		Assert.AreEqual("return 1", File.ReadAllText(path));
	}

	[TestMethod]
	public async Task ApplyAsync_ADeclinedDeleteAndRename_LeaveTheFilesWhereTheyAre()
	{
		using var host = new TestHost();

		var edit = new WorkspaceEdit([
			new RenameFile(TestDocumentUris.Of(host.First), TestDocumentUris.Of(host.PathOf("moved.lua"))) { Annotation = s_confirmed },
			new DeleteFile(TestDocumentUris.Of(host.Second)) { Annotation = s_confirmed },
		]);

		WorkspaceEditApplyResult result = await Applier(host, (_, _) => Task.FromResult(false)).ApplyAsync(edit, TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Declined, result.Confirmation);
		Assert.IsEmpty(result.ResourceOperations);
		Assert.IsFalse(File.Exists(host.PathOf("moved.lua")));
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
		Assert.AreEqual(SecondText, File.ReadAllText(host.Second));
	}

	[TestMethod]
	public async Task ApplyAsync_WithAHistoryTracker_ADeclinedEditLeavesNothingToUndo()
	{
		using var host = new TestHost();
		using var histories = new DocumentHistoryTracker(host.Coordinator);

		var applier = new WorkspaceEditApplier(
			host.Coordinator,

			new WorkspaceEditApplierOptions
			{
				OpenOptions = s_openOptions,
				SaveUnattachedDocuments = true,
				Histories = histories,
				ConfirmAnnotatedEditAsync = (_, _) => Task.FromResult(false),
			}
		);

		WorkspaceEditApplyResult result = await applier.ApplyAsync(EditOfBoth(host, s_confirmed), TestContext.CancellationToken);

		Assert.AreEqual(WorkspaceEditConfirmationOutcome.Declined, result.Confirmation);
		Assert.IsFalse(histories.GetOrCreateHistory(DocumentUri.FromLocalPath(host.First)).CanUndo);
		Assert.AreEqual(FirstText, File.ReadAllText(host.First));
	}

	private sealed class TestHost : IDisposable
	{
		private readonly TemporaryFolder _directory = new();

		internal TestHost()
		{
			First = PathOf("first.lua");
			Second = PathOf("second.lua");

			File.WriteAllText(First, FirstText);
			File.WriteAllText(Second, SecondText);

			Store = new DocumentStore(new LocalDocumentFileSystem());

			Coordinator = new DocumentViewCoordinator(
				Store,

				new ScriptedUiDispatcher(action =>
				{
					action();
					return Task.CompletedTask;
				})
			);
		}

		internal string First { get; }

		internal string Second { get; }

		internal DocumentStore Store { get; }

		internal DocumentViewCoordinator Coordinator { get; }

		internal string PathOf(string name) => Path.Combine(_directory.Path, name);

		public void Dispose() => _directory.Dispose();
	}
}
