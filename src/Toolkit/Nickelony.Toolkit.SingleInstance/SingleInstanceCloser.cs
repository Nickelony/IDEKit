using System.IO.Pipes;
using Nickelony.Toolkit.UserPipes;

namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// Asks the running applications of an install to save or ask their users and exit, and reports which of them refused.
/// </summary>
/// <remarks>
/// <para>
/// An update that replaces the files of an install must not end the processes that run
/// from them without a word, because an editor with unsaved work would lose it. The closer asks each application,
/// by the name it gave to <see cref="SingleInstanceGate.Acquire"/>, all at once, so their users answer side by side.
/// An application answers through its handler after it saved its work or asked its user, and an agreement runs its exit
/// action once the answer has left.
/// </para>
/// <para>
/// A host replaces
/// the files only when <see cref="SingleInstanceCloseResult.CanProceed"/> holds. Otherwise, it names the applications
/// in <see cref="SingleInstanceCloseResult.Refusals"/> and <see cref="SingleInstanceCloseResult.StillOpen"/>
/// to its user and leaves the install unchanged. An application that owns its name and listens for no request
/// ends as <see cref="SingleInstanceCloseOutcome.Unreachable"/>, and the host decides whether to end it by force.
/// </para>
/// </remarks>
public static class SingleInstanceCloser
{
	private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan s_exitPollInterval = TimeSpan.FromMilliseconds(100);

	/// <summary>Asks every application of the request to close, and waits for the ones that agree to exit.</summary>
	/// <param name="request">The applications and the time each may take.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the request; the applications that were not answered
	/// by then report <see cref="SingleInstanceCloseOutcome.Canceled"/>.
	/// </param>
	/// <returns>
	/// One answer for each application, in the order of the request. The task never faults for an I/O failure.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its names are <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The request names no application, or a name breaks the rules of <see cref="UserPipeOperations.ValidateName"/>.
	/// </exception>
	public static async Task<SingleInstanceCloseResult> CloseAsync(
		SingleInstanceCloseRequest request,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.AppNames);

		if (request.AppNames.Count == 0)
			throw new ArgumentException("A request to close names at least one application.", nameof(request));

		foreach (string appName in request.AppNames)
			UserPipeOperations.ValidateName(appName, nameof(request));

		SingleInstanceCloseAnswer[] answers = await Task.WhenAll(request.AppNames.Select(appName => AskAsync(appName, request, cancellationToken)))
			.ConfigureAwait(false);

		return new SingleInstanceCloseResult(answers);
	}

	private static async Task<SingleInstanceCloseAnswer> AskAsync(
		string appName,
		SingleInstanceCloseRequest request,
		CancellationToken cancellationToken
	)
	{
		if (cancellationToken.IsCancellationRequested)
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Canceled);

		try
		{
			if (!InstanceLockFolder.IsHeld(SingleInstanceGate.PipeNameOf(appName)))
				return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.NotRunning);
		}
		catch (UnauthorizedAccessException exception)
		{
			// The user has no folder for the lock file, or the lock file belongs to another user, so the probe cannot tell whether the name is owned.
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Failed, Exception: exception);
		}

		using NamedPipeClientStream client = UserPipeOperations.CreateClient(SingleInstanceGate.ClosePipeNameOf(appName));

		try
		{
			await client.ConnectAsync((int)s_connectTimeout.TotalMilliseconds, cancellationToken).ConfigureAwait(false);

			// The request names no secret, but a squatter of low integrity must not answer it as the instance.
			UserPipeOperations.VerifyServer(client);

			await CloseRequestCodec.WriteRequestAsync(client, request.Reason, cancellationToken).ConfigureAwait(false);

			(byte Status, string Reason)? answer = await CloseRequestCodec
				.ReadAnswerAsync(client, cancellationToken)
				.WaitAsync(request.AnswerTimeout, cancellationToken)
				.ConfigureAwait(false);

			if (answer is not { } read)
				return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Failed);

			if (read.Status == CloseRequestCodec.RefusedStatus)
				return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Refused, read.Reason.Length == 0 ? null : read.Reason);

			if (read.Status != CloseRequestCodec.AgreedStatus)
				return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Failed);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Canceled);
		}
		catch (TimeoutException) when (!client.IsConnected)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Unreachable);
		}
		catch (TimeoutException)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Unanswered);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EndOfStreamException or InvalidOperationException)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Failed, Exception: exception);
		}

		return await WaitForExitAsync(appName, request.ExitTimeout, InstanceLockFolder.IsHeld, cancellationToken).ConfigureAwait(false);
	}

	internal static async Task<SingleInstanceCloseAnswer> WaitForExitAsync(
		string appName,
		TimeSpan timeout,
		Func<string, bool> isHeld,
		CancellationToken cancellationToken
	)
	{
		string pipeName = SingleInstanceGate.PipeNameOf(appName);
		using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bound.CancelAfter(timeout);

		try
		{
			while (isHeld(pipeName))
				await Task.Delay(s_exitPollInterval, bound.Token).ConfigureAwait(false);

			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Closed);
		}
		catch (UnauthorizedAccessException exception)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Failed, Exception: exception);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.Canceled);
		}
		catch (OperationCanceledException)
		{
			return new SingleInstanceCloseAnswer(appName, SingleInstanceCloseOutcome.StillRunning);
		}
	}
}
