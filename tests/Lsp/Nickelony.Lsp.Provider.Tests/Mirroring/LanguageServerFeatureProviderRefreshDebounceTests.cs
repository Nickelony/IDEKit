using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers when the provider starts the semantic-token request and the diagnostics pull of a document, with a fake clock
/// so no test waits for the debounce delay: a burst of changes starts one request per feature, and every other path
/// of the document keeps its own timing.
/// </summary>
[TestClass]
public sealed class LanguageServerFeatureProviderRefreshDebounceTests
{
	private const string SemanticTokensMethod = "textDocument/semanticTokens/full";
	private const string DiagnosticMethod = "textDocument/diagnostic";
	private const string DidOpenMethod = "textDocument/didOpen";
	private const string DidChangeMethod = "textDocument/didChange";
	private const string DidSaveMethod = "textDocument/didSave";

	private static readonly TimeSpan s_delay = LanguageServerFeatureProviderOptions.Default.RefreshDebounceDelay;
	private static readonly TimeSpan s_waitTimeout = TestPolling.DefaultTimeout;

	private static readonly string s_filePath = TestPaths.Script("test.test");

	[TestMethod]
	public async Task AChangeBurst_UnderTheDefaultDelay_StartsOneRequestPerFeature()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		const int edits = 5;
		var gap = TimeSpan.FromMilliseconds(50);

		for (int edit = 1; edit <= edits; edit++)
		{
			rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), $"local a = {edit}");
			Assert.IsTrue(await rig.WaitForSynchronizedAsync(1 + edit));

			// Each gap is shorter than the delay, so the timer fires inside the burst more than once and must wait out the rest of the delay.
			rig.Time.Advance(gap);
		}

		// The delay never holds back a change notification, and no refresh request left while the burst went on.
		Assert.AreEqual(edits, rig.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(1, rig.TokenRequests);
		Assert.AreEqual(1, rig.DiagnosticRequests);
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		rig.Time.Advance(s_delay + gap);

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await rig.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);

		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task AChangeBurst_RefreshesTheLastTextOfTheBurst()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 2");
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(3));

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => rig.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Count == 1,
				s_waitTimeout
			)
		);

		Assert.AreEqual(0, rig.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Single().Range.Offset);

		rig.Time.Advance(s_delay);
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));

		// The second answer places its token at the offset of the last text. The version fence stores it only when the request carried the
		// snapshot of the last change, so the held refresh did not keep the snapshot of an earlier change of the burst.
		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => rig.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Single().Range.Offset == 6,
				s_waitTimeout
			)
		);
	}

	[TestMethod]
	public async Task OpenDocument_RefreshesWithoutWaitingForTheDelay()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");

		// The clock never advances, so only a refresh that does not wait for the delay can send these requests.
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));
		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task UpdateDocument_ForADocumentTheServerDoesNotHold_OpensItAndRefreshesWithoutWaiting()
	{
		using var rig = new Rig();

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 0");

		Assert.IsTrue(await rig.Client.WaitForMethodCountAsync(DidOpenMethod, 1, s_waitTimeout));
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task ARequestThatCarriesNewerText_RefreshesAfterTheDelay()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		Assert.IsNull(
			await rig.Provider.GetHoverAsync(
				filePath: s_filePath,
				documentText: "local a = 1",
				position: new TextPosition(0, 0),
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual(1, rig.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(1, rig.TokenRequests);

		rig.Time.Advance(s_delay);

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
	}

	[TestMethod]
	public async Task ARestartReplayInsideTheDelay_RefreshesAtOnceAndDropsTheHeldRefresh()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		// A connection loss invalidates the session; the next request restarts it and replays the tracked document.
		rig.Client.RaiseConnectionUnavailable(rig.Client.ConnectionGeneration);

		// The real client re-advertises its capabilities after the re-handshake; the fake applies a static loss snapshot.
		rig.Client.SupportsSemanticTokensFull = true;
		rig.Client.SupportsPullDiagnostics = true;

		// The loss alone keeps the refresh held, so it is the replay that covers it.
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		Assert.IsNull(
			await rig.Provider.GetHoverAsync(
				filePath: s_filePath,
				documentText: "local a = 1",
				position: new TextPosition(0, 0),
				cancellationToken: CancellationToken.None
			)
		);

		Assert.IsTrue(await rig.Client.WaitForMethodCountAsync(DidOpenMethod, 2, s_waitTimeout));

		// The replay reaches the new server as an open, so its refresh does not wait, and it covers the refresh that was held.
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);

		rig.Time.Advance(s_delay * 4);

		await rig.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ACloseInsideTheDelay_DropsTheHeldRefresh()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		rig.Provider.CloseDocument(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await rig.Client.WaitForMethodCountAsync("textDocument/didClose", 1, s_waitTimeout));

		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);

		rig.Time.Advance(s_delay * 4);

		await rig.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
	}

	[TestMethod]
	public async Task ARenameInsideTheDelay_RefreshesTheRenamedDocumentAtOnceAndDropsTheHeldRefresh()
	{
		using var rig = new Rig();
		string renamedPath = TestPaths.Script("renamed.test");

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		rig.Provider.RenameDocument(TestDocumentUris.Of(s_filePath), TestDocumentUris.Of(renamedPath), "local b = 2");

		// The renamed document reaches the server as an open, so its refresh does not wait for the delay.
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(3));
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);

		rig.Time.Advance(s_delay * 4);

		await rig.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task AServerRefreshRequestInsideTheDelay_RefreshesAtOnceAndKeepsTheHeldRefresh()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));

		// The server asked for the refresh, so neither request waits for the delay.
		rig.Client.RaiseSemanticTokensRefreshRequested();
		rig.Client.RaiseDiagnosticRefreshRequested();

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));

		// The refresh that the burst owes stays held, because the server's request ran before the burst's last change may have settled.
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		rig.Time.Advance(s_delay);

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 3, diagnostics: 3));
		await rig.AssertNoFurtherRequestsAsync(tokens: 3, diagnostics: 3);
	}

	[TestMethod]
	public async Task AnUpdateThatSendsNothing_InsideTheDelay_KeepsTheHeldRefresh()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));

		// The server already holds this text, as after a save of the text that the host already synchronized: nothing is sent and nothing is signaled.
		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		await rig.Provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(1, rig.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(2, rig.Host.SynchronizedDocumentVersions.Count);
		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);

		rig.Time.Advance(s_delay);

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await rig.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ASave_InsideTheDelay_KeepsTheHeldRefreshAndItsDeadline()
	{
		using var rig = new Rig();
		rig.Client.SupportsDidSave = true;

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));

		rig.Provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await rig.Client.WaitForMethodCountAsync(DidSaveMethod, 1, s_waitTimeout));

		// The save changes no text, so it neither starts the refresh the change owes nor moves its deadline.
		await rig.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);

		Assert.AreEqual(1, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(2, rig.Host.SynchronizedDocumentVersions.Count);

		rig.Time.Advance(s_delay);

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await rig.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ASave_WithNoChangeHeld_StartsNoRequest()
	{
		using var rig = new Rig();
		rig.Client.SupportsDidSave = true;

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await rig.Client.WaitForMethodCountAsync(DidSaveMethod, 1, s_waitTimeout));

		rig.Time.Advance(s_delay * 4);

		await rig.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
	}

	[TestMethod]
	public async Task DisposeInsideTheDelay_LeavesNoTimerAndStartsNoRequest()
	{
		using var rig = new Rig();

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await rig.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, rig.Time.ArmedTimerCount);

		rig.Provider.Dispose();

		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);

		rig.Time.Advance(s_delay * 4);

		await rig.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
	}

	[TestMethod]
	public async Task ADelayOfZero_RefreshesEveryChangeAtOnce()
	{
		using var rig = new Rig(LanguageServerFeatureProviderOptions.Default with { RefreshDebounceDelay = TimeSpan.Zero });

		rig.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		rig.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await rig.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, rig.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, rig.Time.ArmedTimerCount);
	}

	/// <summary>A provider over a pull-capable fake server, whose debounce timers a fake clock drives.</summary>
	private sealed class Rig : IDisposable
	{
		internal Rig(LanguageServerFeatureProviderOptions? options = null)
		{
			Client = new FakeLanguageServerClient
			{
				IsReady = false,
				SupportsSemanticTokensFull = true,
				SemanticTokenTypes = ["keyword"],
				SupportsPullDiagnostics = true,
				SupportsHover = true,

				SendRequestHandler = (method, _, _) =>
					Task.FromResult<object?>(
						method switch
						{
							// The first answer puts its token at the start of the text and every later answer at offset 6, so a test tells them apart.
							SemanticTokensMethod => new SemanticTokensResponse([0, Interlocked.Increment(ref _tokenResponses) == 1 ? 0 : 6, 5, 0, 0]),

							DiagnosticMethod => new DocumentDiagnosticReportPayload(
								DocumentDiagnosticReportPayload.FullKind,
								ResultId: null,
								Items: []
							),

							_ => null,
						}
					),
			};

			// The workspace root does not exist, and a real watcher would arm the missing-root retry on the fake clock that this rig counts timers on.
			var watchers = new RecordingFileWatcherFactory();

			Host = new LanguageServerFeatureProviderTestHost(
				workspaceRootFolderPaths: [TestPaths.Root],
				Client,
				options: options ?? LanguageServerFeatureProviderOptions.Default,
				workspaceFileWatcherFactory: watchers.Factory,
				timeProvider: Time
			);
		}

		private int _tokenResponses;

		internal FakeLanguageServerClient Client { get; }

		internal FakeTimeProvider Time { get; } = new();

		internal LanguageServerFeatureProviderTestHost Host { get; }

		internal LanguageServerFeatureProvider Provider => Host.Provider;

		internal int TokenRequests => Client.GetSentMethodCount(SemanticTokensMethod);

		internal int DiagnosticRequests => Client.GetSentMethodCount(DiagnosticMethod);

		internal Task<bool> WaitForRequestsAsync(int tokens, int diagnostics) =>
			TestPolling.ForConditionAsync(() => TokenRequests >= tokens && DiagnosticRequests >= diagnostics, s_waitTimeout);

		internal Task<bool> WaitForSynchronizedAsync(int count) =>
			TestPolling.ForConditionAsync(() => Host.SynchronizedDocumentVersions.Count >= count, s_waitTimeout);

		/// <summary>
		/// Waits until the background tasks of the provider settle, then asserts that no request
		/// beyond the counts started.
		/// </summary>
		internal async Task AssertNoFurtherRequestsAsync(int tokens, int diagnostics)
		{
			await Provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

			Assert.AreEqual(tokens, TokenRequests);
			Assert.AreEqual(diagnostics, DiagnosticRequests);
		}

		public void Dispose() => Host.Dispose();
	}
}
