using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Text;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Lets one instance of an application own a name, and lets every later instance hand its command line to the owner.
/// </summary>
/// <remarks>
/// <para>
/// The owner holds a per-user lock file and a per-user pipe, so the gate works on Windows, Linux and macOS alike,
/// where a window message would not. The operating system releases the lock when the owner exits or crashes, so a stale
/// lock never keeps the next start out. A later instance calls <see cref="SendAsync"/> and then exits.
/// </para>
/// <para>
/// The lock file lives in a folder of the user that nobody else enters: below the runtime folder
/// of the user (<c>XDG_RUNTIME_DIR</c>) when there is one, and otherwise below the local application data folder.
/// On Unix the folder and the file are readable by their owner alone, and one that another user owns is refused.
/// </para>
/// <para>
/// The pipe admits the current user alone, as <see cref="UserPipeOperations"/> says, and the owner reads one bounded
/// message per connection, so a peer that sends garbage costs one refused message. Another user on the same machine
/// has a pipe and a lock of its own.
/// </para>
/// </remarks>
public sealed class SingleInstanceGate : IDisposable
{
	private const string PipePrefix = "nsi";
	private const string ClosePipePrefix = "ncl";

	private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(5);

	// A prompt client reads the one-byte acknowledgment and closes its end at once, so this bound only ends the wait for a client that does not.
	private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(2);

	private readonly object _handlerGate = new();
	private readonly string _pipeName;
	private readonly FileStream _lock;
	private readonly CancellationTokenSource _listening = new();
	private readonly Task _listener;
	private readonly Task? _closeListener;
	private readonly Action<IReadOnlyList<string>>? _handleArguments;
	private readonly IUiDispatcher? _dispatcher;
	private readonly Action<Exception> _reportFault;

	private Task _handlers = Task.CompletedTask;
	private int _isDisposed;

	private SingleInstanceGate(
		string pipeName,
		FileStream lockFile,
		NamedPipeServerStream firstServer,
		Action<IReadOnlyList<string>>? handleArguments,
		IUiDispatcher? dispatcher,
		Action<Exception>? reportFault,
		CloseRequestServer? closeListener,
		NamedPipeServerStream? firstCloseServer
	)
	{
		_pipeName = pipeName;
		_lock = lockFile;
		_handleArguments = handleArguments;
		_dispatcher = dispatcher;
		_reportFault = reportFault ?? (static _ => { });

		CancellationToken cancellationToken = _listening.Token;
		_listener = Task.Run(() => ListenAsync(firstServer, cancellationToken));

		if (closeListener is not null && firstCloseServer is not null)
			_closeListener = Task.Run(() => closeListener.ListenAsync(firstCloseServer, cancellationToken));
	}

	internal static string PipeNameOf(string appName) => UserPipeOperations.PipeName(PipePrefix, appName);

	internal static string ClosePipeNameOf(string appName) => UserPipeOperations.PipeName(ClosePipePrefix, appName);

	/// <summary>The most arguments that one hand-over carries.</summary>
	public static int MaxArguments => SingleInstanceMessageCodec.MaxArguments;

	/// <summary>The most bytes that one argument holds once it is encoded as UTF-8.</summary>
	public static int MaxArgumentBytes => SingleInstanceMessageCodec.MaxArgumentBytes;

	/// <summary>Takes the name for this instance when no other instance of the current user owns it.</summary>
	/// <param name="appName">
	/// The name of the application, which follows the rules of <see cref="UserPipeOperations.ValidateName"/>.
	/// </param>
	/// <param name="gate">
	/// The gate of the owner, which the caller disposes when the application exits; otherwise, <see langword="null"/>.
	/// </param>
	/// <param name="handleArguments">
	/// Receives the command line of each later instance,
	/// or <see langword="null"/> to ignore them. An exception it throws goes to <paramref name="reportFault"/>.
	/// </param>
	/// <param name="dispatcher">
	/// The dispatcher that runs <paramref name="handleArguments"/> and <paramref name="handleCloseRequestAsync"/>,
	/// or <see langword="null"/> for a thread-pool thread.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of <paramref name="handleArguments"/> and <paramref name="handleCloseRequestAsync"/>
	/// and the I/O fault of a connection, or <see langword="null"/> to drop them.
	/// </param>
	/// <param name="handleCloseRequestAsync">
	/// Answers a request of <see cref="SingleInstanceCloser"/> to close, or <see langword="null"/> for an application
	/// that does not listen for such requests. The handler saves the work or asks the user,
	/// and answers <see cref="SingleInstanceCloseDecision.Agree"/> with the action that ends the application,
	/// or <see cref="SingleInstanceCloseDecision.Refuse"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when this instance is the owner; otherwise, <see langword="false"/>, and the instance
	/// hands its command line over with <see cref="SendAsync(string, IReadOnlyList{string}, CancellationToken)"/>
	/// and exits.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="appName"/> breaks the rules of <see cref="UserPipeOperations.ValidateName"/>.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The instance lock cannot be taken, for one of these reasons:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The user has neither a local application data folder nor, outside Windows, a runtime folder.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The lock folder cannot be created, or the lock file cannot be opened by the current user.
	/// </description>
	/// </item>
	/// <item><description>Another user owns the lock folder or the lock file.</description></item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// <para>
	/// The owner listens before this call returns, so a later instance that starts at once finds it.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// Both handlers run on the dispatcher thread when there is a dispatcher, and on a thread-pool thread otherwise.
	/// </description>
	/// </item>
	/// <item><description>A hand-over of a command line does not wait for either handler.</description></item>
	/// <item>
	/// <description>
	/// The argument handler runs once per message, in the order of the messages, and never twice at once.
	/// </description>
	/// </item>
	/// <item>
	/// <description>The close handler runs one request at a time, and may take as long as the user does.</description>
	/// </item>
	/// <item>
	/// <description>
	/// The close handler receives an empty reason when the requester gave none, and its token is canceled when the gate
	/// is disposed.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public static bool TryAcquire(
		string appName,
		[NotNullWhen(true)] out SingleInstanceGate? gate,
		Action<IReadOnlyList<string>>? handleArguments = null,
		IUiDispatcher? dispatcher = null,
		Action<Exception>? reportFault = null,
		Func<string?, CancellationToken, Task<SingleInstanceCloseDecision>>? handleCloseRequestAsync = null
	)
	{
		ArgumentNullException.ThrowIfNull(appName);

		gate = null;

		UserPipeOperations.ValidateName(appName, nameof(appName));

		string pipeName = UserPipeOperations.PipeName(PipePrefix, appName);
		FileStream? lockFile = InstanceLockFolder.OpenLock(pipeName);

		if (lockFile is null)
			return false;

		NamedPipeServerStream? firstServer = null;
		NamedPipeServerStream? firstCloseServer = null;

		try
		{
			firstServer = UserPipeOperations.CreateServer(pipeName, isFirstInstance: true);
			CloseRequestServer? closeListener = null;

			if (handleCloseRequestAsync is not null)
			{
				string closePipeName = ClosePipeNameOf(appName);

				firstCloseServer = UserPipeOperations.CreateServer(closePipeName, isFirstInstance: true);

				closeListener = new CloseRequestServer(
					pipeName: closePipeName,
					handleCloseRequestAsync: handleCloseRequestAsync,
					dispatcher,
					reportFault: reportFault ?? (static _ => { })
				);
			}

			gate = new SingleInstanceGate(pipeName, lockFile, firstServer, handleArguments, dispatcher, reportFault, closeListener, firstCloseServer);

			return true;
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
		{
			// A process that holds no lock of this user already serves the pipe name, such as a process of another user that took the name first,
			// so this instance is not the owner, and a hand-over then reports the pipe as held by another owner.
			firstServer?.Dispose();
			firstCloseServer?.Dispose();
			lockFile.Dispose();

			return false;
		}
	}

	/// <summary>Hands a command line to the owner of a name and waits for its acknowledgment.</summary>
	/// <param name="appName">The name of the application, as given to <see cref="TryAcquire"/>.</param>
	/// <param name="arguments">The command line of this instance.</param>
	/// <param name="cancellationToken">A token that can cancel the hand-over.</param>
	/// <returns>How the hand-over ended. The task never faults for an I/O failure of the pipe.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="arguments"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="appName"/> breaks the rules of <see cref="UserPipeOperations.ValidateName"/>,
	/// <paramref name="arguments"/> holds more than <see cref="MaxArguments"/> arguments, or one of them holds
	/// more than <see cref="MaxArgumentBytes"/> bytes.
	/// </exception>
	/// <remarks>
	/// A hand-over that finds no owner, or gets no acknowledgment, within five seconds ends as
	/// <see cref="SingleInstanceSendOutcome.Unavailable"/>, and the later instance may then call
	/// <see cref="TryAcquire"/> again to become the owner. A pipe of the name that belongs to another user or to an
	/// elevated process, or a pipe that a process of lower integrity serves, ends as
	/// <see cref="SingleInstanceSendOutcome.HeldByAnotherOwner"/>, which no owner of this user causes, so the instance
	/// can start without the gate. A server whose integrity cannot be read, because it hung up as the hand-over
	/// connected, ends as <see cref="SingleInstanceSendOutcome.Failed"/>. The hand-over writes nothing to either
	/// pipe.
	/// </remarks>
	public static async Task<SingleInstanceSendOutcome> SendAsync(
		string appName,
		IReadOnlyList<string> arguments,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		UserPipeOperations.ValidateName(appName, nameof(appName));
		ValidateBounds(arguments);

		using NamedPipeClientStream client = UserPipeOperations.CreateClient(UserPipeOperations.PipeName(PipePrefix, appName));

		try
		{
			await client.ConnectAsync((int)s_connectTimeout.TotalMilliseconds, cancellationToken).ConfigureAwait(false);

			// The arguments can name files, and a process of low integrity can serve the name while no instance runs, so the label of the server
			// is checked before anything is written. A server whose label cannot be read, such as one that hung up, is no owner to hand over
			// to, but it is not a pipe of another owner either, so it ends the hand-over as a failure.
			try
			{
				UserPipeOperations.VerifyServer(client);
			}
			catch (UnauthorizedAccessException exception) when (exception.InnerException is not null)
			{
				return SingleInstanceSendOutcome.Failed;
			}

			await SingleInstanceMessageCodec.WriteAsync(client, arguments, cancellationToken).ConfigureAwait(false);

			byte[] acknowledgment = new byte[1];

			// A timer bounds the wait and not the token of the read alone, so an owner that accepted the connection and never answers cannot
			// hold a later instance past the timeout.
			int read = await client
				.ReadAsync(acknowledgment, cancellationToken)
				.AsTask()
				.WaitAsync(s_connectTimeout, cancellationToken)
				.ConfigureAwait(false);

			return read == 1 ? SingleInstanceSendOutcome.Delivered : SingleInstanceSendOutcome.Failed;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return SingleInstanceSendOutcome.Canceled;
		}
		catch (UnauthorizedAccessException)
		{
			return SingleInstanceSendOutcome.HeldByAnotherOwner;
		}
		catch (TimeoutException)
		{
			return SingleInstanceSendOutcome.Unavailable;
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException or InvalidOperationException)
		{
			return SingleInstanceSendOutcome.Failed;
		}
	}

	/// <summary>Releases the name, which lets the next start become the owner, and stops listening.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) != 0)
			return;

		CallbackContainment.TryCancel(_listening, _reportFault);

		try
		{
			Task.WaitAll([_listener, _closeListener ?? Task.CompletedTask], TimeSpan.FromSeconds(1));
		}
		catch (AggregateException)
		{
			// The listener contains its own faults, and one that escapes is a fault of the shutdown, which has nowhere to report to.
		}

		_listening.Dispose();
		_lock.Dispose();
	}

	private static void ValidateBounds(IReadOnlyList<string> arguments)
	{
		if (arguments.Count > MaxArguments)
			throw new ArgumentException($"A hand-over carries at most {MaxArguments} arguments.", nameof(arguments));

		if (arguments.Any(argument => Encoding.UTF8.GetByteCount(argument) > MaxArgumentBytes))
			throw new ArgumentException($"An argument holds at most {MaxArgumentBytes} bytes.", nameof(arguments));
	}

	private async Task ListenAsync(NamedPipeServerStream firstServer, CancellationToken cancellationToken)
	{
		NamedPipeServerStream server = firstServer;

		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
				await ReceiveAsync(server, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The gate is being disposed, which is the one way the loop ends.
			}
			catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
			{
				_reportFault(exception);
			}
			finally
			{
				await server.DisposeAsync().ConfigureAwait(false);
			}

			if (cancellationToken.IsCancellationRequested)
				return;

			try
			{
				server = UserPipeOperations.CreateServer(_pipeName, isFirstInstance: false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				_reportFault(exception);
				return;
			}
		}

		// The gate was disposed before this server accepted anyone, and a server left open would keep answering connections that nobody reads.
		await server.DisposeAsync().ConfigureAwait(false);
	}

	private async Task ReceiveAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
	{
		using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(s_connectTimeout);

		string[]? arguments = await SingleInstanceMessageCodec.ReadAsync(server, timeout.Token).ConfigureAwait(false);

		if (arguments is null)
			return;

		Handle(arguments);

		await server.WriteAsync(new byte[] { 1 }, timeout.Token).ConfigureAwait(false);
		await server.FlushAsync(timeout.Token).ConfigureAwait(false);

		// A Windows server that closes its end discards what the client has not read yet, so it waits until the client has read the
		// acknowledgment and closed its end, which a read of the server end reports. A client that does not close is dropped after a bound.
		if (OperatingSystem.IsWindows())
			await WaitForClientToCloseAsync(server, cancellationToken).ConfigureAwait(false);
	}

	private static async Task WaitForClientToCloseAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
	{
		using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bound.CancelAfter(s_closeTimeout);

		try
		{
			await server.ReadAsync(new byte[1], bound.Token).ConfigureAwait(false);
		}
		catch (IOException)
		{
			// The client closed its end after it read the acknowledgment.
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The bound ended the wait, and the client has the acknowledgment or is gone.
		}
	}

	// The acknowledgment confirms that the message arrived and its handler is queued, so a slow handler never turns a delivered hand-over into
	// an unavailable owner. Handlers run one at a time, in the order of the messages.
	private void Handle(string[] arguments)
	{
		if (_handleArguments is not { } handle)
			return;

		if (_dispatcher is { } dispatcher)
		{
			dispatcher.Post(() => CallbackContainment.TryRun(() => handle(arguments), _reportFault));
			return;
		}

		lock (_handlerGate)
		{
			_handlers = _handlers.ContinueWith(
				continuationAction: _ =>
				{
					if (Volatile.Read(ref _isDisposed) == 0)
						CallbackContainment.TryRun(() => handle(arguments), _reportFault);
				},

				cancellationToken: CancellationToken.None,
				continuationOptions: TaskContinuationOptions.None,
				scheduler: TaskScheduler.Default
			);
		}
	}
}
