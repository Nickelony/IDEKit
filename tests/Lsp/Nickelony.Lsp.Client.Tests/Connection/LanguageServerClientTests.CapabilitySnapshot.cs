using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Client.Tests;

public sealed partial class LanguageServerClientTests
{
	[TestMethod]
	public async Task TryMarkConnectionUnhealthy_DuringStartup_PreventsLaterReadinessPublication()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(scripted.Generation));
		Assert.IsFalse(client.IsReady);

		// A late startup completion that only validates the generation number must not resurrect the invalidated connection.
		await scripted.CompleteStartAsync().ConfigureAwait(false);

		Assert.IsFalse(client.IsReady);
	}

	[TestMethod]
	public async Task GetRequiredReadySession_WhenClientIsNotReady_ThrowsConnectionUnavailableException()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartParkedAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;

		Assert.IsFalse(client.IsReady);

		LanguageServerConnectionUnavailableException exception = Assert.ThrowsExactly<LanguageServerConnectionUnavailableException>(
			client.Composition.State.GetRequiredReadySession
		);

		// The whole connection-usability family derives from one base type, so a host needs a single catch clause.
		Assert.IsInstanceOfType<LanguageServerConnectionException>(exception);
	}

	[TestMethod]
	public async Task TryMarkConnectionUnhealthy_WhenReady_LogsRestartWarningAndResetsPublishedCapabilities()
	{
		using var logger = new RecordingLogger(LogLevel.Debug);

		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				logger: logger.CreateLogger<LanguageServerClient>(),

				initializeResultJson: """
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 1
				    },
				    "renameProvider": true,
				    "semanticTokensProvider": {
				      "full": {
				        "delta": true
				      },
				      "legend": {
				        "tokenTypes": ["function"],
				        "tokenModifiers": ["declaration"]
				      }
				    }
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long readyGeneration = scripted.Generation;

		int connectionUnavailableCount = 0;
		long unavailableGeneration = 0;

		client.ConnectionUnavailable += (_, eventArgs) =>
		{
			connectionUnavailableCount++;
			unavailableGeneration = eventArgs.ConnectionGeneration;
		};

		client.TryMarkConnectionUnhealthy(client.ConnectionGeneration);

		Assert.IsFalse(client.IsReady);
		Assert.AreEqual(readyGeneration, client.ConnectionGeneration);
		Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsEmpty(client.NegotiatedCapabilities.SemanticTokenTypes);
		Assert.IsEmpty(client.NegotiatedCapabilities.SemanticTokenModifiers);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsCompletionResolve);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsCodeActions);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsCodeActionResolve);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsReferences);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsRename);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsFormatting);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsSemanticTokensFull);
		Assert.AreEqual(1, connectionUnavailableCount);
		Assert.AreEqual(readyGeneration, unavailableGeneration);

		Assert.Contains(
			log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains($"generation {readyGeneration}", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("restart", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task ConnectionUnavailable_WhenASubscriberThrows_LaterSubscribersAreStillNotified()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		int laterSubscriberCount = 0;

		client.ConnectionUnavailable += (_, _) => throw new InvalidOperationException("Simulated subscriber failure.");
		client.ConnectionUnavailable += (_, _) => laterSubscriberCount++;

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(client.ConnectionGeneration));
		Assert.AreEqual(1, laterSubscriberCount);
	}

	[TestMethod]
	public async Task TryMarkConnectionUnhealthy_CalledTwiceForTheSameGeneration_IsIdempotent()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long generation = scripted.Generation;
		int connectionUnavailableCount = 0;

		client.ConnectionUnavailable += (_, _) => connectionUnavailableCount++;

		Assert.IsTrue(client.TryMarkConnectionUnhealthy(generation));
		Assert.IsFalse(client.TryMarkConnectionUnhealthy(generation));
		Assert.AreEqual(1, connectionUnavailableCount);
	}

	[TestMethod]
	public async Task TryMarkConnectionUnhealthy_StaleGenerationDoesNotOverwriteActiveSnapshot()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long staleGeneration = scripted.Generation;

		await scripted
			.RestartAsync(
				"""
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 1
				    },
				    "renameProvider": true
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		int connectionUnavailableCount = 0;
		client.ConnectionUnavailable += (_, _) => connectionUnavailableCount++;

		bool markedUnhealthy = client.TryMarkConnectionUnhealthy(staleGeneration);

		Assert.IsFalse(markedUnhealthy);

		Assert.AreEqual(staleGeneration + 1, client.ConnectionGeneration);
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.Full, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsRename);
		Assert.AreEqual(0, connectionUnavailableCount);
	}

	[TestMethod]
	public async Task DetachActiveSession_ResetsPublishedCapabilitySnapshot()
	{
		await using ScriptedClient scripted = await ScriptedClient
			.StartAsync(
				initializeResultJson: """
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 1
				    },
				    "referencesProvider": true,
				    "renameProvider": true,
				    "documentFormattingProvider": true,
				    "semanticTokensProvider": {
				      "full": {
				        "delta": true
				      },
				      "legend": {
				        "tokenTypes": ["function"],
				        "tokenModifiers": ["declaration"]
				      }
				    }
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		ConnectionSession session = scripted.Session;

		object? detachedSession = client.Composition.State.DetachActiveSession();

		Assert.AreSame(session, detachedSession);
		Assert.AreEqual(0L, client.ConnectionGeneration);
		Assert.IsFalse(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.None, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsEmpty(client.NegotiatedCapabilities.SemanticTokenTypes);
		Assert.IsEmpty(client.NegotiatedCapabilities.SemanticTokenModifiers);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsCompletionResolve);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsCodeActionResolve);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsReferences);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsRename);
		Assert.IsFalse(client.NegotiatedCapabilities.SupportsFormatting);

		// The client does not own a detached session, so the test releases it.
		await client.Composition.SessionTeardown.DisposeSessionAsync(session).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task SetCapabilityReadinessForGeneration_StaleGenerationDoesNotClearActiveSnapshot()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long staleGeneration = scripted.Generation;

		await scripted
			.RestartAsync(
				"""
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 1
				    },
				    "documentFormattingProvider": true
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		client.Composition.State.MarkCapabilityNotReadyForGeneration(staleGeneration);

		Assert.AreEqual(staleGeneration + 1, client.ConnectionGeneration);
		Assert.IsTrue(client.IsReady);
		Assert.AreEqual(TextDocumentSyncKind.Full, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsFormatting);
	}

	[TestMethod]
	public async Task CaptureServerCapabilitiesForGeneration_StaleGenerationDoesNotOverwriteActiveCapabilities()
	{
		await using ScriptedClient scripted = await ScriptedClient.StartAsync().ConfigureAwait(false);

		LanguageServerClient client = scripted.Client;
		long staleGeneration = scripted.Generation;

		await scripted
			.RestartAsync(
				"""
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 1
				    },
				    "semanticTokensProvider": {
				      "full": {
				        "delta": true
				      },
				      "legend": {
				        "tokenTypes": ["function"],
				        "tokenModifiers": ["declaration"]
				      }
				    }
				  }
				}
				"""
			)
			.ConfigureAwait(false);

		client.Composition.State.CaptureServerCapabilitiesForGeneration(
			staleGeneration,

			DeserializeInitializeResponse(
				"""
				{
				  "capabilities": {
				    "textDocumentSync": {
				      "change": 2
				    },
				    "renameProvider": true
				  }
				}
				"""
			)
		);

		Assert.AreEqual(staleGeneration + 1, client.ConnectionGeneration);
		Assert.AreEqual(TextDocumentSyncKind.Full, client.NegotiatedCapabilities.TextDocumentSyncKind);
		Assert.IsTrue(client.NegotiatedCapabilities.SupportsSemanticTokensFull);

		Assert.AreSequenceEqual(["function"], [.. client.NegotiatedCapabilities.SemanticTokenTypes]);
		Assert.AreSequenceEqual(["declaration"], [.. client.NegotiatedCapabilities.SemanticTokenModifiers]);

		Assert.IsFalse(client.NegotiatedCapabilities.SupportsRename);
	}
}
