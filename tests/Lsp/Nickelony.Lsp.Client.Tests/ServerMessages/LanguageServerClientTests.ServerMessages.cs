using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task RegisterCapability_IgnoresDynamicRegistrationAndLogsWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		object? result = rpcTarget.RegisterCapability(
			new CapabilityRegistrationParams([new CapabilityRegistrationPayload("1", "textDocument/rename")])
		);

		Assert.IsNull(result);

		Assert.Contains(
			log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("client/registerCapability", StringComparison.Ordinal)
				&& log.Contains($"generation {scripted.Generation}", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("dynamicRegistration = false", StringComparison.Ordinal)
				&& log.Contains("textDocument/rename", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task UnregisterCapability_IgnoresDynamicUnregistrationAndLogsWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		object? result = rpcTarget.UnregisterCapability(
			new CapabilityUnregistrationParams([new CapabilityUnregistrationPayload("1", "textDocument/rename")])
		);

		Assert.IsNull(result);

		Assert.Contains(
			log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("client/unregisterCapability", StringComparison.Ordinal)
				&& log.Contains($"generation {scripted.Generation}", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("dynamicRegistration = false", StringComparison.Ordinal)
				&& log.Contains("textDocument/rename", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task RegisterCapability_StaleConnectionGeneration_LogsDebugWithoutWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		long staleGeneration = scripted.Generation;

		await scripted.RestartAsync().ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, staleGeneration);

		object? result = rpcTarget.RegisterCapability(
			new CapabilityRegistrationParams([new CapabilityRegistrationPayload("1", "textDocument/rename")])
		);

		Assert.IsNull(result);

		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("client/registerCapability", StringComparison.Ordinal)
				&& log.Contains($"generation {staleGeneration}", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("stale", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.DoesNotContain(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("client/registerCapability", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task RegisterCapability_WhenConnectionGenerationIsUnhealthy_LogsDebugWithoutWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		// The unhealthy transition keeps the generation number but stops accepting server messages, so the
		// generation must read as stale rather than as a live one.
		client.TryMarkConnectionUnhealthy(client.ConnectionGeneration);

		ClientRpcTarget rpcTarget = CreateRpcTarget(client, scripted.Generation);

		object? result = rpcTarget.RegisterCapability(
			new CapabilityRegistrationParams([new CapabilityRegistrationPayload("1", "textDocument/rename")])
		);

		Assert.IsNull(result);

		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("client/registerCapability", StringComparison.Ordinal)
				&& log.Contains($"generation {scripted.Generation}", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.DoesNotContain(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("client/registerCapability", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task CreateWorkDoneProgress_LogsIgnoredServerMessageAtDebugLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);
		object? result = rpcTarget.CreateWorkDoneProgress(JsonSerializer.SerializeToElement(new { token = "task-1" }));

		Assert.IsNull(result);

		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("window/workDoneProgress/create", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task TelemetryEvent_LogsIgnoredServerMessageAtDebugLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		rpcTarget.TelemetryEvent(JsonSerializer.SerializeToElement(new { eventName = "startup" }));

		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("telemetry/event", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task Progress_LogsIgnoredServerMessageAtDebugLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		using JsonDocument report = JsonDocument.Parse("""{ "token": "task-1", "value": { "kind": "report", "message": "working" } }""");

		rpcTarget.Progress(report.RootElement);

		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("$/progress", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task Hello_LogsIgnoredUnsupportedServerMessageAtDebugLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		rpcTarget.Hello(JsonSerializer.SerializeToElement(new { text = "hello" }));

		// The nonstandard startup notification is ignored, so the host must be able to see why in the log
		// without the message ever surfacing a result.
		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("$/hello", StringComparison.Ordinal)
				&& log.Contains("nonstandard startup notifications", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.DoesNotContain(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("$/hello", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task LogMessage_WritesTheServerMessageAtItsSeverityLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		rpcTarget.LogMessage(new WindowMessageParams(MessageType.Error, "server exploded"));

		Assert.Contains(
			log =>
				log.StartsWith("Error|", StringComparison.Ordinal)
				&& log.Contains("[LS window/logMessage]", StringComparison.Ordinal)
				&& log.Contains("server exploded", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task ShowMessage_WithMissingSeverity_LogsAtDebugLevel()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		rpcTarget.ShowMessage(new WindowMessageParams(Type: null, Message: "hello from the server"));

		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("[LS window/showMessage]", StringComparison.Ordinal)
				&& log.Contains("hello from the server", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task RegisterCapability_WithNoRegistrations_ReturnsNullWithoutLogging()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, scripted.Generation);

		// The start logged its own progress, so the call is judged by what it adds.
		IReadOnlyList<string> logsBeforeTheCall = logger.Logs;

		Assert.IsNull(rpcTarget.RegisterCapability(new CapabilityRegistrationParams([])));
		Assert.AreSequenceEqual(logsBeforeTheCall, logger.Logs);
	}

	[TestMethod]
	public async Task UnregisterCapability_StaleConnectionGeneration_LogsDebugWithoutWarning()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(logger: logger.CreateLogger<LanguageServerClient>())
			.ConfigureAwait(false);

		long staleGeneration = scripted.Generation;

		await scripted.RestartAsync().ConfigureAwait(false);

		ClientRpcTarget rpcTarget = CreateRpcTarget(scripted.Client, staleGeneration);

		object? result = rpcTarget.UnregisterCapability(
			new CapabilityUnregistrationParams([new CapabilityUnregistrationPayload("1", "textDocument/rename")])
		);

		Assert.IsNull(result);

		Assert.Contains(
			log =>
				log.StartsWith("Debug|", StringComparison.Ordinal)
				&& log.Contains("client/unregisterCapability", StringComparison.Ordinal)
				&& log.Contains("stale", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.DoesNotContain(
			log => log.StartsWith("Warn|", StringComparison.Ordinal) && log.Contains("client/unregisterCapability", StringComparison.Ordinal),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}
}
