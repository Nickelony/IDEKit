using System.Buffers;
using System.Text;
using Microsoft.Extensions.Logging;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class WireTrafficTrackerTests
{
	private static readonly TimeSpan s_shortBound = TimeSpan.FromMilliseconds(150);

	private static void Sent(WireTrafficTracker tracker, JsonRpcMessage message, SystemTextJsonFormatter formatter)
	{
		var encoded = new ArrayBufferWriter<byte>();
		formatter.Serialize(encoded, message);

		tracker.RecordSent(
			message,
			head: new ReadOnlySequence<byte>(encoded.WrittenMemory),
			totalBytes: encoded.WrittenCount,
			encoding: Encoding.UTF8
		);
	}

	private static void Received(WireTrafficTracker tracker, JsonRpcMessage message, SystemTextJsonFormatter formatter)
	{
		var encoded = new ArrayBufferWriter<byte>();
		formatter.Serialize(encoded, message);

		tracker.RecordReceived(message, new ReadOnlySequence<byte>(encoded.WrittenMemory), Encoding.UTF8);
	}

	private static JsonRpcRequest Request(string method, int id) => new() { Method = method, RequestId = new RequestId(id) };

	private static JsonRpcRequest Notification(string method) => new() { Method = method };

	private static JsonRpcResult Response(int id) => new() { RequestId = new RequestId(id), Result = "done" };

	private static WireTrafficTracker CreateTracker(RecordingLogger logger, HangReportOptions? options = null, int? maxLoggedTextCharacters = null)
	{
		return new(
			options: options ?? HangReportOptions.Default with { RequestWaitThreshold = s_shortBound },
			maxLoggedTextCharacters,
			connectionGeneration: 7,
			timeProvider: TimeProvider.System,
			logger: logger.CreateLogger<WireTrafficTrackerTests>()
		);
	}

	private static Task WaitForReportsAsync(RecordingLogger logger, int count) =>
		TestPolling.UntilAsync(() => ReportsOf(logger).Count >= count, TestPolling.DefaultTimeout, $"The tracker should log {count} report(s).");

	private static List<string> ReportsOf(RecordingLogger logger)
	{
		return
		[
			.. logger.Logs.Where(static log =>
				log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("has waited", StringComparison.Ordinal)
			),
		];
	}

	[TestMethod]
	public async Task ARequestThatWaitsPastTheBound_LogsOneReportWithTheWaitingRequestAndTheLastMessages()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Notification("textDocument/didOpen"), formatter);
		Sent(tracker, Request("textDocument/hover", 12), formatter);

		Received(tracker, Notification("window/logMessage"), formatter);

		await WaitForReportsAsync(logger, 1);

		string report = ReportsOf(logger).Single();

		Assert.Contains("generation 7", report);
		Assert.Contains("the request 'textDocument/hover' (id 12)", report);
		Assert.Contains("textDocument/didOpen", report);
		Assert.Contains("window/logMessage", report);
		Assert.Contains("Last messages sent, oldest first:", report);
		Assert.Contains("Last messages received, oldest first:", report);
	}

	[TestMethod]
	public async Task ARequestThatTheServerAnswersInTime_LogsNoReport()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Request("textDocument/hover", 1), formatter);
		Received(tracker, Response(1), formatter);

		await Task.Delay(s_shortBound * 4, TestContext.CancellationToken);

		Assert.IsEmpty(ReportsOf(logger));
	}

	[TestMethod]
	public async Task AWorkspaceDiagnosticRequestThatTheServerHoldsOpen_IsNeverReportedAsHung()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		Sent(tracker, Request("workspace/diagnostic", 9), new SystemTextJsonFormatter());

		await Task.Delay(s_shortBound * 4, TestContext.CancellationToken);
		tracker.ReportWaitingRequests("the session was marked unresponsive");

		Assert.IsEmpty(ReportsOf(logger));
	}

	[TestMethod]
	public async Task AWorkspaceDiagnosticRequest_DoesNotAppearInTheReportOfAnotherRequest()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Request("workspace/diagnostic", 9), formatter);
		Sent(tracker, Request("textDocument/hover", 10), formatter);

		await WaitForReportsAsync(logger, 1);

		string report = ReportsOf(logger).Single();

		Assert.Contains("the request 'textDocument/hover' (id 10)", report);
		Assert.DoesNotContain("  - workspace/diagnostic, id 9,", report);
	}

	[TestMethod]
	public async Task AStalledServer_ProducesOneReportAndNotOnePerRequest()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Request("textDocument/hover", 1), formatter);
		await WaitForReportsAsync(logger, 1);

		Sent(tracker, Request("textDocument/definition", 2), formatter);
		await Task.Delay(s_shortBound * 4, TestContext.CancellationToken);

		Assert.HasCount(1, ReportsOf(logger));
	}

	[TestMethod]
	public async Task TheReport_KeepsOnlyTheConfiguredNumberOfMessagesPerDirection()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		using WireTrafficTracker tracker = CreateTracker(
			logger,

			HangReportOptions.Default with
			{
				MaxRecentMessagesPerDirection = 2,
				RequestWaitThreshold = s_shortBound,
			}
		);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Notification("first/sent"), formatter);
		Sent(tracker, Notification("second/sent"), formatter);
		Sent(tracker, Request("third/request", 3), formatter);

		await WaitForReportsAsync(logger, 1);

		string report = ReportsOf(logger).Single();

		Assert.DoesNotContain("first/sent", report);
		Assert.Contains("second/sent", report);
		Assert.Contains("third/request", report);
	}

	[TestMethod]
	public async Task AMessagePastTheCut_IsCutAndSaysSo()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		using WireTrafficTracker tracker = CreateTracker(
			logger,

			HangReportOptions.Default with
			{
				MaxMessageCharacters = 40,
				RequestWaitThreshold = s_shortBound,
			}
		);

		Sent(tracker, Request("textDocument/hover", 1), new SystemTextJsonFormatter());

		await WaitForReportsAsync(logger, 1);

		Assert.Contains("[cut:", ReportsOf(logger).Single());
	}

	[TestMethod]
	public async Task TheLoggedTextBound_CutsAMessageBelowTheReportCut()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		using WireTrafficTracker tracker = CreateTracker(
			logger,

			HangReportOptions.Default with
			{
				RequestWaitThreshold = s_shortBound,
			},

			maxLoggedTextCharacters: 20
		);

		Sent(tracker, Request("textDocument/hover", 1), new SystemTextJsonFormatter());

		await WaitForReportsAsync(logger, 1);

		Assert.Contains("[cut:", ReportsOf(logger).Single());
	}

	[TestMethod]
	public async Task ARequestThatStallsBehindAnAnsweringServer_IsReportedAfterTheFirstReport()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Request("textDocument/hover", 1), formatter);
		await WaitForReportsAsync(logger, 1);

		// The server answers other requests, so request 1 does not hide the stall of the next one.
		Sent(tracker, Request("textDocument/definition", 2), formatter);
		Sent(tracker, Request("textDocument/references", 3), formatter);

		Received(tracker, Response(3), formatter);

		await WaitForReportsAsync(logger, 2);

		string second = ReportsOf(logger)[1];

		Assert.Contains("the request 'textDocument/definition' (id 2)", second);
		Assert.HasCount(2, ReportsOf(logger));
	}

	[TestMethod]
	public void ARequestThatWaitedPastTheBoundAndWasAnswered_DoesNotHideTheNextStall()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		var clock = new FakeTimeProvider();

		using var tracker = new WireTrafficTracker(
			options: HangReportOptions.Default with
			{
				RequestWaitThreshold = s_shortBound,
			},

			maxLoggedTextCharacters: null,
			connectionGeneration: 7,
			timeProvider: clock,
			logger: logger.CreateLogger<WireTrafficTrackerTests>()
		);

		var formatter = new SystemTextJsonFormatter();

		// A server process that starts slowly answers the initialize request after the bound, so that request is a stall of its own.
		Sent(tracker, Request("initialize", 1), formatter);
		clock.Advance(s_shortBound);

		Assert.HasCount(1, ReportsOf(logger));
		Assert.Contains("the request 'initialize' (id 1)", ReportsOf(logger)[0]);

		Received(tracker, Response(1), formatter);

		// The server answered since the report, so the request that stalls next is a second stall and gets its own entry.
		Sent(tracker, Request("example/echo", 2), formatter);
		clock.Advance(s_shortBound);

		Assert.HasCount(2, ReportsOf(logger));
		Assert.Contains("the request 'example/echo' (id 2)", ReportsOf(logger)[1]);
	}

	[TestMethod]
	public void TheTracker_KeepsABoundedNumberOfWaitingRequests_DroppingTheOldest()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger, HangReportOptions.Default);

		var formatter = new SystemTextJsonFormatter();

		for (int id = 1; id <= 1100; id++)
			Sent(tracker, Request("textDocument/hover", id), formatter);

		tracker.ReportWaitingRequests("the session was marked unresponsive");

		string report = ReportsOf(logger).Single();

		Assert.DoesNotContain("(id 1)", report);
		Assert.Contains("(id 77)", report);
	}

	[TestMethod]
	public void ReportWaitingRequests_ForARequestInsideTheBound_LogsAReportThatNamesTheReason()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger, HangReportOptions.Default);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Notification("textDocument/didOpen"), formatter);
		Sent(tracker, Request("textDocument/hover", 12), formatter);

		tracker.ReportWaitingRequests("the session was marked unresponsive");

		string report = ReportsOf(logger).Single();

		Assert.Contains("the request 'textDocument/hover' (id 12)", report);
		Assert.Contains("the session was marked unresponsive", report);
		Assert.Contains("textDocument/didOpen", report);
	}

	[TestMethod]
	public void ReportWaitingRequests_WithoutAWaitingRequest_LogsNothing()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger, HangReportOptions.Default);

		var formatter = new SystemTextJsonFormatter();

		Sent(tracker, Request("textDocument/hover", 1), formatter);
		Received(tracker, Response(1), formatter);

		tracker.ReportWaitingRequests("the session was marked unresponsive");

		Assert.IsEmpty(ReportsOf(logger));
	}

	[TestMethod]
	public void ReportWaitingRequests_ForTheRequestThatWasReportedAlready_LogsNothingMore()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger, HangReportOptions.Default);

		Sent(tracker, Request("textDocument/hover", 12), new SystemTextJsonFormatter());

		tracker.ReportWaitingRequests("the session was marked unresponsive");
		tracker.ReportWaitingRequests("the session is torn down");

		Assert.HasCount(1, ReportsOf(logger));
	}

	[TestMethod]
	public async Task ADisposedTracker_LogsNothing()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		WireTrafficTracker tracker = CreateTracker(logger);

		Sent(tracker, Request("textDocument/hover", 1), new SystemTextJsonFormatter());
		tracker.Dispose();

		await Task.Delay(s_shortBound * 4, TestContext.CancellationToken);

		Assert.IsEmpty(ReportsOf(logger));
	}

	[TestMethod]
	public async Task ARequestOfTheServer_AppearsInTheReportUntilTheClientAnswers()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new SystemTextJsonFormatter();

		Received(tracker, Request("workspace/configuration", 40), formatter);
		Received(tracker, Request("window/showMessageRequest", 41), formatter);

		Sent(tracker, Response(41), formatter);
		Sent(tracker, Request("textDocument/hover", 1), formatter);

		await WaitForReportsAsync(logger, 1);

		string report = ReportsOf(logger).Single();

		Assert.Contains("  - workspace/configuration, id 40,", report);
		Assert.DoesNotContain("  - window/showMessageRequest, id 41,", report);
	}

	[TestMethod]
	public async Task TheFormatterOfASession_FeedsTheTrackerWithWhatItEncodesAndDecodes()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		using WireTrafficTracker tracker = CreateTracker(logger);

		var formatter = new TolerantSystemTextJsonFormatter
		{
			JsonSerializerOptions = LspSerialization.ForMessages(logger.CreateLogger<WireTrafficTrackerTests>()),
			WireTraffic = tracker,
		};

		var written = new ArrayBufferWriter<byte>();
		((IJsonRpcMessageFormatter)formatter).Serialize(written, Request("textDocument/hover", 5));

		// The caller's writer receives the same bytes that the tracker saw.
		Assert.Contains("textDocument/hover", Encoding.UTF8.GetString(written.WrittenSpan));

		byte[] incoming = Encoding.UTF8.GetBytes(
			"""{"jsonrpc":"2.0","method":"window/logMessage","params":{"type":4,"message":"from the server"}}"""
		);

		_ = ((IJsonRpcMessageFormatter)formatter).Deserialize(new ReadOnlySequence<byte>(incoming));

		await WaitForReportsAsync(logger, 1);

		string report = ReportsOf(logger).Single();

		Assert.Contains("the request 'textDocument/hover' (id 5)", report);
		Assert.Contains("from the server", report);
	}

	public TestContext TestContext { get; set; } = null!;
}
