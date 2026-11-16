namespace Nickelony.Toolkit.TreeList.Files.Tests;

/// <summary>A participant that records what it saw and can refuse a step on a test's behalf.</summary>
internal sealed class RecordingParticipant(string name, List<string> journal) : IFileOperationParticipant
{
	public Func<FileOperationStep, string?> Refusal { get; set; } = _ => null;

	/// <summary>
	/// Runs inside <see cref="CompleteAsync"/> after it recorded the step, so a test can throw or note the thread.
	/// </summary>
	public Action<FileOperationStep> OnComplete { get; set; } = _ => { };

	public ValueTask<string?> PrepareAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		journal.Add($"{name} prepare {operationStep.Kind} {Path.GetFileName(operationStep.FilePath)}");
		return new ValueTask<string?>(Refusal(operationStep));
	}

	public ValueTask CompleteAsync(FileOperationStep operationStep, CancellationToken cancellationToken)
	{
		journal.Add($"{name} complete {operationStep.Kind} {Path.GetFileName(operationStep.FilePath)}");
		OnComplete(operationStep);

		return ValueTask.CompletedTask;
	}

	public ValueTask FailedAsync(FileOperationStep operationStep, Exception failure, CancellationToken cancellationToken)
	{
		journal.Add($"{name} failed {operationStep.Kind} {Path.GetFileName(operationStep.FilePath)}");
		return ValueTask.CompletedTask;
	}
}
