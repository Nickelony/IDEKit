using System.Text.Json;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the command that proposes edits for the user to review: the unique text that names each edit,
/// the line terminators of the document, what the host receives, what the user decided and the refusals
/// before any review opens.
/// </summary>
[TestClass]
public sealed class EditorProposeChangeCommandTests
{
	private static readonly string s_firstPath = TestPaths.Script("first.lua");
	private static readonly string s_secondPath = TestPaths.Script("second.lua");

	private static readonly DocumentUri s_first = TestDocumentUris.Of(s_firstPath);
	private static readonly DocumentUri s_second = TestDocumentUris.Of(s_secondPath);

	private static object Edit(string path, string oldText, string newText)
	{
		return new
		{
			path,
			oldText,
			newText,
		};
	}

	// Plays the host: it reads the given texts, records the requests it is asked to review and decides each document with the given counts.
	private sealed class ReviewingHost : IDisposable
	{
		private readonly Dictionary<string, string> _texts;

		internal ReviewingHost(
			Dictionary<string, string> texts,
			Func<ChangeReviewRequest, IReadOnlyList<DocumentReviewDecision>>? decide = null,
			EditorCommandOptions? options = null
		)
		{
			_texts = new Dictionary<string, string>(texts, StringComparer.OrdinalIgnoreCase);

			Host = new EditorCommandTestHost(
				options,
				readText: (uri, _) => Task.FromResult(_texts.GetValueOrDefault(uri.LocalPath!)),

				reviewChange: (request, _) =>
				{
					Requests.Add(request);

					return Task.FromResult(
						decide?.Invoke(request)
							??
							[
								.. request.Documents.Select(document => new DocumentReviewDecision(
									DocumentUri: document.DocumentUri,
									AcceptedCount: 1,
									RejectedCount: 0,
									PendingCount: 0
								)),
							]
					);
				}
			);
		}

		internal EditorCommandTestHost Host { get; }

		internal List<ChangeReviewRequest> Requests { get; } = [];

		public void Dispose() => Host.Dispose();
	}

	[TestMethod]
	public void CreateCommands_AReviewHookWithoutAWayToReadText_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new EditorCommandTestHost(reviewChange: (_, _) => Task.FromResult<IReadOnlyList<DocumentReviewDecision>>([]))
		);
	}

	[TestMethod]
	public void CreateCommands_ListsTheProposeCommandAsAnActionOnlyWhenTheHostReviews()
	{
		using var without = new EditorCommandTestHost();
		using var with = new ReviewingHost([]);

		Assert.IsFalse(without.Descriptors.Any(command => command.Id == "editor.proposeChange"));
		Assert.AreEqual(CommandKind.Action, with.Host.Descriptors.Single(command => command.Id == "editor.proposeChange").Kind);
	}

	[TestMethod]
	public async Task ProposeChange_HandsTheHostTheProposedTextAndAnswersWhatThePersonDecided()
	{
		var texts = new Dictionary<string, string> { [s_firstPath] = "alpha\nbeta\ngamma\n" };

		using var host = new ReviewingHost(
			texts,
			request => [new DocumentReviewDecision(DocumentUri: request.Documents[0].DocumentUri, AcceptedCount: 1, RejectedCount: 1, PendingCount: 0)]
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync(
				"editor.proposeChange",
				new { edits = new[] { Edit(s_firstPath, "alpha", "ALPHA"), Edit(s_firstPath, "gamma", "GAMMA") }, description = "  Shout  " }
			)
		);

		ChangeReviewRequest request = Assert.ContainsSingle(host.Requests);
		ProposedDocument document = Assert.ContainsSingle(request.Documents);

		Assert.AreEqual("Shout", request.Title);
		Assert.IsTrue(TestPaths.IdentityPolicy.Comparer.Equals(s_first, document.DocumentUri));
		Assert.AreEqual("ALPHA\nbeta\nGAMMA\n", document.Text);

		Assert.AreEqual(s_firstPath, answer.GetProperty("files")[0].GetProperty("path").GetString());
		Assert.AreEqual(1, answer.GetProperty("files")[0].GetProperty("accepted").GetInt32());
		Assert.AreEqual(1, answer.GetProperty("files")[0].GetProperty("rejected").GetInt32());
		Assert.AreEqual(0, answer.GetProperty("files")[0].GetProperty("pending").GetInt32());
		Assert.IsTrue(answer.GetProperty("resolved").GetBoolean());
		Assert.Contains("accepted 1 hunk(s) and rejected 1", answer.GetProperty("message").GetString()!);
	}

	[TestMethod]
	public async Task ProposeChange_WhileTheReviewIsOpen_ReportsThatItWaitsAtEachIntervalAndStopsWhenTheReviewCloses()
	{
		var review = new TaskCompletionSource<IReadOnlyList<DocumentReviewDecision>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var progress = new RecordingCommandProgress();

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>("alpha"),
			reviewChange: (_, _) => review.Task,
			reviewNoticeInterval: TimeSpan.FromMilliseconds(20)
		);

		Task<CommandRunResult> running = host.RunWithProgressAsync(
			$"editor.proposeChange {System.Text.Json.JsonSerializer.Serialize(new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } })}",
			progress
		);

		await TestPolling.UntilAsync(() => progress.Count >= 3, TimeSpan.FromSeconds(10));

		Assert.IsFalse(running.IsCompleted);
		Assert.IsTrue(progress.Messages.All(message => message == "Waiting for the user to review the proposed change to 1 document."));

		review.SetResult([new DocumentReviewDecision(DocumentUri: s_first, AcceptedCount: 1, RejectedCount: 0, PendingCount: 0)]);

		Assert.AreEqual(CommandRunOutcome.Completed, (await running.WaitAsync(TimeSpan.FromSeconds(10))).Outcome);

		int after = progress.Count;
		await Task.Delay(150);

		Assert.AreEqual(after, progress.Count, "no notice follows the end of the review");
	}

	[TestMethod]
	public async Task ProposeChange_ForTwoDocuments_NamesTheCountInTheNotice()
	{
		var review = new TaskCompletionSource<IReadOnlyList<DocumentReviewDecision>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var progress = new RecordingCommandProgress();

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>("alpha"),
			reviewChange: (_, _) => review.Task,
			reviewNoticeInterval: TimeSpan.FromMilliseconds(20)
		);

		string edits = System.Text.Json.JsonSerializer.Serialize(
			new { edits = new[] { Edit(s_firstPath, "alpha", "beta"), Edit(s_secondPath, "alpha", "beta") } }
		);

		Task<CommandRunResult> running = host.RunWithProgressAsync($"editor.proposeChange {edits}", progress);

		await TestPolling.UntilAsync(() => progress.Count >= 1, TimeSpan.FromSeconds(10));

		Assert.AreEqual("Waiting for the user to review the proposed change to 2 documents.", progress.Messages[0]);

		review.SetResult([]);
		await running.WaitAsync(TimeSpan.FromSeconds(10));
	}

	[TestMethod]
	public async Task ProposeChange_ThatChangesNothing_OpensNoReviewAndReportsNothing()
	{
		var progress = new RecordingCommandProgress();

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>("alpha"),
			reviewChange: (_, _) => throw new InvalidOperationException("No review opens for a change that changes nothing."),
			reviewNoticeInterval: TimeSpan.FromMilliseconds(20)
		);

		CommandRunResult result = await host.RunWithProgressAsync(
			$"editor.proposeChange {System.Text.Json.JsonSerializer.Serialize(new { edits = new[] { Edit(s_firstPath, "alpha", "alpha") } })}",
			progress
		);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		Assert.AreEqual(0, progress.Count);
	}

	[TestMethod]
	public async Task ProposeChange_NamesTheVersionTheHostGivesAfterTheReviewClosed()
	{
		bool reviewClosed = false;
		long version = 4;

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>("alpha"),

			reviewChange: (request, _) =>
			{
				reviewClosed = true;
				version = 5;

				return Task.FromResult<IReadOnlyList<DocumentReviewDecision>>([
					new DocumentReviewDecision(DocumentUri: request.Documents[0].DocumentUri, AcceptedCount: 1, RejectedCount: 0, PendingCount: 0),
				]);
			},

			getDocumentVersion: (_, _) =>
			{
				Assert.IsTrue(reviewClosed, "the version is read after the review, so it numbers the text with the accepted hunks");
				return Task.FromResult<long?>(version);
			}
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(
			await host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } })
		);

		Assert.AreEqual(5, answer.GetProperty("files")[0].GetProperty("version").GetInt64());
	}

	[TestMethod]
	public async Task ProposeChange_WithoutAVersionHook_NamesNoVersion()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "alpha" });

		JsonElement answer = EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } })
		);

		Assert.AreEqual(JsonValueKind.Null, answer.GetProperty("files")[0].GetProperty("version").ValueKind);
	}

	[TestMethod]
	public async Task ProposeChange_WithoutADescription_UsesAGenericTitle()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "alpha" });

		EditorCommandTestHost.ValueOf(await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } }));

		Assert.AreEqual("Review the proposed change", Assert.ContainsSingle(host.Requests).Title);
	}

	[TestMethod]
	public async Task ProposeChange_EachEditFindsItsTextInTheResultOfTheOnesBefore()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "one two" });

		EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync(
				"editor.proposeChange",
				new { edits = new[] { Edit(s_firstPath, "one", "two"), Edit(s_firstPath, "two two", "three") } }
			)
		);

		Assert.AreEqual("three", Assert.ContainsSingle(host.Requests).Documents[0].Text);
	}

	[TestMethod]
	public async Task ProposeChange_SeveralDocuments_ReachTheHostInOneRequestAndAnUnchangedDocumentIsLeftOut()
	{
		var texts = new Dictionary<string, string> { [s_firstPath] = "alpha", [s_secondPath] = "beta" };

		using var host = new ReviewingHost(texts);

		EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync(
				"editor.proposeChange",
				new { edits = new[] { Edit(s_secondPath, "beta", "BETA"), Edit(s_firstPath, "alpha", "alpha") } }
			)
		);

		ProposedDocument document = Assert.ContainsSingle(Assert.ContainsSingle(host.Requests).Documents);

		Assert.IsTrue(TestPaths.IdentityPolicy.Comparer.Equals(s_second, document.DocumentUri));
		Assert.AreEqual("BETA", document.Text);
	}

	[TestMethod]
	public async Task ProposeChange_ADocumentWithCrLfTerminators_TakesTheEditsAsLineFeedsAndKeepsCrLf()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "one\r\ntwo\r\nthree\r\n" });

		EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "one\ntwo", "uno\ndos\ncuatro") } })
		);

		Assert.AreEqual("uno\r\ndos\r\ncuatro\r\nthree\r\n", Assert.ContainsSingle(host.Requests).Documents[0].Text);
	}

	[TestMethod]
	public async Task ProposeChange_ADocumentWithLineFeeds_MatchesAnOldTextThatWasWrittenWithCrLf()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "one\ntwo\n" });

		EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "one\r\ntwo", "one\r\n2") } })
		);

		Assert.AreEqual("one\n2\n", Assert.ContainsSingle(host.Requests).Documents[0].Text);
	}

	[TestMethod]
	public async Task ProposeChange_ADocumentWithMixedTerminators_IsEditedExactly()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "one\r\ntwo\nthree" });

		CommandRunResult refused = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "one\ntwo", "x") } });
		CommandRunResult exact = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "one\r\ntwo", "x") } });

		Assert.AreEqual(CommandRunOutcome.Unavailable, refused.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, exact.Outcome, exact.Message);
		Assert.AreEqual("x\nthree", Assert.ContainsSingle(host.Requests).Documents[0].Text);
	}

	[TestMethod]
	public async Task ProposeChange_ATextThatOccursTwice_IsRefusedBeforeAnyReview()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "abc abc" });

		CommandRunResult result = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "abc", "x") } });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("more than once", result.Message!);
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public async Task ProposeChange_ATextThatIsNotThere_IsRefusedBeforeAnyReview()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "abc" });

		CommandRunResult result = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "xyz", "x") } });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("does not contain the text", result.Message!);
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public async Task ProposeChange_AnEmptyOldText_IsInvalidBecauseItWouldMatchEverywhere()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "abc" });

		CommandRunResult result = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "", "x") } });

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public async Task ProposeChange_NoEdits_IsInvalid()
	{
		using var host = new ReviewingHost([]);

		CommandRunResult result = await host.Host.RunAsync("editor.proposeChange", new { edits = Array.Empty<object>() });

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.Contains("at least one edit", result.Message!);
	}

	[TestMethod]
	public async Task ProposeChange_ABlankPathOrOneOutsideTheWorkspaceFolders_IsInvalid()
	{
		using var host = new ReviewingHost([], options: new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] });

		CommandRunResult blank = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(" ", "a", "b") } });

		CommandRunResult outside = await host.Host.RunAsync(
			"editor.proposeChange",
			new { edits = new[] { Edit(Path.Combine(TestPaths.SecondaryRoot, "x.lua"), "a", "b") } }
		);

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, blank.Outcome);
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, outside.Outcome);
		Assert.Contains("outside the workspace folders", outside.Message!);
		Assert.IsEmpty(host.Requests);
	}

	[TestMethod]
	public async Task ProposeChange_ADocumentTheHostCannotRead_IsUnavailable()
	{
		using var host = new ReviewingHost([]);

		CommandRunResult result = await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "a", "b") } });

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.Contains("cannot be read", result.Message!);
	}

	[TestMethod]
	public async Task ProposeChange_ARelativePath_StartsAtTheFirstWorkspaceFolder()
	{
		string expected = Path.Combine(TestPaths.Root, "Scripts", "first.lua");

		using var host = new ReviewingHost(
			new Dictionary<string, string> { [expected] = "alpha" },
			options: new EditorCommandOptions { WorkspaceRootFolderPaths = [TestPaths.Root] }
		);

		EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(Path.Combine("Scripts", "first.lua"), "alpha", "beta") } })
		);

		Assert.AreEqual("beta", Assert.ContainsSingle(host.Requests).Documents[0].Text);
	}

	[TestMethod]
	public async Task ProposeChange_ProposingTheCurrentText_OpensNoReviewAndAnswersResolved()
	{
		using var host = new ReviewingHost(new Dictionary<string, string> { [s_firstPath] = "alpha" });

		JsonElement answer = EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "alpha", "alpha") } })
		);

		Assert.IsEmpty(host.Requests);
		Assert.IsTrue(answer.GetProperty("resolved").GetBoolean());
		Assert.AreEqual(0, answer.GetProperty("files").GetArrayLength());
		Assert.Contains("nothing to review", answer.GetProperty("message").GetString()!);
	}

	[TestMethod]
	public async Task ProposeChange_HunksLeftUndecided_AreReportedAsPendingAndNotResolved()
	{
		using var host = new ReviewingHost(
			new Dictionary<string, string> { [s_firstPath] = "alpha" },
			request => [new DocumentReviewDecision(DocumentUri: request.Documents[0].DocumentUri, AcceptedCount: 0, RejectedCount: 1, PendingCount: 2)]
		);

		JsonElement answer = EditorCommandTestHost.ValueOf(
			await host.Host.RunAsync("editor.proposeChange", new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } })
		);

		Assert.IsFalse(answer.GetProperty("resolved").GetBoolean());
		Assert.AreEqual(2, answer.GetProperty("files")[0].GetProperty("pending").GetInt32());
		Assert.Contains("2 hunk(s) stayed undecided", answer.GetProperty("message").GetString()!);
	}

	[TestMethod]
	public async Task ProposeChange_TheCallerCancelsWhileThePersonReviews_EndsCanceledAndTheHostSeesTheToken()
	{
		var reviewing = new TaskCompletionSource();

		using var host = new EditorCommandTestHost(
			readText: (_, _) => Task.FromResult<string?>("alpha"),

			reviewChange: async (_, cancellationToken) =>
			{
				reviewing.SetResult();
				await Task.Delay(Timeout.Infinite, cancellationToken);

				return [];
			}
		);

		using var cancellation = new CancellationTokenSource();

		Assert.IsTrue(
			CommandRunRequest.TryParse(
				$"editor.proposeChange {JsonSerializer.Serialize(new { edits = new[] { Edit(s_firstPath, "alpha", "beta") } })}",
				out CommandRunRequest? request,
				out string? error
			),

			error
		);

		Task<CommandRunResult> run = host.Runner.RunAsync(request, cancellation.Token);

		await reviewing.Task;
		await cancellation.CancelAsync();

		Assert.AreEqual(CommandRunOutcome.Canceled, (await run).Outcome);
	}
}
