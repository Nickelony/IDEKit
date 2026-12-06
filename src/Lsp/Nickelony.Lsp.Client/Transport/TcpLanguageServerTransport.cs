using System.Diagnostics;
using System.Net.Sockets;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Connects to a language server over TCP, either one that already listens or one the transport starts.
/// </summary>
/// <remarks>
/// <para>
/// The protocol runs over the socket as it runs over the standard streams
/// of <see cref="StdioLanguageServerTransport"/>.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A server that the transport starts gets the same <see cref="LanguageServerLaunchOptions"/>, so its arguments
/// name the port. The client reads its standard error, ends the process with the connection, and treats an unexpected
/// exit as a lost connection. The transport discards its standard output.
/// </description>
/// </item>
/// <item>
/// <description>
/// A server that the transport attaches to has no process, so the end of the stream ends the connection.
/// Teardown sends <c>shutdown</c> and <c>exit</c>, then closes the socket without ending a process that the transport
/// did not start.
/// </description>
/// </item>
/// </list>
/// <para>
/// The instance holds only its settings, so one instance serves any number of clients. Each connect opens a new socket,
/// and starts a new process when the transport starts the server.
/// </para>
/// </remarks>
public sealed class TcpLanguageServerTransport : ILanguageServerTransport
{
	private const int MaxPort = 65535;

	private static readonly TimeSpan s_connectRetryInterval = TimeSpan.FromMilliseconds(100.0);

	private readonly string? _serverExecutablePath;
	private readonly LanguageServerLaunchOptions _launch;
	private readonly int _port;
	private readonly TcpLanguageServerTransportOptions _options;
	private readonly TimeProvider _timeProvider;

	private TcpLanguageServerTransport(
		string? serverExecutablePath,
		int port,
		LanguageServerLaunchOptions launch,
		TcpLanguageServerTransportOptions? options,
		TimeProvider timeProvider
	)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(port, MaxPort);

		_serverExecutablePath = serverExecutablePath;
		_launch = launch;
		_port = port;
		_options = options ?? TcpLanguageServerTransportOptions.Default;
		_timeProvider = timeProvider;
	}

	/// <summary>Creates a transport that attaches to a server that already listens.</summary>
	/// <param name="port">The port the server listens on.</param>
	/// <param name="options">
	/// The connection settings, or <see langword="null"/> for <see cref="TcpLanguageServerTransportOptions.Default"/>.
	/// </param>
	/// <returns>The transport.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="port"/> is outside 1 to 65535.</exception>
	public static TcpLanguageServerTransport Attach(int port, TcpLanguageServerTransportOptions? options = null) =>
		new(serverExecutablePath: null, port, launch: LanguageServerLaunchOptions.Default, options, timeProvider: TimeProvider.System);

	/// <summary>
	/// Creates a transport that starts a server which listens on a port, and attaches to it once it does.
	/// </summary>
	/// <param name="serverExecutablePath">The language-server executable path.</param>
	/// <param name="port">
	/// The port the server listens on, which its arguments in <paramref name="launch"/> name.
	/// </param>
	/// <param name="launch">
	/// The launch settings, or <see langword="null"/> for <see cref="LanguageServerLaunchOptions.Default"/>.
	/// </param>
	/// <param name="options">
	/// The connection settings, or <see langword="null"/> for <see cref="TcpLanguageServerTransportOptions.Default"/>.
	/// </param>
	/// <returns>The transport.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="serverExecutablePath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="serverExecutablePath"/> is empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="port"/> is outside 1 to 65535.</exception>
	public static TcpLanguageServerTransport Launch(
		string serverExecutablePath,
		int port,
		LanguageServerLaunchOptions? launch = null,
		TcpLanguageServerTransportOptions? options = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(serverExecutablePath);

		return new TcpLanguageServerTransport(
			serverExecutablePath,
			port,
			launch: launch ?? LanguageServerLaunchOptions.Default,
			options,
			timeProvider: TimeProvider.System
		);
	}

	/// <summary>
	/// Creates a transport on the supplied clock, so a test lets the listen timeout pass without waiting.
	/// </summary>
	internal static TcpLanguageServerTransport Create(
		string? serverExecutablePath,
		int port,
		LanguageServerLaunchOptions? launch,
		TcpLanguageServerTransportOptions? options,
		TimeProvider timeProvider
	)
	{
		return new(serverExecutablePath, port, launch: launch ?? LanguageServerLaunchOptions.Default, options, timeProvider);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	/// <exception cref="SocketException">The server refused the connection, or the host cannot be reached.</exception>
	/// <exception cref="TimeoutException">
	/// A server that the transport started did not listen within the listen timeout.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The server process could not be started, or it exited before it listened.
	/// </exception>
	/// <exception cref="System.ComponentModel.Win32Exception">
	/// The operating system could not launch the executable, for example because it does not exist or the working
	/// directory does not exist.
	/// </exception>
	/// <remarks>
	/// A failed or canceled attempt ends a process the transport started and closes its socket, so nothing outlives
	/// the exception.
	/// </remarks>
	public async Task<ILanguageServerConnection> ConnectAsync(LanguageServerConnectRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		cancellationToken.ThrowIfCancellationRequested();

		Process? process = _serverExecutablePath is null ? null : ServerProcessLauncher.Start(_serverExecutablePath, _launch, request.Logger);

		try
		{
			if (process is not null)
				_ = DiscardStandardOutputAsync(process);

			TcpClient client = await ConnectClientAsync(process, request.Logger, cancellationToken).ConfigureAwait(false);

			return new TcpLanguageServerConnection(client, process);
		}
		catch
		{
			if (process is not null)
				ServerProcessLauncher.Kill(process);

			throw;
		}
	}

	/// <summary>Names the transport and where it connects, which the client's startup-failure log reports.</summary>
	/// <returns>
	/// The description, for example <c>tcp 127.0.0.1:6008</c>, followed by the executable when the transport starts
	/// the server.
	/// </returns>
	public override string ToString() =>
		_serverExecutablePath is null ? $"tcp {_options.Host}:{_port}" : $"tcp {_options.Host}:{_port} started from '{_serverExecutablePath}'";

	// The protocol runs over the socket, so what the server prints on its standard output is no message. The pipe is still emptied, because a
	// server that fills it would block on its next write.
	private static async Task DiscardStandardOutputAsync(Process process)
	{
		try
		{
			await process.StandardOutput.BaseStream.CopyToAsync(Stream.Null).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The pipe closes when the process exits or the connection releases it, which ends the copy.
		}
	}

	private async Task<TcpClient> ConnectClientAsync(Process? startedProcess, ILogger logger, CancellationToken cancellationToken)
	{
		// A server that is already running either listens or does not, so one attempt answers it.
		if (startedProcess is null)
			return await ConnectOnceAsync(cancellationToken).ConfigureAwait(false);

		// The wait is measured as elapsed time, because a deadline timestamp overflows for a timeout near TimeSpan.MaxValue.
		long start = _timeProvider.GetTimestamp();

		while (true)
		{
			try
			{
				return await ConnectOnceAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (SocketException exception)
			{
				if (startedProcess.HasExited)
				{
					throw new InvalidOperationException(
						$"The language server process exited with code {startedProcess.ExitCode} before it listened on {_options.Host}:{_port}.",
						exception
					);
				}

				if (_timeProvider.GetElapsedTime(start) >= _options.ListenTimeout)
				{
					throw new TimeoutException(
						$"The language server did not listen on {_options.Host}:{_port} within {_options.ListenTimeout}.",
						exception
					);
				}

				logger.LogDebug("The language server does not listen on {Host}:{Port} yet; retrying.", _options.Host, _port);
			}

			await Task.Delay(s_connectRetryInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<TcpClient> ConnectOnceAsync(CancellationToken cancellationToken)
	{
		var client = new TcpClient { NoDelay = true };

		try
		{
			await client.ConnectAsync(_options.Host, _port, cancellationToken).ConfigureAwait(false);
			return client;
		}
		catch
		{
			client.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Owns the socket, and the process when the transport started the server, of one TCP connection.
	/// </summary>
	private sealed class TcpLanguageServerConnection : ILanguageServerConnection
	{
		private readonly TcpClient _client;

		/// <param name="client">The connected socket.</param>
		/// <param name="process">
		/// The server process the transport started, or <see langword="null"/> for a server it attached to.
		/// </param>
		internal TcpLanguageServerConnection(TcpClient client, Process? process)
		{
			_client = client;
			Process = process;

			NetworkStream stream = client.GetStream();

			ReadStream = stream;
			WriteStream = stream;
		}

		/// <inheritdoc/>
		public Stream ReadStream { get; }

		/// <inheritdoc/>
		public Stream WriteStream { get; }

		/// <inheritdoc/>
		public Process? Process { get; }

		/// <inheritdoc/>
		public ValueTask DisposeAsync()
		{
			// Each resource is released on its own, so one failed disposal cannot skip the other and strand the read loops of the client.
			DisposeIgnoringFailure(_client);
			DisposeIgnoringFailure(Process);

			return ValueTask.CompletedTask;
		}

		private static void DisposeIgnoringFailure(IDisposable? resource)
		{
			try
			{
				resource?.Dispose();
			}
			catch (Exception)
			{
				// A resource that fails to dispose leaves nothing to act on, the connection holds no logger, and the other resource is released regardless.
			}
		}
	}
}
