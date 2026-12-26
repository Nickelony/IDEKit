namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>A participant that records what it saw and can refuse a step on a test's behalf.</summary>
internal sealed class RecordingParticipant(string name, List<string> journal) : IFileOperationParticipant
{
	public Func<FileOperationStep, string?> Refusal { get; set; } = _ => null;

	/// <summary>Answers <see cref="CheckAsync"/>, which the journal does not list.</summary>
	public Func<FileOperationStep, FileForecast, string?> CheckRefusal { get; set; } = (_, _) => null;

	/// <summary>
	/// Runs inside <see cref="CompleteAsync"/> after it recorded the step, so a test can throw or note the thread.
	/// </summary>
	public Action<FileOperationStep> OnComplete { get; set; } = _ => { };

	/// <summary>
	/// Runs inside <see cref="RollbackAsync"/> after it recorded the step, so a test can throw.
	/// </summary>
	public Action<FileOperationStep> OnRollback { get; set; } = _ => { };

	public ValueTask<string?> CheckAsync(FileOperationStep operationStep, FileForecast files, CancellationToken cancellationToken) =>
		new(CheckRefusal(operationStep, files));

	public ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		journal.Add($"{name} prepare {operationStep.Kind} {Path.GetFileName(operationStep.TargetPath)}");
		return new ValueTask<string?>(Refusal(operationStep));
	}

	public ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		journal.Add($"{name} complete {operationStep.Kind} {Path.GetFileName(operationStep.TargetPath)}");
		OnComplete(operationStep);

		return ValueTask.CompletedTask;
	}

	public ValueTask RollbackAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken)
	{
		journal.Add($"{name} rollback {operationStep.Kind} {Path.GetFileName(operationStep.TargetPath)}");
		OnRollback(operationStep);

		return ValueTask.CompletedTask;
	}
}
