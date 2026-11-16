using System.Diagnostics;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Connects to a language server by launching it as a child process and speaking the protocol over its standard input
/// and output streams.
/// </summary>
/// <remarks>
/// <para>
/// On Windows the child is additionally bound to the host process through a job object as a best-effort guarantee
/// that it cannot outlive a crashed host, and the transport logs a failure to bind it at the debug level.
/// </para>
/// <para>
/// The instance holds only its launch settings, so one instance can serve any number of clients, and every connect
/// launches a new process.
/// </para>
/// </remarks>
public sealed class StdioLanguageServerTransport : ILanguageServerTransport
{
	private readonly string _serverExecutablePath;
	private readonly LanguageServerLaunchOptions _options;

	/// <param name="serverExecutablePath">The language-server executable path.</param>
	/// <param name="options">
	/// The launch settings, or <see langword="null"/> for <see cref="LanguageServerLaunchOptions.Default"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="serverExecutablePath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="serverExecutablePath"/> is empty or whitespace-only.
	/// </exception>
	public StdioLanguageServerTransport(string serverExecutablePath, LanguageServerLaunchOptions? options = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(serverExecutablePath);

		_serverExecutablePath = serverExecutablePath;
		_options = options ?? LanguageServerLaunchOptions.Default;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the server process is launched.
	/// </exception>
	/// <exception cref="InvalidOperationException">The server process could not be started.</exception>
	/// <exception cref="System.ComponentModel.Win32Exception">
	/// The operating system could not launch the executable, for example because it does not exist or the caller
	/// may not run it, or because the working directory does not exist.
	/// </exception>
	/// <remarks>
	/// Each call resolves the working directory and invokes the guard factory of the options. An exception thrown
	/// while launching the process propagates after the process object is disposed.
	/// </remarks>
	public Task<ILanguageServerConnection> ConnectAsync(LanguageServerConnectRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		cancellationToken.ThrowIfCancellationRequested();

		Process process = ServerProcessLauncher.Start(_serverExecutablePath, _options, request.Logger);

		return Task.FromResult<ILanguageServerConnection>(new StdioLanguageServerConnection(process));
	}

	/// <summary>Names the transport and its executable, which the client's startup-failure log reports.</summary>
	/// <returns>The description, for example <c>stdio 'C:\Tools\server.exe'</c>.</returns>
	public override string ToString() => $"stdio '{_serverExecutablePath}'";

	/// <summary>Owns the spawned server process and the standard streams of one stdio transport connection.</summary>
	private sealed class StdioLanguageServerConnection : ILanguageServerConnection
	{
		/// <param name="process">The started language-server process.</param>
		internal StdioLanguageServerConnection(Process process)
		{
			Process = process;
			ReadStream = process.StandardOutput.BaseStream;
			WriteStream = process.StandardInput.BaseStream;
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
			Release();
			return ValueTask.CompletedTask;
		}

		/// <summary>
		/// Releases the streams and the process, each independently, so one failed disposal cannot skip the others.
		/// </summary>
		/// <remarks>
		/// The client's background read loops depend on the streams and the process being released
		/// even when one disposal throws.
		/// </remarks>
		internal void Release()
		{
			DisposeIgnoringFailure(WriteStream);
			DisposeIgnoringFailure(ReadStream);
			DisposeIgnoringFailure(Process);
		}

		private static void DisposeIgnoringFailure(IDisposable? resource)
		{
			try
			{
				resource?.Dispose();
			}
			catch (Exception)
			{
				// A resource that fails to dispose leaves nothing to act on, the connection holds no logger, and the other resources are
				// released regardless.
			}
		}
	}
}
