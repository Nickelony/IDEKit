using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>Defines the tunable provider framework defaults used by <c>LanguageServerFeatureProvider</c>.</summary>
/// <remarks>
/// Override individual values on <see cref="Default"/> with a <c>with</c> expression or an object initializer,
/// then pass the instance to the provider constructor. Each property validates its value when it is assigned and throws
/// <see cref="ArgumentOutOfRangeException"/> for one outside its supported range.
/// </remarks>
public sealed record LanguageServerFeatureProviderOptions
{
	private TimeSpan _requestTimeout = TimeSpan.FromSeconds(10);

	private int _requestTimeoutRestartThreshold = 2;
	private TimeSpan _willSaveWaitUntilTimeout = TimeSpan.FromMilliseconds(1500);

	private int _maxConsecutiveStartupFailures = 3;
	private int _maxServerRestarts = 3;

	private TimeSpan _serverRestartWindow = TimeSpan.FromMinutes(5);
	private int _maxTrackedIdleDocuments = 16;

	private TimeSpan _initializeRequestTimeout = LanguageServerClientOptions.Default.InitializeRequestTimeout;
	private TimeSpan _shutdownRequestTimeout = LanguageServerClientOptions.Default.ShutdownRequestTimeout;
	private TimeSpan _disposeWaitTimeout = LanguageServerClientOptions.Default.DisposeWaitTimeout;

	private TimeSpan _refreshDebounceDelay = TimeSpan.FromMilliseconds(150);
	private FileUriAuthorityPolicy _fileUriAuthority = FileUriAuthorityPolicy.LocalOnly;
	private LanguageServerOutputOptions _serverOutput = LanguageServerOutputOptions.Default;
	private HangReportOptions _hangReport = HangReportOptions.Default;
	private DocumentIdentityPolicy _identityPolicy = new();
	private ServerTraceMode _trace;
	private FileWatcherOptions _fileWatching = FileWatcherOptions.Default;
	private TimeSpan _missingRootRetryInterval = TimeSpan.FromSeconds(5);
	private int _initialDocumentVersion = 1;

	/// <summary>The default options, which a provider uses when the host passes none.</summary>
	public static LanguageServerFeatureProviderOptions Default { get; } = new();

	/// <summary>The per-request timeout applied to language-server requests; defaults to 10 seconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not greater than zero, or exceeds <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// A request that times out returns its documented fallback value, and consecutive timeouts on one connection
	/// generation mark it unhealthy once <see cref="RequestTimeoutRestartThreshold"/> is reached, so the next request
	/// restarts the connection.
	/// </remarks>
	public TimeSpan RequestTimeout
	{
		get => _requestTimeout;
		init
		{
			if (value <= TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The request timeout must be greater than zero and at most Int32.MaxValue milliseconds."
				);
			}

			_requestTimeout = value;
		}
	}

	/// <summary>
	/// The longest a save waits for the server's <c>textDocument/willSaveWaitUntil</c> answer; defaults to 1.5 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not greater than zero, or exceeds <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// A save is waiting, so the bound is far shorter than <see cref="RequestTimeout"/>.
	/// A server that answers later has its edits dropped and the host saves without them. The timeout does not count
	/// toward <see cref="RequestTimeoutRestartThreshold"/>.
	/// </remarks>
	public TimeSpan WillSaveWaitUntilTimeout
	{
		get => _willSaveWaitUntilTimeout;
		init
		{
			if (value <= TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The willSaveWaitUntil timeout must be greater than zero and at most Int32.MaxValue milliseconds."
				);
			}

			_willSaveWaitUntilTimeout = value;
		}
	}

	/// <summary>
	/// The number of consecutive request timeouts on one connection generation before that connection is marked
	/// unhealthy and the next request triggers a restart; defaults to 2.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// <para>
	/// Zero disables timeout-driven restarts, so a request that times out always returns its fallback value
	/// without restarting the connection.
	/// </para>
	/// <para>
	/// Restarting on repeated timeouts is a deliberate fail-safe for an unresponsive server.
	/// Disable it (or raise <see cref="RequestTimeout"/>) for servers that legitimately exceed the timeout
	/// while they index a workspace, so a slow-but-healthy server is not restarted after it discards its warm-up work.
	/// </para>
	/// <para>
	/// The restart ends the session without the graceful shutdown unless the profile's
	/// <see cref="LanguageServerProfile.ResponsivenessProbe"/> shows that the server still answers.
	/// These restarts have a budget of their own, with the limit <see cref="MaxServerRestarts"/>
	/// and the window <see cref="ServerRestartWindow"/>, so a server that stays slow ends in the failed state
	/// with the failure code <see cref="ProviderFailureCodes.RestartLimitReached"/>.
	/// </para>
	/// </remarks>
	public int RequestTimeoutRestartThreshold
	{
		get => _requestTimeoutRestartThreshold;
		init
		{
			if (value < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The request-timeout restart threshold must not be negative; zero disables timeout-driven restarts."
				);
			}

			_requestTimeoutRestartThreshold = value;
		}
	}

	/// <summary>
	/// The number of consecutive startup failures after which the provider stops starting the server; defaults to 3.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than one.</exception>
	/// <remarks>
	/// The provider stays in the failed state until <c>RestartServerAsync</c>
	/// clears the count or the provider is recreated. A failed restart replay (a start that succeeds but cannot reopen
	/// its tracked documents) also counts as a failed startup attempt.
	/// </remarks>
	public int MaxConsecutiveStartupFailures
	{
		get => _maxConsecutiveStartupFailures;
		init
		{
			if (value < 1)
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The maximum number of consecutive startup failures must be at least one."
				);

			_maxConsecutiveStartupFailures = value;
		}
	}

	/// <summary>
	/// The number of restarts of a server that started and then died, allowed within <see cref="ServerRestartWindow"/>;
	/// defaults to 3.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than one.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The provider restarts such a server this many times within the window before it enters the failed state,
	/// and it stops starting the server until <c>RestartServerAsync</c> clears the count or the provider is recreated.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="MaxConsecutiveStartupFailures"/> counts consecutive start failures, so a server that starts
	/// and then crashes never reaches it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// This limit counts the starts that succeeded after the previous session exited or lost its connection,
	/// and not the first start or a replay that resumes on a ready client. The starts that follow a session
	/// the provider ended itself because its requests timed out are counted apart, against the same limit.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The start after the last allowed restart is refused, and the provider
	/// reports it with the failure code <see cref="ProviderFailureCodes.RestartLimitReached"/>. The refusal also stops
	/// the provider's client, which ends the process of the last session.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public int MaxServerRestarts
	{
		get => _maxServerRestarts;
		init
		{
			if (value < 1)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The server restart limit must be at least one.");

			_maxServerRestarts = value;
		}
	}

	/// <summary>
	/// The time span in which <see cref="MaxServerRestarts"/> restarts are allowed; defaults to 5 minutes.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not greater than zero.</exception>
	public TimeSpan ServerRestartWindow
	{
		get => _serverRestartWindow;
		init
		{
			if (value <= TimeSpan.Zero)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The server restart window must be greater than zero.");

			_serverRestartWindow = value;
		}
	}

	/// <summary>
	/// The maximum number of idle tracked documents the provider keeps alive before it trims the least recently used
	/// idle documents and closes them on the server; defaults to 16.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// <para>
	/// Zero disables idle document retention, so an idle document is closed as soon as its last lease is released.
	/// </para>
	/// <para>
	/// Idle means the document has no open lease and no temporary request lease. Documents held by an open lease
	/// are never trimmed, and a document whose close was deferred because a request lease was still active is closed
	/// when that lease is released regardless of this cap.
	/// </para>
	/// </remarks>
	public int MaxTrackedIdleDocuments
	{
		get => _maxTrackedIdleDocuments;
		init
		{
			if (value < 0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The tracked idle document limit must not be negative.");

			_maxTrackedIdleDocuments = value;
		}
	}

	/// <summary>
	/// How long the provider waits after the last change of a document before it refreshes that document's semantic
	/// tokens and pulls its diagnostics; defaults to 150 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is negative, or exceeds <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	/// <remarks>
	/// A burst of changes starts one semantic-token
	/// request and one diagnostics pull once the burst ends, because each request in the middle of a burst
	/// would be superseded by the next change before the server answered it. Zero starts both requests at every change.
	/// The delay applies to a change only: an open, a restart replay, a rename and a refresh request from the server
	/// start at once, and <c>textDocument/didChange</c> never waits.
	/// </remarks>
	public TimeSpan RefreshDebounceDelay
	{
		get => _refreshDebounceDelay;
		init
		{
			if (value < TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The refresh debounce delay must not be negative and must be at most Int32.MaxValue milliseconds; zero disables the debounce."
				);
			}

			_refreshDebounceDelay = value;
		}
	}

	/// <summary>
	/// The policy that decides which spellings of a document URI identify one document; defaults to a policy
	/// with the case rule of the current platform and no declared volume.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// Every collection the provider keys by document compares URIs through this one value: the tracked documents,
	/// their lanes and their request keys, the pending closes and the held refreshes.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A case-only rename is a rename exactly where the volume of the file is case-sensitive.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host with a case-sensitive volume declares it in <see cref="DocumentIdentityPolicy.VolumePathComparisons"/>,
	/// or sets
	/// <see cref="DocumentIdentityPolicy.DefaultPathComparison"/> to
	/// <see cref="LocalPathComparisonPolicy.CaseSensitive"/>, and two paths that differ only by case stay two documents
	/// there. </description>
	/// </item>
	/// <item>
	/// <description>
	/// The workspace watchers, change buffers and snapshots compare paths under <c>DefaultPathComparison</c> alone,
	/// and so does the file name of <see cref="LanguageServerProfile.ConfigurationFileNames"/>.
	/// The language-package conventions that compare file extensions in code follow the platform instead.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The provider hands this instance to the client it creates from a server executable path,
	/// which compares its workspace roots and coalesces its diagnostics under it. A client that the host
	/// built itself takes its own <c>LanguageServerClientOptions.IdentityPolicy</c>, which the host sets
	/// to the same instance.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public DocumentIdentityPolicy IdentityPolicy
	{
		get => _identityPolicy;
		init => _identityPolicy = value ?? throw new ArgumentNullException(nameof(IdentityPolicy));
	}

	/// <summary>
	/// What a file URI with a remote authority in a server answer becomes;
	/// defaults to <see cref="FileUriAuthorityPolicy.LocalOnly"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a defined <see cref="FileUriAuthorityPolicy"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="FileUriAuthorityPolicy.LocalOnly"/> drops a definition, a reference,
	/// a workspace symbol or an edit target whose URI names another machine, because a UNC path can make
	/// Windows authenticate to the machine a server named. A URI of another scheme has no authority to resolve,
	/// so the policy does not touch it. Diagnostics and outlines of a tracked document hand the host no path
	/// and are not affected, while <see cref="ReportWorkspaceDiagnostics"/> names a document that nothing tracks
	/// and so applies the policy. A host whose workspace sits on a network share, and whose server answers
	/// with <c>file://server/share/...</c> URIs, sets <see cref="FileUriAuthorityPolicy.AllowRemote"/>.
	/// </remarks>
	public FileUriAuthorityPolicy FileUriAuthority
	{
		get => _fileUriAuthority;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "The file URI authority policy must be a defined value.");

			_fileUriAuthority = value;
		}
	}

	/// <summary>
	/// The bounds on what the language server can make the client that the provider creates buffer or log;
	/// defaults to <see cref="LanguageServerOutputOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The provider also cuts the server text of its own log lines
	/// at <see cref="LanguageServerOutputOptions.MaxLoggedTextCharacters"/>.
	/// </remarks>
	public LanguageServerOutputOptions ServerOutput
	{
		get => _serverOutput;
		init => _serverOutput = value ?? throw new ArgumentNullException(nameof(ServerOutput));
	}

	/// <summary>
	/// The report that the client the provider creates logs when a request waits too long for the server's answer;
	/// defaults to <see cref="HangReportOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public HangReportOptions HangReport
	{
		get => _hangReport;
		init => _hangReport = value ?? throw new ArgumentNullException(nameof(HangReport));
	}

	/// <summary>
	/// The time startup waits for the server to answer the <c>initialize</c> request; defaults to the client's 20 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// It is <see cref="LanguageServerClientOptions.InitializeRequestTimeout"/> of the client the provider creates,
	/// which describes what a timeout does. It applies only to a client that the provider creates; a client that the host
	/// built itself takes its own <see cref="LanguageServerClientOptions"/>.
	/// </remarks>
	public TimeSpan InitializeRequestTimeout
	{
		get => _initializeRequestTimeout;
		init => _initializeRequestTimeout = (LanguageServerClientOptions.Default with { InitializeRequestTimeout = value }).InitializeRequestTimeout;
	}

	/// <summary>
	/// The time graceful shutdown waits for the server to answer the <c>shutdown</c> request; defaults to the client's
	/// 3 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// It is <see cref="LanguageServerClientOptions.ShutdownRequestTimeout"/> of the client the provider creates.
	/// It applies only to a client that the provider creates.
	/// </remarks>
	public TimeSpan ShutdownRequestTimeout
	{
		get => _shutdownRequestTimeout;
		init => _shutdownRequestTimeout = (LanguageServerClientOptions.Default with { ShutdownRequestTimeout = value }).ShutdownRequestTimeout;
	}

	/// <summary>
	/// The time disposal waits for background connection work to quiesce before teardown continues; defaults to
	/// the client's 5 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is zero, negative, infinite, or longer than the timer-based cancellation limit.
	/// </exception>
	/// <remarks>
	/// It is <see cref="LanguageServerClientOptions.DisposeWaitTimeout"/> of the client the provider creates.
	/// It applies only to a client that the provider creates.
	/// </remarks>
	public TimeSpan DisposeWaitTimeout
	{
		get => _disposeWaitTimeout;
		init => _disposeWaitTimeout = (LanguageServerClientOptions.Default with { DisposeWaitTimeout = value }).DisposeWaitTimeout;
	}

	/// <summary>
	/// The locale of the user interface as a language tag such as <c>en-US</c>, which the server may use
	/// for its messages; defaults to none.
	/// </summary>
	/// <remarks>
	/// It applies only to a client that the provider creates, as <see cref="IdentityPolicy"/>, <see cref="ServerOutput"/>,
	/// <see cref="HangReport"/> and <see cref="HonorDynamicRegistration"/> do; a client that the host built itself takes
	/// its own <see cref="LanguageServerClientOptions.Locale"/>.
	/// </remarks>
	public string? Locale { get; init; }

	/// <summary>The name and version of the host application, which the server may log; defaults to none.</summary>
	/// <remarks>
	/// It applies only to a client that the provider creates; a client that the host built itself takes its own
	/// <see cref="LanguageServerClientOptions.ClientInfo"/>.
	/// </remarks>
	public ClientInfo? ClientInfo { get; init; }

	/// <summary>
	/// The trace level the language server starts with; defaults to <see cref="ServerTraceMode.Off"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a defined <see cref="ServerTraceMode"/>.
	/// </exception>
	/// <remarks>
	/// The server reports its trace messages to <see cref="LanguageServerFeatureProviderHooks.LogTrace"/>.
	/// <c>LanguageServerFeatureProvider.SetTraceAsync</c> changes the level of a running server, and a restart starts
	/// the new session with the level it set. The starting level applies only to a client that the provider creates; a client
	/// that the host built itself takes its own <see cref="LanguageServerClientOptions.Trace"/>.
	/// </remarks>
	public ServerTraceMode Trace
	{
		get => _trace;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "The trace level must be a defined value.");

			_trace = value;
		}
	}

	/// <summary>
	/// Whether the provider lets the server register its capabilities, file watchers and pull-diagnostic sources
	/// at run time; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The option is <see cref="LanguageServerClientOptions.HonorDynamicRegistration"/>
	/// of the client the provider creates. A registered file watcher narrows the changes the provider forwards
	/// to the files its globs and kinds select, and a server that registers several pull-diagnostic sources is pulled
	/// once per source identifier.
	/// </remarks>
	public bool HonorDynamicRegistration { get; init; }

	/// <summary>
	/// Whether the provider reports the diagnostics of documents the provider
	/// does not track, through <see cref="IWorkspaceDiagnosticsSource"/>; defaults to <see langword="false"/>,
	/// which drops them.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A server that analyzes a whole workspace publishes diagnostics for files
	/// the host never opened, or answers <c>workspace/diagnostic</c> with them. The provider sends that request
	/// to a server that advertises it, and sends it again after each answer, so a server that holds the request open
	/// until something changes keeps the list current.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Each report carries the line and character the server gave, because the provider reads no file,
	/// and it names the document by the URI the server sent, so a file URI that names another machine is dropped
	/// unless <see cref="FileUriAuthority"/> allows it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A profile that sets <see cref="LanguageServerProfile.DiagnosticMappingPolicy"/> to <see langword="null"/> reports nothing.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The provider keeps the last report of each document until the server replaces it or restarts,
	/// and drops a document's report when the host opens that document, so a list never shows a file twice.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public bool ReportWorkspaceDiagnostics { get; init; }

	/// <summary>
	/// Whether the host carries out the file operations of a workspace edit; defaults to <see langword="false"/>,
	/// which drops such an edit whole.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A server may create, rename and delete files in the edits it returns and in the edits it asks the host to apply.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The setting is what the provider tells a server it supports:
	/// it advertises <c>workspace.workspaceEdit.documentChanges</c>, <c>resourceOperations</c> for create,
	/// rename and delete, and the <c>abort</c> failure handling, under which the host stops at the first step
	/// that fails and keeps the steps before it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Without it the provider advertises none of them, and drops an edit with a file operation
	/// that a server sends anyway, so a host that applies only text never applies half of an edit.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host that sets it applies the edits with <c>WorkspaceEditApplier</c>, which carries out the steps in order,
	/// or with an applier of its own that does the same.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A rename edit and a code action then carry
	/// the operations as <see cref="ResourceOperation"/> steps in <see cref="WorkspaceEdit.Changes"/>, and an edit
	/// the server asks for through <see cref="LanguageServerFeatureProviderHooks.ApplyWorkspaceEditAsync"/> reaches
	/// the hook with them. A file URI of another machine is dropped as <see cref="FileUriAuthority"/> decides.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public bool ApplyResourceOperations { get; init; }

	/// <summary>
	/// Whether the host asks the user before it applies an edit whose change annotations ask for confirmation;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A server
	/// may annotate the changes of the edits it returns and asks the host to apply. The setting is what the provider
	/// tells a server it supports: it advertises <c>workspace.workspaceEdit.documentChanges</c>
	/// and <c>changeAnnotationSupport</c> with <c>groupsOnLabel</c>. Without it the provider advertises
	/// no change annotation, so a server sends none.
	/// </para>
	/// <para>
	/// A host that sets it also sets <c>WorkspaceEditApplierOptions.ConfirmAnnotatedEditAsync</c> on the applier
	/// it applies the edits with, because an applier that has no such hook refuses an edit that needs confirmation.
	/// The edits then carry each annotation in the <see cref="TextEdit.Annotation"/> of a text edit
	/// and the <see cref="ResourceOperation.Annotation"/> of a file operation.
	/// </para>
	/// </remarks>
	public bool ConfirmAnnotatedEdits { get; init; }

	/// <summary>
	/// The debounce, retry and buffer choices of the watcher that follows each workspace root;
	/// defaults to <see cref="FileWatcherOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The options reach the stock watcher the provider creates. A watcher a host supplies through the factory
	/// of the provider keeps its own choices. The provider leaves <see cref="FileWatcherOptions.ReportRenames"/>
	/// off because the protocol has no rename in <c>workspace/didChangeWatchedFiles</c>;
	/// a rename that reaches it anyway, through that option or a watcher of the host, is forwarded as the deletion
	/// of the old path and the creation of the new path.
	/// </remarks>
	public FileWatcherOptions FileWatching
	{
		get => _fileWatching;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_fileWatching = value;
		}
	}

	/// <summary>
	/// How long the provider waits before it starts the watcher of a workspace root again while the folder
	/// does not exist; defaults to 5 seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not greater than zero.</exception>
	/// <remarks>
	/// A root that is missing at start, or deleted later, is reported once through <c>WorkspaceFileWatchFailed</c>
	/// with the code <see cref="ProviderFailureCodes.FileWatchRootUnavailable"/>, and the provider starts its watcher
	/// again on this interval. When a watched root was deleted, the provider compares the files after the folder
	/// reappears with the files the server last knew, so the changes made meanwhile reach the server.
	/// </remarks>
	public TimeSpan MissingRootRetryInterval
	{
		get => _missingRootRetryInterval;
		init
		{
			if (value <= TimeSpan.Zero)
				throw new ArgumentOutOfRangeException(nameof(value), value, "The missing-root retry interval must be greater than zero.");

			_missingRootRetryInterval = value;
		}
	}

	/// <summary>
	/// Names the folder of a workspace root in the workspace folders that the client advertises,
	/// or is <see langword="null"/> to name it after the last segment of its path.
	/// </summary>
	/// <remarks>
	/// The delegate receives the normalized root folder path and returns the display
	/// name a server shows for the folder, such as the name of a project. It runs when the client builds its roots
	/// and when a root is added, and a name that is blank counts as the path's last segment. A server may use the name
	/// in its own messages, and the roots keep their paths whatever the names are. It applies only to a client that the
	/// provider creates; a client that the host built itself takes its own
	/// <see cref="LanguageServerClientOptions.GetWorkspaceFolderName"/>.
	/// </remarks>
	public Func<string, string>? GetWorkspaceFolderName { get; init; }

	/// <summary>The version the provider gives a document it first mirrors to the server; defaults to 1.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is below 1.</exception>
	/// <remarks>
	/// Each change of the document adds 1 to its version, which a server uses to tell the texts of one document apart.
	/// The version zero is reserved to mean that no version is known, so the first version is at least 1.
	/// </remarks>
	public int InitialDocumentVersion
	{
		get => _initialDocumentVersion;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_initialDocumentVersion = value;
		}
	}

	/// <summary>
	/// Resolves the document identity of a collaborator that takes the options as an optional argument.
	/// </summary>
	/// <param name="options">The provider options, or <see langword="null"/> for <see cref="Default"/>.</param>
	/// <returns>
	/// The document identity of <paramref name="options"/>, or of <see cref="Default"/>
	/// when it is <see langword="null"/>.
	/// </returns>
	internal static DocumentIdentityPolicy GetIdentityPolicy(LanguageServerFeatureProviderOptions? options) => (options ?? Default).IdentityPolicy;
}
