using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Carries out the steps of a plan on a file system, one at a time, and lets the participants of the host follow
/// each step.
/// </summary>
/// <remarks>
/// <para>
/// The whole run, the steps and the calls to the participants, happens on a pool thread, one call at a time. A runner
/// admits one run at a time, so the plans of an operation, an undo and a redo of one service never overlap, and a plan
/// that arrives during a run waits for it. The runner stops at the first step that fails, that a participant refuses
/// or fails, or that the caller canceled, and reports the steps that ran; it never rolls back, because the undo history
/// reverts what ran. A participant sees each step before and after it runs, in the order the participants were given.
/// When a step does not run, the participants that accepted it are told it failed, with a token that is never canceled
/// so their rollback can finish.
/// </para>
/// </remarks>
internal sealed class FileOperationRunner
{
	// What a call made from inside a run is told, because the call would wait for the run that waits for it.
	internal const string ReentryMessage =
		"An operation, an undo or a redo cannot start from inside a run of the same service: it would wait for that run to end.";

	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly IReadOnlyList<IFileOperationParticipant> _participants;
	private readonly IFileTrash? _trash;
	private readonly FileOperationMessages _messages;
	private readonly Action<Exception> _reportFault;
	private readonly ReentryMark<RunSession> _currentRun = new();

	// A semaphore that no wait handle exposes needs no disposal, so the runner, which nothing disposes, holds it as a property.
	private SemaphoreSlim Gate { get; } = new(1, 1);

	/// <summary>
	/// Whether the calling async flow is inside a run of this runner, such as a participant, a step or a handler of the
	/// history that the run raises.
	/// </summary>
	/// <remarks>
	/// A run marks the flow it starts, so what a participant starts inherits the session, and what a flow
	/// that suppressed the capture of its execution context starts does not. A flow that outlives the run no longer
	/// belongs to it.
	/// </remarks>
	internal bool IsInsideRun => _currentRun.Value is { IsEnded: false };

	/// <summary>Whether a run is in progress, whose changes no history knows before it ends.</summary>
	internal bool IsRunning => Gate.CurrentCount == 0;

	/// <summary>Creates a runner.</summary>
	/// <param name="fileSystem">The file system to change.</param>
	/// <param name="participants">The participants, or <see langword="null"/> for none.</param>
	/// <param name="trash">
	/// The trash that a delete into the trash and a restore use, or <see langword="null"/> for none.
	/// </param>
	/// <param name="messages">
	/// The text of a cancellation, or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives a failed rollback and an exception that no file system or trash should throw, or <see langword="null"/> to
	/// drop them.
	/// </param>
	internal FileOperationRunner(
		IWritableFileTreeFileSystem fileSystem,
		IReadOnlyList<IFileOperationParticipant>? participants = null,
		IFileTrash? trash = null,
		FileOperationMessages? messages = null,
		Action<Exception>? reportFault = null
	)
	{
		_fileSystem = fileSystem;
		_participants = participants ?? [];
		_trash = trash;
		_messages = messages ?? FileOperationMessages.Default;
		_reportFault = reportFault ?? (_ => { });
	}

	/// <summary>Runs a plan once the run in progress, if any, has ended.</summary>
	/// <param name="plan">The plan.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the wait for the run in progress, and the plan between two steps.
	/// </param>
	/// <param name="whileHeld">
	/// Called with the result on a pool thread before the next run can start, so what it reads of the disk and what it
	/// records is not overtaken by another plan; <see langword="null"/> for none. A plan that is refused, or canceled
	/// while it waits, calls nothing.
	/// </param>
	/// <param name="beforeSteps">
	/// Called on a pool thread once the run is held and before the first step, so a check of the disk is made
	/// on the state that the run in front of this one left; <see langword="null"/> for none. What it throws ends
	/// the run before any step, with the gate released.
	/// </param>
	internal async Task<FileOperationResult> RunAsync(
		FileOperationPlan plan,
		CancellationToken cancellationToken,
		Action<FileOperationResult>? whileHeld = null,
		Action? beforeSteps = null
	)
	{
		if (plan.IsRefused)
			return new FileOperationResult(FileOperationOutcome.Refused, [], []) { Message = plan.Issue?.Message };

		try
		{
			await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return new FileOperationResult(FileOperationOutcome.Canceled, [], []) { Message = _messages.OperationCanceled };
		}

		try
		{
			return await Task
				.Run(() => RunHeldAsync(plan, beforeSteps, whileHeld, cancellationToken), CancellationToken.None)
				.ConfigureAwait(false);
		}
		finally
		{
			_ = Gate.Release();
		}
	}

	/// <summary>Finds why a participant would refuse a step that may run, or returns <see langword="null"/>.</summary>
	/// <param name="step">The step.</param>
	/// <param name="files">What the changes that run before the step will leave.</param>
	/// <param name="cancellationToken">A token that can cancel the question.</param>
	internal async Task<string?> FindRefusalAsync(FileOperationStep step, FileForecast files, CancellationToken cancellationToken)
	{
		foreach (IFileOperationParticipant participant in _participants)
		{
			if (await participant.CheckAsync(step, files, cancellationToken).ConfigureAwait(false) is { } refusal)
				return refusal;
		}

		return null;
	}

	private static FileOperationResult Finish(
		FileOperationPlan plan,
		List<FileOperationStep> completed,
		FileOperationOutcome outcome,
		string? message
	)
	{
		HashSet<string> folders = new(LocalPathComparisonPolicy.ForCurrentPlatform.Comparer);

		foreach (FileOperationStep step in completed)
		{
			AddParent(folders, step.TargetPath);

			if (step.SourcePath is not null)
				AddParent(folders, step.SourcePath);
		}

		return new FileOperationResult(outcome, completed, [.. folders])
		{
			Message = message,
			CreatedPaths = outcome == FileOperationOutcome.Completed ? plan.CreatedPaths : [],
		};
	}

	private static void AddParent(HashSet<string> folders, string path)
	{
		if (Path.GetDirectoryName(path) is { Length: > 0 } parent)
			_ = folders.Add(parent);
	}

	// The whole hold runs in the flow of this method, which carries the session of the run, so a participant, and a handler of the history
	// that whileHeld raises, cannot wait for a run that they are inside of.
	private async Task<FileOperationResult> RunHeldAsync(
		FileOperationPlan plan,
		Action? beforeSteps,
		Action<FileOperationResult>? whileHeld,
		CancellationToken cancellationToken
	)
	{
		var session = new RunSession();

		_currentRun.Value = session;

		try
		{
			beforeSteps?.Invoke();

			FileOperationResult result = await RunStepsAsync(plan, cancellationToken).ConfigureAwait(false);

			whileHeld?.Invoke(result);

			return result;
		}
		finally
		{
			session.End();
		}
	}

	private async Task<FileOperationResult> RunStepsAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		List<FileOperationStep> completed = [];

		foreach (FileOperationStep step in plan.Steps)
		{
			if (cancellationToken.IsCancellationRequested)
			{
				return Finish(
					plan,
					completed,
					outcome: completed.Count == 0 ? FileOperationOutcome.Canceled : FileOperationOutcome.Partial,
					message: _messages.OperationCanceled
				);
			}

			Preparation preparation = await PrepareAsync(step, cancellationToken).ConfigureAwait(false);

			if (preparation.Canceled)
			{
				return Finish(
					plan,
					completed,
					outcome: completed.Count == 0 ? FileOperationOutcome.Canceled : FileOperationOutcome.Partial,
					message: _messages.OperationCanceled
				);
			}

			if (preparation.Refusal is not null)
			{
				return Finish(
					plan,
					completed,
					outcome: completed.Count == 0 ? FileOperationOutcome.Refused : FileOperationOutcome.Partial,
					message: preparation.Refusal
				);
			}

			FileOperationStep applied;

			try
			{
				applied = Apply(step);
			}
			catch (Exception exception)
			{
				// The steps before this one ran, so whatever ends the run, their result has to reach the history. The type of an exception outside
				// the contract is all that tells the host what went wrong, and a message does not carry it.
				if (exception is not (IOException or UnauthorizedAccessException or NotSupportedException))
					_reportFault(exception);

				await NotifyRollbackAsync(step, exception, _participants.Count).ConfigureAwait(false);

				return Finish(
					plan,
					completed,
					outcome: completed.Count == 0 ? FileOperationOutcome.Failed : FileOperationOutcome.Partial,
					message: exception.Message
				);
			}

			completed.Add(applied);

			// The step ran, so it stays in the result whatever a participant does after it.
			if (await CompleteAsync(applied, cancellationToken).ConfigureAwait(false) is { } failure)
			{
				string message =
					failure is OperationCanceledException && cancellationToken.IsCancellationRequested
						? _messages.OperationCanceled
						: failure.Message;

				return Finish(plan, completed, outcome: FileOperationOutcome.Partial, message);
			}
		}

		return Finish(plan, completed, outcome: FileOperationOutcome.Completed, message: plan.Issue?.Message);
	}

	// Asks the participants in order; the ones that accepted a step that a later one refused or that threw are told the step failed.
	private async Task<Preparation> PrepareAsync(FileOperationStep step, CancellationToken cancellationToken)
	{
		int accepted = 0;

		try
		{
			foreach (IFileOperationParticipant participant in _participants)
			{
				string? refusal = await participant.PrepareAsync(step, cancellationToken).ConfigureAwait(false);

				if (refusal is not null)
				{
					await NotifyRollbackAsync(step, new IOException(refusal), accepted).ConfigureAwait(false);
					return new Preparation(refusal, Canceled: false);
				}

				accepted++;
			}
		}
		catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
		{
			await NotifyRollbackAsync(step, exception, accepted).ConfigureAwait(false);
			return new Preparation(Refusal: null, Canceled: true);
		}
		catch (Exception exception)
		{
			await NotifyRollbackAsync(step, exception, accepted).ConfigureAwait(false);
			return new Preparation(exception.Message, Canceled: false);
		}

		return default;
	}

	// Tells every participant the step ran, even after one of them failed, and returns the first failure.
	private async Task<Exception?> CompleteAsync(FileOperationStep step, CancellationToken cancellationToken)
	{
		Exception? first = null;

		foreach (IFileOperationParticipant participant in _participants)
		{
			try
			{
				await participant.CompleteAsync(step, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				first ??= exception;
			}
		}

		return first;
	}

	// The rollback of a participant must not fail the others or replace the failure that the result reports, so its own failure is only reported.
	private async Task NotifyRollbackAsync(FileOperationStep step, Exception failure, int participantCount)
	{
		foreach (IFileOperationParticipant participant in _participants.Take(participantCount))
		{
			try
			{
				await participant.RollbackAsync(step, failure, CancellationToken.None).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				_reportFault(exception);
			}
		}
	}

	// Returns the step as it ran: a delete into the trash carries the token that its restore takes, and a copy what it took from its source.
	private FileOperationStep Apply(FileOperationStep step)
	{
		switch (step.Kind)
		{
			case FileOperationStepKind.CreateFolder:
				_fileSystem.CreateDirectory(step.TargetPath);
				break;

			case FileOperationStepKind.CreateFile:
				_fileSystem.CreateFile(step.TargetPath);
				break;

			case FileOperationStepKind.Move:
				_fileSystem.Move(step.SourcePath ?? throw new InvalidOperationException("A move names its source."), step.TargetPath, step.Overwrite);
				break;

			case FileOperationStepKind.Copy:
				CopiedContent copied = CopiedContent.Capture(
					_fileSystem,
					step.SourcePath ?? throw new InvalidOperationException("A copy names its source.")
				);

				_fileSystem.Copy(copied.SourcePath, step.TargetPath, step.Overwrite);
				return step with { Copied = copied };

			case FileOperationStepKind.Restore:
				GetTrash().Restore(step.TrashToken ?? throw new InvalidOperationException("A restore names its token."), step.TargetPath);
				break;

			case FileOperationStepKind.Delete when step.Copied is { } content:
				DeleteCopy(step.TargetPath, content);
				break;

			default:
				if (step.ToTrash)
					return step with { TrashToken = GetTrash().MoveToTrash(step.TargetPath) };

				_fileSystem.Delete(step.TargetPath, step.OnlyIfEmpty);
				break;
		}

		return step;
	}

	// The participants can have taken long to prepare the step, so the whole copy is looked at once more before its first file goes.
	private void DeleteCopy(string path, CopiedContent content)
	{
		FileForecast nothingAhead = new(LocalPathComparisonPolicy.ForCurrentPlatform);

		if (content.FindForeign(_fileSystem, nothingAhead, path).Any() || content.Delete(_fileSystem, path, content.SourcePath) is not null)
			throw new IOException(FileOperationMessages.Format(_messages.CopyChangedFormat, Path.GetFileName(path)));
	}

	private IFileTrash GetTrash() => _trash ?? throw new InvalidOperationException("A step that uses the trash needs a service with a trash.");

	private readonly record struct Preparation(string? Refusal, bool Canceled);

	// The session of one run, which the flows that inherited it keep after the run ended.
	private sealed class RunSession
	{
		private bool _isEnded;

		internal bool IsEnded => Volatile.Read(ref _isEnded);

		internal void End() => Volatile.Write(ref _isEnded, true);
	}
}
