using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Describes the payload factories, lifecycle timeouts, document identity and bounds on server output
/// for a language-server client.
/// </summary>
/// <remarks>
/// <para>
/// The payload factories may be invoked from background connection threads and should be thread-safe, non-blocking,
/// and cheap to execute. What the client connects to belongs to its <see cref="ILanguageServerTransport"/>.
/// </para>
/// <para>
/// Record equality compares the delegate members by delegate equality, so two instances built from equal-but-distinct
/// lambdas are not equal. Compare the configuration explicitly when a cache needs to react to option changes.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = LanguageServerClientOptions.Default with
/// {
///     SettingsFactory = () =&gt; new JsonObject { ["maxPreload"] = 10 },
///     InitializeRequestTimeout = TimeSpan.FromSeconds(20)
/// };
/// </code>
/// </example>
public sealed record LanguageServerClientOptions
{
	/// <summary>The settings factory used when the host passes none: an empty settings object.</summary>
	private static readonly Func<JsonNode> s_defaultSettingsFactory = static () => new JsonObject();

	/// <summary>
	/// The largest timeout that timer-based cancellation accepts (the <see cref="CancellationTokenSource"/> limit).
	/// </summary>
	private static readonly TimeSpan s_maxTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	/// <summary>The shared default options instance.</summary>
	/// <remarks>
	/// A host overrides only the members it needs with a <c>with</c> expression.
	/// </remarks>
	public static LanguageServerClientOptions Default { get; } = new();

	private TimeSpan _initializeRequestTimeout = TimeSpan.FromSeconds(20.0);

	private TimeSpan _shutdownRequestTimeout = TimeSpan.FromSeconds(3.0);
	private TimeSpan _disposeWaitTimeout = TimeSpan.FromSeconds(5.0);

	private Func<JsonNode> _settingsFactory = s_defaultSettingsFactory;

	private LanguageServerOutputOptions _serverOutput = LanguageServerOutputOptions.Default;

	private HangReportOptions _hangReport = HangReportOptions.Default;

	private DocumentIdentityPolicy _documentIdentity = new();

	private Func<IReadOnlyList<string>, object?> _clientCapabilitiesFactory = static _ => new { };
	private Func<IReadOnlyList<string>, object?> _initializationOptionsFactory = static _ => new { };

	private Func<IReadOnlyList<string>, InitializeParams, InitializeParams> _initializeParametersFactory = static (_, parameters) => parameters;

	private Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>> _sessionStartNotificationsFactory = static (
		_,
		_
	) => [];

	/// <summary>
	/// The settings document factory for <c>workspace/didChangeConfiguration</c>; defaults to a factory that returns
	/// an empty settings object.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The client caches the result and refreshes it from the factory
	/// before the initialization push and before each <see cref="ILanguageServerClient.PushSettingsAsync"/> push,
	/// and from the outgoing payload whenever a <c>workspace/didChangeConfiguration</c> notification
	/// is sent through <see cref="ILanguageServerClient.SendNotificationAsync"/>. A configuration request that arrives
	/// before the handshake invokes the factory too. The same serialized element serves the configuration answers
	/// and the push, so the server receives the same settings on either channel.
	/// </para>
	/// <para>
	/// The client applies no naming policy to the document, so the factory spells every member exactly
	/// as the server expects it. Returning <see langword="null"/> fails the initialization handshake.
	/// </para>
	/// <para>
	/// The factory must be cheap and non-blocking, because other inbound requests and notifications wait
	/// until it returns. Responses to requests the client sent are not delayed.
	/// </para>
	/// </remarks>
	public Func<JsonNode> SettingsFactory
	{
		get => _settingsFactory;
		init => _settingsFactory = value ?? throw new ArgumentNullException(nameof(SettingsFactory));
	}

	/// <summary>
	/// Produces the settings of one resource for a <c>workspace/configuration</c> item that names a <c>scopeUri</c>,
	/// or <see langword="null"/> to answer every item from <see cref="SettingsFactory"/>.
	/// </summary>
	/// <remarks>
	/// The factory receives the <c>scopeUri</c> as the server sent it and returns
	/// the settings document of that resource, laid out as the document of <see cref="SettingsFactory"/>,
	/// or <see langword="null"/> for a resource that has none of its own, which the global settings then answer.
	/// An item without a <c>scopeUri</c> is always answered from the global settings. The document of a resource
	/// answers the whole item, so a section it leaves out answers <see langword="null"/> and not the global value.
	/// The factory runs on a thread-pool thread of the connection, once for each item that names a scope,
	/// so a factory that touches the UI marshals to it. It must be cheap and non-blocking, because other inbound
	/// requests and notifications wait until it returns, and a factory that throws is logged and answered
	/// from the global settings.
	/// </remarks>
	public Func<string, JsonNode?>? ResourceSettingsFactory { get; init; }

	/// <summary>
	/// The time startup waits for the server to answer the <c>initialize</c> request; defaults to 20 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	public TimeSpan InitializeRequestTimeout
	{
		get => _initializeRequestTimeout;
		init => _initializeRequestTimeout = ValidateTimeout(value, nameof(InitializeRequestTimeout));
	}

	/// <summary>
	/// The time graceful shutdown waits for the server to answer the <c>shutdown</c> request; defaults to 3 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// A second budget of the same length starts when the graceful <c>exit</c> notification is dispatched,
	/// and it bounds that dispatch and the drain of the queued messages to the server's input before the connection
	/// is released.
	/// </remarks>
	public TimeSpan ShutdownRequestTimeout
	{
		get => _shutdownRequestTimeout;
		init => _shutdownRequestTimeout = ValidateTimeout(value, nameof(ShutdownRequestTimeout));
	}

	/// <summary>
	/// The time disposal waits for background connection work to quiesce before teardown continues;
	/// defaults to 5 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// The graceful shutdown request, and the exit notification
	/// with the drain of the queued messages, run inside the first teardown stage (the active session disposal),
	/// each bounded by <see cref="ShutdownRequestTimeout"/>. The budget bounds the whole disposal wait:
	/// a stage that outlives it is abandoned, and its teardown keeps running and still terminates a server
	/// that has not exited. Later stages that are still running are skipped with a warning once the budget is spent.
	/// </remarks>
	public TimeSpan DisposeWaitTimeout
	{
		get => _disposeWaitTimeout;
		init => _disposeWaitTimeout = ValidateTimeout(value, nameof(DisposeWaitTimeout));
	}

	/// <summary>
	/// The request that tells a slow server from a hung one when the host marks a session unresponsive;
	/// defaults to none.
	/// </summary>
	/// <remarks>
	/// Without a probe, <see cref="ILanguageServerClient.TryMarkConnectionUnresponsive"/> ends the session
	/// by terminating the process at once. With one, the restart first sends the probe, and a server that answers
	/// within <see cref="ResponsivenessProbe.Timeout"/> still gets the graceful shutdown sequence.
	/// </remarks>
	public ResponsivenessProbe? ResponsivenessProbe { get; init; }

	/// <summary>
	/// The client capabilities payload factory for the <c>initialize</c> request; defaults to a factory that returns
	/// an empty object.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The argument holds the normalized workspace root directory paths in caller order; the first entry
	/// is the primary root. This delegate may run on a background connection thread during startup.
	/// </para>
	/// <para>
	/// The client normalizes the payload to the capabilities it services, which
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientGuide.md#capability-negotiation">the client guide</see>
	/// lists. A factory that returns <see langword="null"/> is treated as an empty capabilities object.
	/// </para>
	/// </remarks>
	public Func<IReadOnlyList<string>, object?> ClientCapabilitiesFactory
	{
		get => _clientCapabilitiesFactory;
		init => _clientCapabilitiesFactory = value ?? throw new ArgumentNullException(nameof(ClientCapabilitiesFactory));
	}

	/// <summary>
	/// The language-specific initialization options factory for the <c>initialize</c> request; defaults to a factory
	/// that returns an empty object.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The argument holds the normalized workspace root directory paths in caller order; the first entry
	/// is the primary root. This delegate may run on a background connection thread during startup.
	/// </remarks>
	public Func<IReadOnlyList<string>, object?> InitializationOptionsFactory
	{
		get => _initializationOptionsFactory;
		init => _initializationOptionsFactory = value ?? throw new ArgumentNullException(nameof(InitializationOptionsFactory));
	}

	/// <summary>
	/// The trace level the server starts with, sent as <c>trace</c> in <c>initialize</c>
	/// unless it is <see cref="TraceValue.Off"/>; defaults to <see cref="TraceValue.Off"/>.
	/// </summary>
	/// <remarks>
	/// <see cref="ILanguageServerClient.SetTraceAsync"/> changes the level
	/// of a running server, and a restart starts the new session with the level it set. The server's trace messages
	/// reach <see cref="LanguageServerClientHooks.LogTrace"/>.
	/// </remarks>
	public TraceValue Trace { get; init; }

	/// <summary>
	/// The locale of the user interface as a language tag such as <c>en-US</c>,
	/// sent as <c>locale</c> in <c>initialize</c>; defaults to none.
	/// </summary>
	public string? Locale { get; init; }

	/// <summary>
	/// The name and version of the host application, sent as <c>clientInfo</c> in <c>initialize</c>; defaults to none.
	/// </summary>
	public ClientInfoPayload? ClientInfo { get; init; }

	/// <summary>
	/// The hook that receives the built <c>initialize</c> parameters and returns the parameters to send;
	/// defaults to a hook that returns them unchanged.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The first argument holds the normalized workspace root directory paths in caller order; the second holds
	/// the parameters that the other options produced, so the hook adjusts them with a <c>with</c> expression.
	/// The client normalizes the <see cref="InitializeParams.Capabilities"/> object that the hook returns,
	/// whether the hook replaced it or edited it in place, so the hook cannot disable a capability rule
	/// the client enforces.
	/// </para>
	/// <para>
	/// The client tracks the workspace folders in its own snapshot, and a later change to them is sent
	/// as the difference from the snapshot the request was built from, not from the folders the hook returned.
	/// A hook that adds or removes a folder of <see cref="InitializeParams"/> therefore tells the server
	/// something the client does not track.
	/// </para>
	/// <para>
	/// A hook that throws fails the start with that exception. The hook may run on a background connection thread
	/// during startup.
	/// </para>
	/// </remarks>
	public Func<IReadOnlyList<string>, InitializeParams, InitializeParams> InitializeParametersFactory
	{
		get => _initializeParametersFactory;
		init => _initializeParametersFactory = value ?? throw new ArgumentNullException(nameof(InitializeParametersFactory));
	}

	/// <summary>
	/// The factory of the notifications the client sends right after <c>initialized</c> on every session start,
	/// a restart included; defaults to a factory that returns none.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The argument holds the normalized workspace root directory paths in caller order.
	/// The client sends the notifications in list order, before the settings push and before the session reports ready,
	/// so they reach the server ahead of every document notification. A server that loads its projects only when asked,
	/// such as the Roslyn language server with <c>project/open</c>, needs them.
	/// </para>
	/// <para>
	/// When the factory throws, or a notification's parameters do not serialize, the client logs a warning and sends
	/// none of the notifications of that start, and the start still completes. A <see langword="null"/> list or entry
	/// sends nothing for it. The factory runs on a background connection thread during startup.
	/// </para>
	/// <para>
	/// The token is canceled when the start is canceled. A factory that walks the disk observes
	/// it and throws <see cref="OperationCanceledException"/>, which ends the start without a warning.
	/// </para>
	/// </remarks>
	public Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>> SessionStartNotificationsFactory
	{
		get => _sessionStartNotificationsFactory;
		init => _sessionStartNotificationsFactory = value ?? throw new ArgumentNullException(nameof(SessionStartNotificationsFactory));
	}

	/// <summary>
	/// Whether startup fails when the server does not advertise full or incremental text synchronization;
	/// defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// A host that mirrors document contents to the server must not silently start against a server
	/// that will not accept its synchronization notifications; set this option to <see langword="false"/>
	/// to accept servers that do not support text synchronization at all. A server that advertises
	/// no <c>textDocumentSync</c> reads as asking for neither the open nor the close, so the Provider sends
	/// it neither (<see cref="NegotiatedServerCapabilities.SupportsDidOpenClose"/>).
	/// </remarks>
	public bool RequireTextDocumentSynchronization { get; init; } = true;

	/// <summary>
	/// Whether the client honors <c>client/registerCapability</c> and <c>client/unregisterCapability</c>;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A client that honors registration advertises
	/// <c>dynamicRegistration</c> for the capabilities it can merge into <see cref="NegotiatedServerCapabilities"/>
	/// (the provider flags, the pull-diagnostic sources and the file watchers) wherever the host's client
	/// capabilities declare them, and keeps it <see langword="false"/> for every other capability. Without the option
	/// the payload forces every <c>dynamicRegistration</c> to <see langword="false"/> and the client answers
	/// a registration without acting on it.
	/// </para>
	/// <para>
	/// A registration lives as long as the connection
	/// that received it: a restarted server registers again. The document selector of a registration is not applied.
	/// </para>
	/// </remarks>
	public bool HonorDynamicRegistration { get; init; }

	/// <summary>
	/// Names the folder of a workspace root in the workspace folders that the client advertises,
	/// or is <see langword="null"/> to name it after the last segment of its path.
	/// </summary>
	/// <remarks>
	/// The delegate receives the normalized root directory path and returns the display name a server shows
	/// for the folder. It runs when the client is built and when a root is added, and a blank name counts as the last
	/// segment of the path. The roots keep their paths whatever the names are, so the name never decides which folders
	/// are duplicates.
	/// </remarks>
	public Func<string, string>? WorkspaceFolderName { get; init; }

	/// <summary>
	/// The policy that decides whether two spellings of a URI identify one workspace root or one document;
	/// defaults to a policy with the case rule of the current platform and no declared volume.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The client rejects a duplicate workspace root and coalesces
	/// the diagnostics payloads of a document under this value, so a host with a case-sensitive volume declares
	/// it in <see cref="DocumentIdentityPolicy.Volumes"/> and two paths that differ only by case on it stay two.
	/// A provider that creates its client hands it the <c>DocumentIdentity</c> of its own options. A host that builds
	/// the client itself gives the client and the provider the same policy instance, so the two agree on which paths
	/// are one document.
	/// </remarks>
	public DocumentIdentityPolicy DocumentIdentity
	{
		get => _documentIdentity;
		init => _documentIdentity = value ?? throw new ArgumentNullException(nameof(DocumentIdentity));
	}

	/// <summary>
	/// The bounds on what the server can make the client buffer or log;
	/// defaults to <see cref="LanguageServerOutputOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host that runs a server with unusually large answers
	/// raises <see cref="LanguageServerOutputOptions.MaxFrameBytes"/> here, or sets it to <see langword="null"/>.
	/// </remarks>
	public LanguageServerOutputOptions ServerOutput
	{
		get => _serverOutput;
		init => _serverOutput = value ?? throw new ArgumentNullException(nameof(ServerOutput));
	}

	/// <summary>
	/// The report that the client logs when a request waits too long for the server's answer;
	/// defaults to <see cref="HangReportOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public HangReportOptions HangReport
	{
		get => _hangReport;
		init => _hangReport = value ?? throw new ArgumentNullException(nameof(HangReport));
	}

	/// <summary>
	/// The clock of the client's lifecycle timers,
	/// or <see langword="null"/> for <see cref="System.TimeProvider.System"/>.
	/// </summary>
	/// <remarks>
	/// It times the <c>initialize</c> request, the responsiveness probe, the shutdown request, the exit dispatch,
	/// the wait after the exit notification, the wait for the background loops of a session, and the age
	/// of the requests in the hang report. A test supplies a fake clock so a timeout elapses without waiting.
	/// The disposal budget of the whole client and the wait for its startup gate run on the system clock.
	/// </remarks>
	public TimeProvider? TimeProvider { get; init; }

	internal static TimeSpan ValidateTimeout(TimeSpan value, string propertyName)
	{
		if (value == Timeout.InfiniteTimeSpan)
			throw new ArgumentOutOfRangeException(propertyName, value, "Infinite timeouts are not supported for connection lifecycle operations.");

		if (value <= TimeSpan.Zero)
			throw new ArgumentOutOfRangeException(propertyName, value, "The timeout must be greater than zero.");

		// Timer-based cancellation rejects delays above uint.MaxValue - 1 milliseconds; validating the same bound here
		// keeps an oversized value from failing every startup or teardown at the platform limit instead.
		if (value > s_maxTimeout)
		{
			throw new ArgumentOutOfRangeException(
				propertyName,
				value,
				$"The timeout must not exceed {s_maxTimeout.TotalDays:F1} days, the platform limit for timer-based cancellation."
			);
		}

		return value;
	}
}
