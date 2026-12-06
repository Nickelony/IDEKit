using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers how the RPC target answers <c>client/registerCapability</c> and <c>client/unregisterCapability</c>
/// for a client that honors them.
/// </summary>
[TestClass]
public sealed class ClientRpcTargetRegistrationTests
{
	private const long Generation = 3;

	private static readonly InitializeResponse s_server = WireJsonTestHelpers.Deserialize<InitializeResponse>(
		"""{ "capabilities": { "textDocumentSync": 2 } }"""
	);

	private sealed class TestHost : IDisposable
	{
		private bool _gateOpen = true;

		internal TestHost(bool honorDynamicRegistration = true)
		{
			Logger = new RecordingLogger(LogLevel.Debug);

			Host = new ClientCollaboratorTestHost(
				Logger,
				canAcceptServerMessagesForGeneration: generation => _gateOpen && generation == Generation,

				options: LanguageServerClientOptions.Default with
				{
					HonorDynamicRegistration = honorDynamicRegistration,
				}
			);

			Host.State.SetActiveSession(ConnectionSessionTestHelpers.CreateSessionWithoutJsonRpc(Generation, process: null));
			Host.State.CaptureServerCapabilitiesForGeneration(Generation, s_server);
			Host.State.MarkCapabilityReadyForGeneration(Generation);

			Target = new ClientRpcTarget(
				context: Host.Context,
				serverMessageRouter: Host.Router,
				settingsSnapshotCache: Host.SettingsCache,
				messageOptions: LspSerialization.ForMessages(Logger),
				connectionGeneration: Generation
			);
		}

		internal RecordingLogger Logger { get; }

		internal ClientCollaboratorTestHost Host { get; }

		internal ClientRpcTarget Target { get; }

		internal NegotiatedServerCapabilities Capabilities => Host.State.Capabilities;

		internal void CloseGate() => _gateOpen = false;

		public void Dispose()
		{
			Host.Router.CompleteSignalChannels();
			Host.Subscribers.Complete();
			Task.WhenAll(Host.Router.DiagnosticsCoalescerTask, Host.Router.ServerMessageDispatcherTask).Wait(TestPolling.DefaultTimeout);
			Logger.Dispose();
		}
	}

	private static CapabilityRegistrationPayload Registration(string? id, string? method, string? optionsJson = null) =>
		new(id, method) { RegisterOptions = optionsJson is null ? null : JsonDocument.Parse(optionsJson).RootElement.Clone() };

	[TestMethod]
	public void RegisterCapability_WhenHonoringRegistration_MergesTheCapabilityAndAnswersNull()
	{
		using var fixture = new TestHost();

		object? result = fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));

		Assert.IsNull(result);
		Assert.IsTrue(fixture.Capabilities.SupportsHover);
		Assert.DoesNotContain(static log => log.StartsWith("Warn|", StringComparison.Ordinal), fixture.Logger.Logs);
	}

	[TestMethod]
	public void RegisterCapability_WhenNotHonoringRegistration_ChangesNothingAndLogsOnlyAtDebug()
	{
		using var fixture = new TestHost(honorDynamicRegistration: false);

		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));

		Assert.IsFalse(fixture.Capabilities.SupportsHover);
		Assert.DoesNotContain(static log => log.StartsWith("Warn|", StringComparison.Ordinal), fixture.Logger.Logs);
		Assert.Contains(static log => log.StartsWith("Debug|", StringComparison.Ordinal), fixture.Logger.Logs);
	}

	[TestMethod]
	public void RegisterCapability_ForAnUnhonoredMethodOrWithoutAnIdentifier_IsLoggedAndSkippedWhileTheRestApplies()
	{
		using var fixture = new TestHost();

		fixture.Target.RegisterCapability(
			new CapabilityRegistrationParams([
				Registration("1", "textDocument/moniker"),
				Registration(id: null, "textDocument/hover"),
				Registration("3", "textDocument/definition"),
			])
		);

		Assert.IsFalse(fixture.Capabilities.SupportsHover);
		Assert.IsTrue(fixture.Capabilities.SupportsDefinition);

		Assert.Contains(
			static log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("textDocument/moniker", StringComparison.Ordinal),
			fixture.Logger.Logs
		);
	}

	[TestMethod]
	public void RegisterCapability_WhenTheGateIsClosed_ChangesNothing()
	{
		using var fixture = new TestHost();
		fixture.CloseGate();

		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));

		Assert.IsFalse(fixture.Capabilities.SupportsHover);
	}

	[TestMethod]
	public void UnregisterCapability_RemovesTheRegistrationByItsIdentifier()
	{
		using var fixture = new TestHost();
		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));

		object? result = fixture.Target.UnregisterCapability(
			new CapabilityUnregistrationParams([new CapabilityUnregistrationPayload("1", "textDocument/hover")])
		);

		Assert.IsNull(result);
		Assert.IsFalse(fixture.Capabilities.SupportsHover);
	}

	[TestMethod]
	public void UnregisterCapability_ForAnIdentifierNothingRegistered_AnswersNullWithoutFailing()
	{
		using var fixture = new TestHost();

		object? result = fixture.Target.UnregisterCapability(
			new CapabilityUnregistrationParams([
				new CapabilityUnregistrationPayload("missing", "textDocument/hover"),
				new CapabilityUnregistrationPayload(null, null),
			])
		);

		Assert.IsNull(result);
	}

	[TestMethod]
	public async Task RegisterCapability_OfAPullDiagnosticSource_AsksTheHostToPullAgain()
	{
		using var fixture = new TestHost();
		var refreshed = new TaskCompletionSource();

		fixture.Host.Subscribers.AddServerRefreshSubscriber(
			(_, args) =>
			{
				if (args.Kind == ServerRefreshKind.Diagnostics)
					refreshed.TrySetResult();
			}
		);

		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		fixture.Target.RegisterCapability(
			new CapabilityRegistrationParams([Registration("1", "textDocument/diagnostic", """{ "identifier": "project" }""")])
		);

		await refreshed.Task.WaitAsync(TestPolling.DefaultTimeout);

		Assert.AreSequenceEqual(["project"], [.. fixture.Capabilities.PullDiagnosticIdentifiers]);
	}

	[TestMethod]
	public async Task RegisterCapability_AndUnregisterCapability_TellTheHostThatTheCapabilitiesChanged()
	{
		using var fixture = new TestHost();
		var changes = new System.Collections.Concurrent.ConcurrentQueue<int>();

		fixture.Host.Subscribers.AddNegotiatedCapabilitiesChangedSubscriber((_, _) => changes.Enqueue(fixture.Capabilities.FileWatchers.Count));
		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		fixture.Target.RegisterCapability(
			new CapabilityRegistrationParams([
				Registration("w", "workspace/didChangeWatchedFiles", """{ "watchers": [{ "globPattern": "**/*.cfg" }] }"""),
			])
		);

		await TestPolling.UntilAsync(() => changes.Count == 1 && fixture.Host.Router.IsDrained, TestPolling.DefaultTimeout);

		fixture.Target.UnregisterCapability(
			new CapabilityUnregistrationParams([new CapabilityUnregistrationPayload("w", "workspace/didChangeWatchedFiles")])
		);

		await TestPolling.UntilAsync(() => changes.Count == 2 && fixture.Host.Router.IsDrained, TestPolling.DefaultTimeout);

		Assert.AreSequenceEqual([1, 0], [.. changes]);
	}

	[TestMethod]
	public async Task RegisterCapability_AndUnregisterCapability_ThatChangeNothing_TellTheHostNothingMore()
	{
		using var fixture = new TestHost();
		int changes = 0;

		fixture.Host.Subscribers.AddNegotiatedCapabilitiesChangedSubscriber((_, _) => Interlocked.Increment(ref changes));
		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));
		await TestPolling.UntilAsync(() => Volatile.Read(ref changes) == 1 && fixture.Host.Router.IsDrained, TestPolling.DefaultTimeout);

		// The same registration again, and the unregistration of an identifier nothing carries, leave the capabilities as they are.
		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/hover")]));

		fixture.Target.UnregisterCapability(
			new CapabilityUnregistrationParams([new CapabilityUnregistrationPayload("missing", "textDocument/hover")])
		);

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(1, Volatile.Read(ref changes));
	}

	[TestMethod]
	public async Task RegisterCapability_OfAnIgnoredMethod_TellsTheHostNothing()
	{
		using var fixture = new TestHost();
		int changes = 0;

		fixture.Host.Subscribers.AddNegotiatedCapabilitiesChangedSubscriber((_, _) => Interlocked.Increment(ref changes));
		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/moniker")]));

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.AreEqual(0, Volatile.Read(ref changes));
	}

	[TestMethod]
	public async Task RegisterCapability_OfTheInlineValueProvider_AsksTheHostToRequestTheValuesAgain()
	{
		using var fixture = new TestHost();
		var kinds = new System.Collections.Concurrent.ConcurrentQueue<ServerRefreshKind>();

		fixture.Host.Subscribers.AddServerRefreshSubscriber((_, args) => kinds.Enqueue(args.Kind));
		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		Assert.IsFalse(fixture.Capabilities.SupportsInlineValues);

		fixture.Target.RegisterCapability(new CapabilityRegistrationParams([Registration("1", "textDocument/inlineValue")]));

		await TestPolling.UntilAsync(() => !kinds.IsEmpty, TestPolling.DefaultTimeout);

		Assert.AreSequenceEqual([ServerRefreshKind.InlineValues], [.. kinds]);
		Assert.IsTrue(fixture.Capabilities.SupportsInlineValues);
	}

	[TestMethod]
	public async Task RegisterCapability_OfTheSemanticTokensProvider_AsksTheHostToRefreshTheTokens()
	{
		using var fixture = new TestHost();
		var refreshed = new TaskCompletionSource();

		fixture.Host.Subscribers.AddServerRefreshSubscriber(
			(_, args) =>
			{
				if (args.Kind == ServerRefreshKind.SemanticTokens)
					refreshed.TrySetResult();
			}
		);

		fixture.Host.Router.EnsureServerMessageAndDiagnosticsLoopsRunning();

		fixture.Target.RegisterCapability(
			new CapabilityRegistrationParams([
				Registration(
					"1",
					"textDocument/semanticTokens",
					"""{ "legend": { "tokenTypes": ["keyword"], "tokenModifiers": [] }, "full": true }"""
				),
			])
		);

		await refreshed.Task.WaitAsync(TestPolling.DefaultTimeout);

		Assert.IsTrue(fixture.Capabilities.SupportsSemanticTokensFull);
		Assert.AreSequenceEqual(["keyword"], [.. fixture.Capabilities.SemanticTokenTypes]);
	}
}
