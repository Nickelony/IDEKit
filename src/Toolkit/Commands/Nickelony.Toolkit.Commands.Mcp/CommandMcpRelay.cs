using System.IO.Pipes;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>
/// Connects the standard input and output of a process to the agent bridge of a running application, so an agent
/// that starts the process talks to the application.
/// </summary>
/// <remarks>
/// An agent starts an MCP server as a process and speaks to it over standard input and output, and a running
/// desktop application cannot be started that way. The host's own executable bridges the gap: its entry point
/// calls <see cref="RunAsync(string, CancellationToken)"/> before it creates any window when it is started with a flag,
/// such as <c>--mcp-relay</c>, and the agent's configuration names the executable and the flag.
/// </remarks>
public static class CommandMcpRelay
{
	private const int BufferSize = 16 * 1024;

	private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(5);

	/// <summary>
	/// Copies standard input to the bridge of the application and its answers to standard output,
	/// until either side ends.
	/// </summary>
	/// <param name="name">The name that the application gave to <see cref="CommandMcpServer.Start"/>.</param>
	/// <param name="cancellationToken">A token that can cancel the relay.</param>
	/// <returns>
	/// <c>0</c> when the agent closed its input or the token was canceled; otherwise, <c>1</c> after a sentence
	/// on standard error that says why.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> is <see langword="null"/>, empty, too long or holds another character.
	/// </exception>
	/// <remarks>
	/// The relay waits a few seconds for the application to listen, and it writes nothing to standard output
	/// except what the application sends.
	/// </remarks>
	public static async Task<int> RunAsync(string name, CancellationToken cancellationToken = default)
	{
		UserPipeOperations.ValidateName(name, nameof(name));

		using Stream input = Console.OpenStandardInput();
		using Stream output = Console.OpenStandardOutput();

		return await RunAsync(name, input, output, error: Console.Error, connectTimeout: s_connectTimeout, cancellationToken).ConfigureAwait(false);
	}

	internal static Task<int> RunAsync(
		string name,
		Stream input,
		Stream output,
		TextWriter error,
		TimeSpan connectTimeout,
		CancellationToken cancellationToken
	)
		=> RunAsync(name, input, output, error, connectTimeout, ConnectAndVerifyAsync, cancellationToken);

	// The connect is a parameter so a test can end it at the points where a server that hangs up fails it, which the timing of a real server
	// reaches only by chance.
	internal static async Task<int> RunAsync(
		string name,
		Stream input,
		Stream output,
		TextWriter error,
		TimeSpan connectTimeout,
		Func<NamedPipeClientStream, TimeSpan, CancellationToken, Task> connectAsync,
		CancellationToken cancellationToken
	)
	{
		using NamedPipeClientStream pipe = UserPipeOperations.CreateClient(CommandMcpPipe.PipeName(name));

		try
		{
			await connectAsync(pipe, connectTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return 0;
		}
		catch (TimeoutException)
		{
			await error
				.WriteLineAsync(
					$"Cannot reach the agent bridge '{name}'. The application is not running, its agent bridge is off, or every connection is in use."
				)
				.ConfigureAwait(false);

			return 1;
		}
		catch (UnauthorizedAccessException exception) when (exception.InnerException is null)
		{
			await error
				.WriteLineAsync($"Cannot connect to the agent bridge '{name}', because its pipe is not open to the current user or is served by a process of lower integrity.")
				.ConfigureAwait(false);

			return 1;
		}
		catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException)
		{
			// The server hung up the pipe while the connection was being checked.
			await error.WriteLineAsync($"Cannot connect to the agent bridge '{name}', because it closed the connection at once.").ConfigureAwait(false);

			return 1;
		}

		using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

		Task toApplication = CopyAsync(input, pipe, stop.Token);
		Task toAgent = CopyAsync(pipe, output, stop.Token);

		Task ended = await Task.WhenAny(toApplication, toAgent).ConfigureAwait(false);

		// Closing the pipe unblocks a copy that waits on it, and a copy that waits on standard input ends with the process.
		await stop.CancelAsync().ConfigureAwait(false);

		if (ended == toApplication || cancellationToken.IsCancellationRequested)
			return 0;

		await error.WriteLineAsync($"The application closed the agent bridge '{name}'.").ConfigureAwait(false);

		return 1;
	}

	private static async Task ConnectAndVerifyAsync(NamedPipeClientStream pipe, TimeSpan connectTimeout, CancellationToken cancellationToken)
	{
		await pipe.ConnectAsync((int)connectTimeout.TotalMilliseconds, cancellationToken).ConfigureAwait(false);

		// A process of low integrity can serve the name while the bridge is off, and its owner is the current user, so the label tells it apart.
		UserPipeOperations.VerifyServer(pipe);
	}

	private static async Task CopyAsync(Stream source, Stream destination, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[BufferSize];

		try
		{
			while (true)
			{
				int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

				if (read == 0)
					return;

				await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
		{
			// A closed pipe or a canceled relay ends the copy, and the caller reads which side ended first.
		}
	}
}
