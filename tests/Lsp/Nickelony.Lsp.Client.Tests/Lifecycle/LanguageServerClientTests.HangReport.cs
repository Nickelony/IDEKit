using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

// Covers the hang report on the clock of the client options, so the bound elapses without a wait.
public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task HangReport_ForARequestThatWaitsPastTheBound_IsLoggedOnceTheClockOfTheOptionsPassedIt()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);
		var time = new FakeTimeProvider();

		LanguageServerClientOptions options = LanguageServerClientOptions.Default with
		{
			HangReport = HangReportOptions.Default with { RequestWaitThreshold = TimeSpan.FromSeconds(30) },
			TimeProvider = time,
		};

		ScriptedClient scripted = await ScriptedClient.StartAsync(options, logger: logger.CreateLogger<LanguageServerClient>()).ConfigureAwait(false);

		Task hung = scripted.Client.SendRequestAsync<object?>("example/echo", new { value = "ping" }, CancellationToken.None);

		await TestPolling
			.UntilAsync(
				() => scripted.Server.Recording.GetWrittenText().Contains("example/echo", StringComparison.Ordinal),
				TestPolling.DefaultTimeout,
				"The client should write the request."
			)
			.ConfigureAwait(false);

		time.Advance(TimeSpan.FromSeconds(29));

		Assert.DoesNotContain(static log => log.Contains("has waited", StringComparison.Ordinal), logger.Logs);

		time.Advance(TimeSpan.FromSeconds(1));

		string report = Assert.ContainsSingle(logger.Logs.Where(static log => log.Contains("has waited", StringComparison.Ordinal)));

		Assert.Contains("the request 'example/echo'", report);
		Assert.Contains("has waited 30000 ms", report);

		await scripted.DisposeAsync().ConfigureAwait(false);

		_ = await Assert.ThrowsAsync<Exception>(() => hung).ConfigureAwait(false);
	}
}
