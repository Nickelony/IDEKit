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
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		const int edits = 5;
		var gap = TimeSpan.FromMilliseconds(50);

		for (int edit = 1; edit <= edits; edit++)
		{
			host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), $"local a = {edit}");
			Assert.IsTrue(await host.WaitForSynchronizedAsync(1 + edit));

			// Each gap is shorter than the delay, so the timer fires inside the burst more than once and must wait out the rest of the delay.
			host.Time.Advance(gap);
		}

		// The delay never holds back a change notification, and no refresh request left while the burst went on.
		Assert.AreEqual(edits, host.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(1, host.TokenRequests);
		Assert.AreEqual(1, host.DiagnosticRequests);
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		host.Time.Advance(s_delay + gap);

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await host.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);

		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task AChangeBurst_RefreshesTheLastTextOfTheBurst()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 2");
		Assert.IsTrue(await host.WaitForSynchronizedAsync(3));

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => host.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Count == 1,
				s_waitTimeout
			)
		);

		Assert.AreEqual(0, host.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Single().Range.Offset);

		host.Time.Advance(s_delay);
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));

		// The second answer places its token at the offset of the last text. The version fence stores it only when the request carried the
		// snapshot of the last change, so the held refresh did not keep the snapshot of an earlier change of the burst.
		Assert.IsTrue(
			await TestPolling.ForConditionAsync(
				() => host.Provider.GetSemanticTokens(TestDocumentUris.Of(s_filePath)).Tokens.Single().Range.Offset == 6,
				s_waitTimeout
			)
		);
	}

	[TestMethod]
	public async Task OpenDocument_RefreshesWithoutWaitingForTheDelay()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");

		// The clock never advances, so only a refresh that does not wait for the delay can send these requests.
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));
		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task UpdateDocument_ForADocumentTheServerDoesNotHold_OpensItAndRefreshesWithoutWaiting()
	{
		using var host = new TestHost();

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 0");

		Assert.IsTrue(await host.Client.WaitForMethodCountAsync(DidOpenMethod, 1, s_waitTimeout));
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task ARequestThatCarriesNewerText_RefreshesAfterTheDelay()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		Assert.IsNull(
			await host.Provider.GetHoverAsync(
				filePath: s_filePath,
				documentText: "local a = 1",
				position: new TextPosition(0, 0),
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual(1, host.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(1, host.TokenRequests);

		host.Time.Advance(s_delay);

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
	}

	[TestMethod]
	public async Task ARestartReplayInsideTheDelay_RefreshesAtOnceAndDropsTheHeldRefresh()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		// A connection loss invalidates the session; the next request restarts it and replays the tracked document.
		host.Client.RaiseConnectionUnavailable(host.Client.ConnectionGeneration);

		// The real client re-advertises its capabilities after the re-handshake; the fake applies a static loss snapshot.
		host.Client.SupportsSemanticTokensFull = true;
		host.Client.SupportsPullDiagnostics = true;

		// The loss alone keeps the refresh held, so it is the replay that covers it.
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		Assert.IsNull(
			await host.Provider.GetHoverAsync(
				filePath: s_filePath,
				documentText: "local a = 1",
				position: new TextPosition(0, 0),
				cancellationToken: CancellationToken.None
			)
		);

		Assert.IsTrue(await host.Client.WaitForMethodCountAsync(DidOpenMethod, 2, s_waitTimeout));

		// The replay reaches the new server as an open, so its refresh does not wait, and it covers the refresh that was held.
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 4);

		await host.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ACloseInsideTheDelay_DropsTheHeldRefresh()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		host.Provider.CloseDocument(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await host.Client.WaitForMethodCountAsync("textDocument/didClose", 1, s_waitTimeout));

		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 4);

		await host.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
	}

	[TestMethod]
	public async Task ARenameInsideTheDelay_RefreshesTheRenamedDocumentAtOnceAndDropsTheHeldRefresh()
	{
		using var host = new TestHost();
		string renamedPath = TestPaths.Script("renamed.test");

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		host.Provider.RenameDocument(TestDocumentUris.Of(s_filePath), TestDocumentUris.Of(renamedPath), "local b = 2");

		// The renamed document reaches the server as an open, so its refresh does not wait for the delay.
		Assert.IsTrue(await host.WaitForSynchronizedAsync(3));
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 4);

		await host.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task AServerRefreshRequestInsideTheDelay_RefreshesAtOnceAndKeepsTheHeldRefresh()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));

		// The server asked for the refresh, so neither request waits for the delay.
		host.Client.RaiseSemanticTokensRefreshRequested();
		host.Client.RaiseDiagnosticRefreshRequested();

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));

		// The refresh that the burst owes stays held, because the server's request ran before the burst's last change may have settled.
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		host.Time.Advance(s_delay);

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 3, diagnostics: 3));
		await host.AssertNoFurtherRequestsAsync(tokens: 3, diagnostics: 3);
	}

	[TestMethod]
	public async Task AnUpdateThatSendsNothing_InsideTheDelay_KeepsTheHeldRefresh()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));

		// The server already holds this text, as after a save of the text that the host already synchronized: nothing is sent and nothing is signaled.
		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		await host.Provider.WaitForBackgroundTasksAsync().ConfigureAwait(false);

		Assert.AreEqual(1, host.Client.GetSentMethodCount(DidChangeMethod));
		Assert.AreEqual(2, host.ProviderHost.SynchronizedDocumentVersions.Count);
		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);

		host.Time.Advance(s_delay);

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await host.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ASave_InsideTheDelay_KeepsTheHeldRefreshAndItsDeadline()
	{
		using var host = new TestHost();
		host.Client.SupportsDidSave = true;

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");
		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));

		host.Provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await host.Client.WaitForMethodCountAsync(DidSaveMethod, 1, s_waitTimeout));

		// The save changes no text, so it neither starts the refresh the change owes nor moves its deadline.
		await host.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);

		Assert.AreEqual(1, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(2, host.ProviderHost.SynchronizedDocumentVersions.Count);

		host.Time.Advance(s_delay);

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		await host.AssertNoFurtherRequestsAsync(tokens: 2, diagnostics: 2);
	}

	[TestMethod]
	public async Task ASave_WithNoChangeHeld_StartsNoRequest()
	{
		using var host = new TestHost();
		host.Client.SupportsDidSave = true;

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.MarkDocumentSaved(TestDocumentUris.Of(s_filePath));
		Assert.IsTrue(await host.Client.WaitForMethodCountAsync(DidSaveMethod, 1, s_waitTimeout));

		host.Time.Advance(s_delay * 4);

		await host.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
	}

	[TestMethod]
	public async Task DisposeInsideTheDelay_LeavesNoTimerAndStartsNoRequest()
	{
		using var host = new TestHost();

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await host.WaitForSynchronizedAsync(2));
		Assert.AreEqual(1, host.Time.ArmedTimerCount);

		host.Provider.Dispose();

		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);

		host.Time.Advance(s_delay * 4);

		await host.AssertNoFurtherRequestsAsync(tokens: 1, diagnostics: 1);
	}

	[TestMethod]
	public async Task ADelayOfZero_RefreshesEveryChangeAtOnce()
	{
		using var host = new TestHost(LanguageServerFeatureProviderOptions.Default with { RefreshDebounceDelay = TimeSpan.Zero });

		host.Provider.OpenDocument(TestDocumentUris.Of(s_filePath), "local a = 0");
		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 1, diagnostics: 1));

		host.Provider.UpdateDocument(TestDocumentUris.Of(s_filePath), "local a = 1");

		Assert.IsTrue(await host.WaitForRequestsAsync(tokens: 2, diagnostics: 2));
		Assert.AreEqual(0, host.Provider.Composition.Refreshes.HeldCount);
		Assert.AreEqual(0, host.Time.ArmedTimerCount);
	}

	/// <summary>A provider over a pull-capable fake server, whose debounce timers a fake clock drives.</summary>
	private sealed class TestHost : IDisposable
	{
		internal TestHost(LanguageServerFeatureProviderOptions? options = null)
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

			// The workspace root does not exist, and a real watcher would arm the missing-root retry on the fake clock that this host counts timers on.
			var watchers = new RecordingFileWatcherFactory();

			ProviderHost = new LanguageServerFeatureProviderTestHost(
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

		internal LanguageServerFeatureProviderTestHost ProviderHost { get; }

		internal LanguageServerFeatureProvider Provider => ProviderHost.Provider;

		internal int TokenRequests => Client.GetSentMethodCount(SemanticTokensMethod);

		internal int DiagnosticRequests => Client.GetSentMethodCount(DiagnosticMethod);

		internal Task<bool> WaitForRequestsAsync(int tokens, int diagnostics) =>
			TestPolling.ForConditionAsync(() => TokenRequests >= tokens && DiagnosticRequests >= diagnostics, s_waitTimeout);

		internal Task<bool> WaitForSynchronizedAsync(int count) =>
			TestPolling.ForConditionAsync(() => ProviderHost.SynchronizedDocumentVersions.Count >= count, s_waitTimeout);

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

		public void Dispose() => ProviderHost.Dispose();
	}
}
