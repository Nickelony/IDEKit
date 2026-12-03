using System.IO.Pipes;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Serves the requests to close that a later process sends over the close pipe of an application, one at a time.
/// </summary>
/// <remarks>
/// <para>
/// The handler may wait for the user, so the listener does not bound the time it takes; the requester bounds
/// its own wait. A requester that ends the connection while the handler waits receives nothing, and an agreement
/// that nobody received does not end the application.
/// </para>
/// <para>
/// The close pipe is a pipe of its own, so a hand-over of a command line never waits behind a user who decides.
/// </para>
/// </remarks>
internal sealed class CloseRequestServer(
	string pipeName,
	Func<string?, CancellationToken, Task<SingleInstanceCloseDecision>> handleCloseRequestAsync,
	IUiDispatcher? dispatcher,
	Action<Exception> reportFault
)
{
	private static readonly TimeSpan s_readTimeout = TimeSpan.FromSeconds(5);

	// A prompt client reads the answer and closes its end at once, so this bound only ends the wait for a client that does not.
	private static readonly TimeSpan s_closeTimeout = TimeSpan.FromSeconds(2);

	internal async Task ListenAsync(NamedPipeServerStream firstServer, CancellationToken cancellationToken)
	{
		NamedPipeServerStream server = firstServer;

		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
				await ServeAsync(server, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The gate is being disposed, which is the one way the loop ends.
			}
			catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
			{
				reportFault(exception);
			}
			finally
			{
				await server.DisposeAsync().ConfigureAwait(false);
			}

			if (cancellationToken.IsCancellationRequested)
				return;

			try
			{
				server = UserPipeOperations.CreateServer(pipeName, isFirstInstance: false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				reportFault(exception);
				return;
			}
		}

		await server.DisposeAsync().ConfigureAwait(false);
	}

	private async Task ServeAsync(NamedPipeServerStream server, CancellationToken cancellationToken)
	{
		string? reason;

		using (var readBound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
		{
			readBound.CancelAfter(s_readTimeout);
			reason = await CloseRequestCodec.ReadRequestAsync(server, readBound.Token).ConfigureAwait(false);
		}

		if (reason is null)
			return;

		SingleInstanceCloseDecision decision = await DecideAsync(reason, cancellationToken).ConfigureAwait(false);

		await CloseRequestCodec
			.WriteAnswerAsync(
				stream: server,
				status: decision.Agreed ? CloseRequestCodec.AgreedStatus : CloseRequestCodec.RefusedStatus,
				reason: decision.Reason,
				cancellationToken
			)
			.ConfigureAwait(false);

		// A Windows server that closes its end discards what the client has not read yet, so it waits until the client has read the answer.
		if (OperatingSystem.IsWindows())
			await WaitForClientToCloseAsync(server, cancellationToken).ConfigureAwait(false);

		if (decision.Exit is { } exit)
			RunExit(exit);
	}

	// An application that cannot say whether it is safe to end is not ended: a handler that throws refuses.
	private async Task<SingleInstanceCloseDecision> DecideAsync(string reason, CancellationToken cancellationToken)
	{
		try
		{
			if (dispatcher is null)
				return await handleCloseRequestAsync(reason, cancellationToken).ConfigureAwait(false);

			var decided = new TaskCompletionSource<SingleInstanceCloseDecision>(TaskCreationOptions.RunContinuationsAsynchronously);

			dispatcher.Post(async () =>
			{
				try
				{
					decided.TrySetResult(await handleCloseRequestAsync(reason, cancellationToken).ConfigureAwait(false));
				}
				catch (Exception exception)
				{
					decided.TrySetException(exception);
				}
			});

			return await decided.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			reportFault(exception);
			return SingleInstanceCloseDecision.Refuse(exception.Message);
		}
	}

	private void RunExit(Action exit)
	{
		if (dispatcher is { } uiDispatcher)
			uiDispatcher.Post(() => CallbackContainment.TryRun(exit, reportFault));
		else
			_ = Task.Run(() => CallbackContainment.TryRun(exit, reportFault));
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
			// The client closed its end after it read the answer.
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The bound ended the wait, and the client has the answer or is gone.
		}
	}
}
