namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Drives a <see cref="DocumentOperationScheduler"/> by local file paths, naming each document by the file URI
/// the provider uses for the path.
/// </summary>
internal static class DocumentOperationSchedulerTestExtensions
{
	internal static CallOrderTracker.CallReservation ReserveCall(this DocumentOperationScheduler scheduler, string filePath) =>
		scheduler.ReserveCall(DocumentUri.FromLocalPath(filePath));

	internal static CallOrderTracker.CallReservation ReserveCall(
		this DocumentOperationScheduler scheduler,
		string firstFilePath,
		string secondFilePath
	)
	{
		return scheduler.ReserveCall(DocumentUri.FromLocalPath(firstFilePath), DocumentUri.FromLocalPath(secondFilePath));
	}

	internal static Task<TResult> EnqueuePerDocumentAsync<TResult>(
		this DocumentOperationScheduler scheduler,
		string filePath,
		Func<CancellationToken, Task<TResult>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		return scheduler.EnqueuePerDocumentAsync(DocumentUri.FromLocalPath(filePath), operationAsync, cancellationToken);
	}

	internal static Task<TResult> EnqueueExclusivePerDocumentAsync<TResult>(
		this DocumentOperationScheduler scheduler,
		string firstFilePath,
		string secondFilePath,
		Func<CancellationToken, Task<TResult>> operationAsync,
		CancellationToken cancellationToken
	)
	{
		return scheduler.EnqueueExclusivePerDocumentAsync(
			firstDocumentUri: DocumentUri.FromLocalPath(firstFilePath),
			secondDocumentUri: DocumentUri.FromLocalPath(secondFilePath),
			operationAsync,
			cancellationToken
		);
	}

	internal static Task EnqueueLatestUpdateAsync(
		this DocumentOperationScheduler scheduler,
		string filePath,
		Func<CancellationToken, Task> operationAsync,
		CallOrderTracker.CallReservation? reservation = null
	)
	{
		return scheduler.EnqueueLatestUpdateAsync(DocumentUri.FromLocalPath(filePath), operationAsync, reservation);
	}

	internal static void CancelLatestUpdate(this DocumentOperationScheduler scheduler, string filePath) =>
		scheduler.CancelLatestUpdate(DocumentUri.FromLocalPath(filePath));
}
