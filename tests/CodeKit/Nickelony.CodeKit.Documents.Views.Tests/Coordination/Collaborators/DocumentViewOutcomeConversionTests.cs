using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Covers the conversion of a store open outcome and open result onto the coordinator's.</summary>
[TestClass]
public sealed class DocumentViewOutcomeConversionTests
{
	[TestMethod]
	[DataRow(DocumentOpenOutcome.Opened, DocumentViewCoordinatorOpenOutcome.Opened)]
	[DataRow(DocumentOpenOutcome.AlreadyOpen, DocumentViewCoordinatorOpenOutcome.AlreadyOpen)]
	[DataRow(DocumentOpenOutcome.InvalidPath, DocumentViewCoordinatorOpenOutcome.InvalidPath)]
	[DataRow(DocumentOpenOutcome.NotFound, DocumentViewCoordinatorOpenOutcome.NotFound)]
	[DataRow(DocumentOpenOutcome.IsDirectory, DocumentViewCoordinatorOpenOutcome.IsDirectory)]
	[DataRow(DocumentOpenOutcome.LoadFailed, DocumentViewCoordinatorOpenOutcome.LoadFailed)]
	[DataRow(DocumentOpenOutcome.Canceled, DocumentViewCoordinatorOpenOutcome.Canceled)]
	public void ToOpenOutcome_ConvertsEachDefinedStoreOutcome(DocumentOpenOutcome store, DocumentViewCoordinatorOpenOutcome expected) =>
		Assert.AreEqual(expected, DocumentViewOutcomeConversion.ToOpenOutcome(store));

	[TestMethod]
	public void ToOpenOutcome_NamesEveryDefinedStoreOutcome()
	{
		// A new store outcome has to be added to the rows above, where its conversion is decided. Unknown is the zero value and no store returns it.
		Assert.HasCount(7, Enum.GetValues<DocumentOpenOutcome>().Where(outcome => outcome != DocumentOpenOutcome.Unknown));
	}

	[TestMethod]
	[DataRow(DocumentOpenOutcome.Opened, DocumentViewCoordinatorOpenOutcome.Opened)]
	[DataRow(DocumentOpenOutcome.AlreadyOpen, DocumentViewCoordinatorOpenOutcome.AlreadyOpen)]
	public void ToOpenResult_ForALoadedOrTrackedDocument_CarriesTheSnapshotAndWrapsTheStoreResult(
		DocumentOpenOutcome store,
		DocumentViewCoordinatorOpenOutcome expected
	)
	{
		DocumentSnapshot snapshot = TestSnapshots.Create("doc", "content");
		var storeResult = new DocumentOpenResult(store, snapshot);

		DocumentViewCoordinatorOpenResult result = DocumentViewOutcomeConversion.ToOpenResult(storeResult);

		Assert.AreEqual(expected, result.Outcome);
		Assert.AreSame(snapshot, result.Snapshot);
		Assert.AreSame(storeResult, result.StoreResult);
		Assert.IsNull(result.Failure);
	}

	[TestMethod]
	[DataRow(DocumentOpenOutcome.InvalidPath, DocumentViewCoordinatorOpenOutcome.InvalidPath)]
	[DataRow(DocumentOpenOutcome.NotFound, DocumentViewCoordinatorOpenOutcome.NotFound)]
	[DataRow(DocumentOpenOutcome.IsDirectory, DocumentViewCoordinatorOpenOutcome.IsDirectory)]
	[DataRow(DocumentOpenOutcome.LoadFailed, DocumentViewCoordinatorOpenOutcome.LoadFailed)]
	[DataRow(DocumentOpenOutcome.Canceled, DocumentViewCoordinatorOpenOutcome.Canceled)]
	public void ToOpenResult_ForAnyOtherOutcome_CarriesTheFailureAndNoSnapshot(DocumentOpenOutcome store, DocumentViewCoordinatorOpenOutcome expected)
	{
		var failure = new DocumentOperationFailure("code", "The load failed.");
		var storeResult = new DocumentOpenResult(store, Snapshot: null, failure);

		DocumentViewCoordinatorOpenResult result = DocumentViewOutcomeConversion.ToOpenResult(storeResult);

		Assert.AreEqual(expected, result.Outcome);
		Assert.IsNull(result.Snapshot);
		Assert.AreSame(failure, result.Failure);
		Assert.AreSame(storeResult, result.StoreResult);
	}

	[TestMethod]
	public void ToOpenOutcome_ForAnUndefinedStoreOutcome_Throws()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			DocumentViewOutcomeConversion.ToOpenOutcome((DocumentOpenOutcome)999)
		);

		Assert.AreEqual("outcome", exception.ParamName);
	}

	[TestMethod]
	public void ToOpenOutcome_ForTheZeroValue_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DocumentViewOutcomeConversion.ToOpenOutcome(default));
}
