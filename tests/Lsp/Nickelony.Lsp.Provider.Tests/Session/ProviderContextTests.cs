using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed partial class ProviderContextTests
{
	private static string UnnormalizedScriptPath => Path.Combine(TestPaths.Root, "Scripts", "..", "Scripts", "a.test");

	[TestMethod]
	public void Constructor_ExposesTheSharedCollaboratorsItWasGivenAndNoRequestRunner()
	{
		using var client = new FakeLanguageServerClient();
		using var logger = new RecordingLogger();

		var documents = new MirroredDocumentTracker();
		var disposal = new ProviderLifetime();

		LanguageServerFeatureProviderOptions options = TestOptions.CaseInsensitive;

		var context = new ProviderContext(client, documents, disposal, providerDisplayName: "Example", options, logger);

		Assert.AreSame(client, context.Client);
		Assert.AreSame(documents, context.Documents);
		Assert.AreSame(disposal, context.Disposal);
		Assert.AreSame(options, context.Options);
		Assert.AreSame(logger, context.Logger);
		Assert.AreEqual("Example", context.ProviderDisplayName);

		// The request runner is a collaborator of the four features that send requests, not a member of what every collaborator shares.
		Assert.IsNull(
			typeof(ProviderContext).GetProperty("RequestRunner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
		);
	}

	[TestMethod]
	public void AcceptsDocument_WithAFileUri_ReturnsTrueWithoutLogging()
	{
		using var logger = new RecordingLogger();
		ProviderContext context = TestProviderContext.Create(client: null, logger);

		bool usable = context.AcceptsDocument(DocumentUri.FromLocalPath(UnnormalizedScriptPath), "open");

		Assert.IsTrue(usable);
		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1")]
	[DataRow("git:/repo/a.test?ref=main")]
	public void AcceptsDocument_WithAUriWhoseSchemeIsNotServed_ReturnsFalseAndLogsItWithTheOperationAtDebugLevel(string uri)
	{
		using var logger = new RecordingLogger();
		ProviderContext context = TestProviderContext.Create(client: null, logger);

		bool usable = context.AcceptsDocument(TestDocumentUris.Of(uri), "open");

		Assert.IsFalse(usable);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(LogLevel.Debug, entry.Level);
		Assert.Contains("Test open ignored the document", entry.Message);
		Assert.Contains($"'{uri}'", entry.Message);
		Assert.Contains($"scheme '{TestDocumentUris.Of(uri).Scheme}'", entry.Message);
	}

	[TestMethod]
	public void AcceptsDocument_WithAServedSchemeThatIsNoFile_ReturnsTrueWithoutLogging()
	{
		using var logger = new RecordingLogger();
		ProviderContext context = TestProviderContext.Create(client: null, logger, documentSchemes: ["file", "UNTITLED"]);

		Assert.IsTrue(context.AcceptsDocument(TestDocumentUris.NonFile, "open"));
		Assert.IsTrue(context.AcceptsDocument(DocumentUri.FromLocalPath(UnnormalizedScriptPath), "open"));
		Assert.IsEmpty(logger.Entries);

		Assert.IsFalse(context.AcceptsDocument(TestDocumentUris.Of("git:/repo/a.test"), "open"));
	}

	[TestMethod]
	public void ServesScheme_FollowsTheSchemesTheContextWasGiven()
	{
		ProviderContext fileOnly = TestProviderContext.Create(client: null);
		ProviderContext untitledOnly = TestProviderContext.Create(client: null, documentSchemes: ["untitled"]);

		Assert.IsTrue(fileOnly.ServesScheme(DocumentUri.FromLocalPath(UnnormalizedScriptPath)));
		Assert.IsFalse(fileOnly.ServesScheme(TestDocumentUris.NonFile));
		Assert.IsFalse(untitledOnly.ServesScheme(DocumentUri.FromLocalPath(UnnormalizedScriptPath)));
		Assert.IsTrue(untitledOnly.ServesScheme(TestDocumentUris.NonFile));
	}

	[TestMethod]
	public async Task ObserveBackgroundTask_ALoggedFault_IsReportedAsAWarningNamingTheOperation()
	{
		using var logger = new RecordingLogger();
		ProviderContext context = TestProviderContext.Create(client: null, logger);

		context.ObserveBackgroundTask(Task.FromException(new InvalidOperationException("boom")), "refresh");

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(() => logger.HasEntryAtLeast(LogLevel.Warning), TestPolling.DefaultTimeout).ConfigureAwait(false)
		);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("'refresh'", entry.Message);
		Assert.AreEqual("boom", entry.ExceptionMessage);
	}

	[TestMethod]
	public async Task ObserveBackgroundTask_ACanceledTask_LogsNothing()
	{
		using var logger = new RecordingLogger();
		ProviderContext context = TestProviderContext.Create(client: null, logger);

		context.ObserveBackgroundTask(Task.FromCanceled(new CancellationToken(canceled: true)), "refresh");

		await TestPolling
			.UntilAsync(() => context.PendingBackgroundTaskCount == 0, TestPolling.DefaultTimeout, "The observer did not finish.")
			.ConfigureAwait(false);

		Assert.IsEmpty(logger.Entries);
	}

	[TestMethod]
	public async Task PendingBackgroundTaskCount_CountsATaskUntilItCompletesWhateverItsOutcome()
	{
		ProviderContext context = TestProviderContext.Create(client: null);

		var succeeding = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var faulting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var canceling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Assert.AreEqual(0, context.PendingBackgroundTaskCount);

		context.ObserveBackgroundTask(succeeding.Task, "succeeding");
		context.ObserveBackgroundTask(faulting.Task, "faulting");
		context.ObserveBackgroundTask(canceling.Task, "canceling");

		Assert.AreEqual(3, context.PendingBackgroundTaskCount);

		succeeding.SetResult();
		faulting.SetException(new InvalidOperationException("boom"));
		canceling.SetCanceled(TestContext.CancellationToken);

		await TestPolling
			.UntilAsync(() => context.PendingBackgroundTaskCount == 0, TestPolling.DefaultTimeout, "The observers did not finish.")
			.ConfigureAwait(false);
	}
}
