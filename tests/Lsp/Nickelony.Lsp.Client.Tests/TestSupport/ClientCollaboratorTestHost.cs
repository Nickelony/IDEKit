using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Builds the collaborators of a client with the real classes through the composition of the client, without the facade, so a test drives
/// one collaborator against the others and reads what the owner callbacks received.
/// </summary>
internal sealed class ClientCollaboratorTestHost
{
	private readonly ConcurrentQueue<long> _unhealthyMarks = new();
	private readonly ConcurrentQueue<long> _unavailableRaises = new();

	internal ClientCollaboratorTestHost(
		ILogger? logger = null,
		Func<long, bool>? canAcceptServerMessagesForGeneration = null,
		Func<JsonNode>? settingsFactory = null,
		TimeSpan? disposeWaitTimeout = null,
		bool requireTextDocumentSynchronization = false,
		LanguageServerClientTestHooks? testHooks = null,
		LanguageServerClientOptions? options = null,
		ILanguageServerTransport? transport = null,
		LanguageServerClientHooks? hooks = null
	)
	{
		Logger = logger ?? NullLogger.Instance;

		LanguageServerClientOptions clientOptions = (options ?? LanguageServerClientOptions.Default) with
		{
			DisposeWaitTimeout = disposeWaitTimeout ?? TimeSpan.FromSeconds(5),
			RequireTextDocumentSynchronization = requireTextDocumentSynchronization,
			SettingsFactory = settingsFactory ?? (static () => new JsonObject()),
			ShutdownRequestTimeout = TimeSpan.FromMilliseconds(1500),
		};

		Composition = new ClientComposition(
			owner: this,
			hooks: hooks ?? new LanguageServerClientHooks(),
			options: clientOptions,
			workspaceRoots: WorkspaceRoots.Create([TestPaths.Root], TestPaths.PathComparison),
			transport: transport ?? new StdioLanguageServerTransport("example-language-server.exe"),
			testHooks: testHooks ?? LanguageServerClientTestHooks.None,
			serverMessageGate: canAcceptServerMessagesForGeneration,
			tryMarkConnectionUnhealthy: RecordUnhealthyMark,
			raiseConnectionUnavailable: _unavailableRaises.Enqueue,
			ThrowIfDisposed,
			Logger
		);
	}

	internal ILogger Logger { get; }

	internal ClientComposition Composition { get; }

	internal ClientLifetime Lifetime => Composition.Lifetime;

	internal ConnectionState State => Composition.State;

	internal ConnectionCollaboratorContext Context => Composition.Context;

	internal BackgroundTaskObserver Observer => Composition.Observer;

	internal SettingsSnapshotCache SettingsCache => Composition.SettingsCache;

	internal ServerMessageSubscriberSet Subscribers => Composition.Subscribers;

	internal ServerMessageRouter Router => Composition.Router;

	internal ProtocolSender Sender => Composition.Sender;

	internal StandardErrorReader StandardErrorReader => Composition.StandardErrorReader;

	internal SessionTeardown SessionTeardown => Composition.SessionTeardown;

	internal FailedSessionDisposer FailedSessionDisposer => Composition.FailedSessionDisposer;

	internal ConnectionSessionSupervisor Supervisor => Composition.Supervisor;

	internal ConnectionSessionFactory SessionFactory => Composition.SessionFactory;

	internal HandshakeRunner Handshake => Composition.Handshake;

	internal SemaphoreSlim StartLock => Composition.StartLock;

	internal StartupCoordinator Startup => Composition.Startup;

	internal ClientTeardown Teardown => Composition.Teardown;

	/// <summary>The generations that the collaborators asked the owner to mark unhealthy, in order.</summary>
	internal IReadOnlyList<long> UnhealthyMarks => [.. _unhealthyMarks];

	/// <summary>The generations for which the collaborators asked the owner to raise the connection-unavailable event, in order.</summary>
	internal IReadOnlyList<long> UnavailableRaises => [.. _unavailableRaises];

	/// <summary>Makes the connection state publish a ready session of a new generation.</summary>
	/// <param name="session">The session to activate.</param>
	internal void MakeReady(ConnectionSession session)
	{
		State.SetActiveSession(session);
		State.MarkCapabilityReadyForGeneration(session.ConnectionGeneration);
	}

	private bool RecordUnhealthyMark(long generation)
	{
		_unhealthyMarks.Enqueue(generation);
		return Composition.State.TryMarkConnectionUnhealthy(generation, out _);
	}

	private void ThrowIfDisposed(bool allowDisposed)
	{
		if (!allowDisposed)
			ObjectDisposedException.ThrowIf(Lifetime.IsDisposed, nameof(ClientCollaboratorTestHost));
	}
}
