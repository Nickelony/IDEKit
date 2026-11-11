namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Carries out the steps of a plan on a file system, one at a time, and lets the participants of the host follow each step.</summary>
/// <remarks>
/// <para>
/// A step runs on a pool thread. The runner stops at the first step that fails, that a participant refuses, or that the caller canceled,
/// and reports the steps that ran; it never rolls back, because the undo history reverts what ran. A participant sees each step
/// before and after it runs, in the order the participants were given.
/// </para>
/// </remarks>
public sealed class FileOperationRunner
{
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly IReadOnlyList<IFileOperationParticipant> _participants;

	/// <summary>Creates a runner.</summary>
	/// <param name="fileSystem">The file system to change.</param>
	/// <param name="participants">The participants, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="fileSystem"/> is <see langword="null"/>.</exception>
	public FileOperationRunner(IWritableFileTreeFileSystem fileSystem, IReadOnlyList<IFileOperationParticipant>? participants = null)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		_fileSystem = fileSystem;
		_participants = participants ?? [];
	}

	/// <summary>Runs a plan.</summary>
	/// <param name="plan">The plan.</param>
	/// <param name="cancellationToken">A token that can cancel the plan between two steps.</param>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	public async Task<FileOperationResult> RunAsync(FileOperationPlan plan, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(plan);

		if (plan.IsRefused)
			return new FileOperationResult(FileOperationOutcome.Refused, [], []) { Message = plan.Issue?.Message };

		List<FileOperationStep> completed = [];

		foreach (FileOperationStep step in plan.Steps)
		{
			if (cancellationToken.IsCancellationRequested)
				return Finish(plan, completed, outcome: completed.Count == 0 ? FileOperationOutcome.Canceled : FileOperationOutcome.Partial, message: "The operation was canceled.");

			string? refusal = await PrepareAsync(step, cancellationToken).ConfigureAwait(false);

			if (refusal is not null)
				return Finish(plan, completed, outcome: completed.Count == 0 ? FileOperationOutcome.Refused : FileOperationOutcome.Partial, message: refusal);

			try
			{
				await Task.Run(() => Apply(step), CancellationToken.None).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
			{
				await NotifyFailedAsync(step, exception, cancellationToken).ConfigureAwait(false);
				return Finish(plan, completed, outcome: completed.Count == 0 ? FileOperationOutcome.Failed : FileOperationOutcome.Partial, message: exception.Message);
			}

			completed.Add(step);

			foreach (IFileOperationParticipant participant in _participants)
				await participant.CompleteAsync(step, cancellationToken).ConfigureAwait(false);
		}

		return Finish(plan, completed, outcome: FileOperationOutcome.Completed, message: plan.Issue?.Message);
	}

	private static FileOperationResult Finish(FileOperationPlan plan, List<FileOperationStep> completed, FileOperationOutcome outcome, string? message)
	{
		HashSet<string> folders = new(LocalPathComparisonPolicy.ForCurrentPlatform.Comparer);

		foreach (FileOperationStep step in completed)
		{
			AddParent(folders, step.Path);

			if (step.SourcePath is not null)
				AddParent(folders, step.SourcePath);
		}

		return new FileOperationResult(outcome, completed, [.. folders])
		{
			Message = message,
			ResultPaths = outcome == FileOperationOutcome.Completed ? plan.ResultPaths : [],
		};
	}

	private static void AddParent(HashSet<string> folders, string path)
	{
		if (Path.GetDirectoryName(path) is { Length: > 0 } parent)
			_ = folders.Add(parent);
	}

	private async Task<string?> PrepareAsync(FileOperationStep step, CancellationToken cancellationToken)
	{
		foreach (IFileOperationParticipant participant in _participants)
		{
			string? refusal = await participant.PrepareAsync(step, cancellationToken).ConfigureAwait(false);

			if (refusal is not null)
				return refusal;
		}

		return null;
	}

	private async Task NotifyFailedAsync(FileOperationStep step, Exception error, CancellationToken cancellationToken)
	{
		foreach (IFileOperationParticipant participant in _participants)
			await participant.FailedAsync(step, error, cancellationToken).ConfigureAwait(false);
	}

	private void Apply(FileOperationStep step)
	{
		switch (step.Kind)
		{
			case FileOperationKind.CreateFolder:
				_fileSystem.CreateDirectory(step.Path);
				break;

			case FileOperationKind.CreateFile:
				_fileSystem.CreateFile(step.Path);
				break;

			case FileOperationKind.Move:
				_fileSystem.Move(step.SourcePath ?? throw new InvalidOperationException("A move names its source."), step.Path, step.Overwrite);
				break;

			case FileOperationKind.Copy:
				_fileSystem.Copy(step.SourcePath ?? throw new InvalidOperationException("A copy names its source."), step.Path, step.Overwrite);
				break;

			default:
				_fileSystem.Delete(step.Path, step.OnlyIfEmpty);
				break;
		}
	}
}
