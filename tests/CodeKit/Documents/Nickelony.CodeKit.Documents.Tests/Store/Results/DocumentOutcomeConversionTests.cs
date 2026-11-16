using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Covers the conversions of lower-layer outcomes onto document operation outcomes, one explicit mapping
/// per defined value.
/// </summary>
[TestClass]
public sealed class DocumentOutcomeConversionTests
{
	[TestMethod]
	[DataRow(FileMoveOutcome.Unknown, DocumentRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.Moved, DocumentRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.DestinationExists, DocumentRenameOutcome.DestinationExists)]
	[DataRow(FileMoveOutcome.ExternalFileConflict, DocumentRenameOutcome.ExternalFileConflict)]
	[DataRow(FileMoveOutcome.MoveFailed, DocumentRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.MoveStateUnknown, DocumentRenameOutcome.MoveStateUnknown)]
	[DataRow(FileMoveOutcome.Canceled, DocumentRenameOutcome.Canceled)]
	public void ToRenameOutcome_FromAFileMove_ConvertsEachDefinedOutcome(FileMoveOutcome move, DocumentRenameOutcome expected) =>
		Assert.AreEqual(expected, DocumentOutcomeConversion.ToRenameOutcome(move));

	[TestMethod]
	[DataRow(FileMoveOutcome.Unknown, DocumentDirectoryRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.Moved, DocumentDirectoryRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.DestinationExists, DocumentDirectoryRenameOutcome.DestinationExists)]
	[DataRow(FileMoveOutcome.ExternalFileConflict, DocumentDirectoryRenameOutcome.ExternalFileConflict)]
	[DataRow(FileMoveOutcome.MoveFailed, DocumentDirectoryRenameOutcome.MoveFailed)]
	[DataRow(FileMoveOutcome.MoveStateUnknown, DocumentDirectoryRenameOutcome.MoveStateUnknown)]
	[DataRow(FileMoveOutcome.Canceled, DocumentDirectoryRenameOutcome.Canceled)]
	public void ToDirectoryRenameOutcome_ConvertsEachDefinedOutcome(FileMoveOutcome move, DocumentDirectoryRenameOutcome expected) =>
		Assert.AreEqual(expected, DocumentOutcomeConversion.ToDirectoryRenameOutcome(move));

	[TestMethod]
	[DataRow(FileDeleteOutcome.Unknown, DocumentDirectoryDeleteOutcome.DeleteFailed)]
	[DataRow(FileDeleteOutcome.Deleted, DocumentDirectoryDeleteOutcome.DeleteFailed)]
	[DataRow(FileDeleteOutcome.ExternalFileConflict, DocumentDirectoryDeleteOutcome.ExternalFileConflict)]
	[DataRow(FileDeleteOutcome.DeleteFailed, DocumentDirectoryDeleteOutcome.DeleteFailed)]
	[DataRow(FileDeleteOutcome.Canceled, DocumentDirectoryDeleteOutcome.Canceled)]
	public void ToDirectoryDeleteOutcome_ConvertsEachDefinedOutcome(FileDeleteOutcome delete, DocumentDirectoryDeleteOutcome expected) =>
		Assert.AreEqual(expected, DocumentOutcomeConversion.ToDirectoryDeleteOutcome(delete));

	[TestMethod]
	public void TheFileOutcomeTables_NameEveryDefinedFileSystemOutcome()
	{
		// A new file-system outcome has to be added to the tables above, where its conversion is decided.
		Assert.HasCount(7, Enum.GetValues<FileMoveOutcome>());
		Assert.HasCount(5, Enum.GetValues<FileDeleteOutcome>());
	}

	// The pre-gate outcome is internal, so the rows carry its value as an integer.
	[TestMethod]
	[DataRow((int)OperationPreGateOutcome.Proceed, DocumentRenameOutcome.DestinationBusy)]
	[DataRow((int)OperationPreGateOutcome.NoChange, DocumentRenameOutcome.NoChange)]
	[DataRow((int)OperationPreGateOutcome.DestinationInUse, DocumentRenameOutcome.DestinationInUse)]
	[DataRow((int)OperationPreGateOutcome.DestinationBusy, DocumentRenameOutcome.DestinationBusy)]
	[DataRow((int)OperationPreGateOutcome.NotOnDisk, DocumentRenameOutcome.NotOnDisk)]
	public void ToRenameOutcome_FromAPreGateOutcome_ConvertsEachDefinedOutcome(int preGate, DocumentRenameOutcome expected) =>
		Assert.AreEqual(expected, DocumentOutcomeConversion.ToRenameOutcome((OperationPreGateOutcome)preGate));

	[TestMethod]
	[DataRow((int)OperationPreGateOutcome.Proceed, DocumentSaveAsOutcome.DestinationBusy)]
	[DataRow((int)OperationPreGateOutcome.NoChange, DocumentSaveAsOutcome.DestinationBusy)]
	[DataRow((int)OperationPreGateOutcome.DestinationInUse, DocumentSaveAsOutcome.DestinationInUse)]
	[DataRow((int)OperationPreGateOutcome.DestinationBusy, DocumentSaveAsOutcome.DestinationBusy)]
	public void ToSaveAsOutcome_ConvertsEachDefinedOutcome(int preGate, DocumentSaveAsOutcome expected) =>
		Assert.AreEqual(expected, DocumentOutcomeConversion.ToSaveAsOutcome((OperationPreGateOutcome)preGate));

	[TestMethod]
	public void ToFailureResult_MapsEachBeginOutcomeToTheCallersOutcome()
	{
		DocumentSnapshot snapshot = TestSnapshots.Create(Path.Combine(Path.GetTempPath(), "doc"), "content");

		var document = new LogicalDocument(
			syncRoot: new object(),
			documentKey: new DocumentKey(Guid.NewGuid()),
			documentUri: TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "doc")),
			displayName: "doc",
			content: "content",
			fileFormat: TestSnapshots.FileFormat,
			onDiskStamp: FileStamp.Missing,
			noBomEncodings: [TextEncoding.Utf8]
		);

		static (string Outcome, DocumentSnapshot? Snapshot) Convert(OperationBeginResult begin)
		{
			return DocumentOutcomeConversion.ToFailureResult(
				begin,
				documentNotFound: "NotFound",
				staleDocumentInstance: "StaleInstance",
				staleDocument: "Stale",
				operationInProgress: "InProgress",
				factory: (outcome, failureSnapshot) => (outcome, failureSnapshot)
			);
		}

		Assert.AreEqual(("NotFound", null), Convert(OperationBeginResult.NotFound()));

		Assert.AreEqual(
			("StaleInstance", snapshot),
			Convert(OperationBeginResult.Rejected(OperationBeginOutcome.StaleDocumentInstance, document, snapshot))
		);

		Assert.AreEqual(("Stale", snapshot), Convert(OperationBeginResult.Rejected(OperationBeginOutcome.StaleDocument, document, snapshot)));

		Assert.AreEqual(
			("InProgress", snapshot),
			Convert(OperationBeginResult.Rejected(OperationBeginOutcome.OperationInProgress, document, snapshot))
		);
	}

	[TestMethod]
	public void ToFailureResult_WithANotOnDiskOutcome_MapsAnOperationStoppedForMissingFileToIt_AndEveryOtherRefusalAsBefore()
	{
		DocumentSnapshot snapshot = TestSnapshots.Create(Path.Combine(Path.GetTempPath(), "doc"), "content");

		var document = new LogicalDocument(
			syncRoot: new object(),
			documentKey: new DocumentKey(Guid.NewGuid()),
			documentUri: TestDocumentUris.NonFile,
			displayName: "Untitled-1",
			content: "content",
			fileFormat: TestSnapshots.FileFormat,
			onDiskStamp: FileStamp.Missing,
			noBomEncodings: [TextEncoding.Utf8]
		);

		static (string Outcome, DocumentSnapshot? Snapshot) Convert(OperationBeginResult begin)
		{
			return DocumentOutcomeConversion.ToFailureResult(
				begin,
				documentNotFound: "NotFound",
				staleDocumentInstance: "StaleInstance",
				staleDocument: "Stale",
				notOnDisk: "NotOnDisk",
				operationInProgress: "InProgress",
				factory: (outcome, failureSnapshot) => (outcome, failureSnapshot)
			);
		}

		Assert.AreEqual(
			("NotOnDisk", snapshot),
			Convert(OperationBeginResult.StoppedBeforeGate(OperationPreGateOutcome.NotOnDisk, document, snapshot))
		);

		Assert.AreEqual(("NotFound", null), Convert(OperationBeginResult.NotFound()));
		Assert.AreEqual(("Stale", snapshot), Convert(OperationBeginResult.Rejected(OperationBeginOutcome.StaleDocument, document, snapshot)));

		Assert.AreEqual(
			("InProgress", snapshot),
			Convert(OperationBeginResult.Rejected(OperationBeginOutcome.OperationInProgress, document, snapshot))
		);
	}
}
