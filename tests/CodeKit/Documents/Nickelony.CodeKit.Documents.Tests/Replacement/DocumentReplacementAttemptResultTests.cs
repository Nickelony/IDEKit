using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>Covers how an attempt of the replacement delegate tells its store result from its refusal.</summary>
[TestClass]
public sealed class DocumentReplacementAttemptResultTests
{
	[TestMethod]
	public async Task IsRefused_AReachedAttempt_IsFalseAndHoldsTheStoreResult()
	{
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot untitled = store.CreateUntitled("one").Snapshot!;
		DocumentMutationResult stored = store.Replace(new DocumentReplaceRequest(untitled.Identity, "two", untitled.FileFormat));

		DocumentReplacementAttemptResult attempt = DocumentReplacementAttemptResult.Reached(stored);

		Assert.IsFalse(attempt.IsRefused);
		Assert.AreSame(stored, attempt.StoreResult);
		Assert.IsNull(attempt.Failure);
	}

	[TestMethod]
	public void IsRefused_ARefusedAttempt_IsTrueAndHoldsTheFailure()
	{
		var failure = new DocumentOperationFailure("HostRefused", "The host refused the edit.");

		DocumentReplacementAttemptResult attempt = DocumentReplacementAttemptResult.Refused(failure);

		Assert.IsTrue(attempt.IsRefused);
		Assert.AreSame(failure, attempt.Failure);
		Assert.IsNull(attempt.StoreResult);
	}
}
