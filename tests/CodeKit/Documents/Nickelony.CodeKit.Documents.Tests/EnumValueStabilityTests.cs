using System.Globalization;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Replacement;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void DocumentCommitOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentCommitOutcome.Unknown, 0),
			(DocumentCommitOutcome.Committed, 1),
			(DocumentCommitOutcome.StaleDocument, 2),
			(DocumentCommitOutcome.StaleDocumentInstance, 3),
			(DocumentCommitOutcome.DocumentNotFound, 4),
			(DocumentCommitOutcome.OperationInProgress, 5),
			(DocumentCommitOutcome.ExternalFileConflict, 6),
			(DocumentCommitOutcome.WriteFailed, 7),
			(DocumentCommitOutcome.ReplacementStateUnknown, 8),
			(DocumentCommitOutcome.Canceled, 9),
			(DocumentCommitOutcome.NotOnDisk, 10)
		);
	}

	[TestMethod]
	public void DocumentConflictResolutionModeValues_AreStable() =>
		AssertPinnedValues((DocumentConflictResolutionMode.ResolveWithDisk, 0), (DocumentConflictResolutionMode.ResolveWithLogical, 1));

	[TestMethod]
	public void DocumentConflictResolutionOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentConflictResolutionOutcome.Unknown, 0),
			(DocumentConflictResolutionOutcome.ResolvedWithDisk, 1),
			(DocumentConflictResolutionOutcome.ResolvedWithLogical, 2),
			(DocumentConflictResolutionOutcome.StaleDocument, 3),
			(DocumentConflictResolutionOutcome.StaleDocumentInstance, 4),
			(DocumentConflictResolutionOutcome.DocumentNotFound, 5),
			(DocumentConflictResolutionOutcome.OperationInProgress, 6),
			(DocumentConflictResolutionOutcome.ExternalFileConflict, 7),
			(DocumentConflictResolutionOutcome.ReadFailed, 8),
			(DocumentConflictResolutionOutcome.WriteFailed, 9),
			(DocumentConflictResolutionOutcome.ReplacementStateUnknown, 10),
			(DocumentConflictResolutionOutcome.Canceled, 11),
			(DocumentConflictResolutionOutcome.NotOnDisk, 12)
		);
	}

	[TestMethod]
	public void DocumentDeleteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentDeleteOutcome.Unknown, 0),
			(DocumentDeleteOutcome.Deleted, 1),
			(DocumentDeleteOutcome.StaleDocument, 2),
			(DocumentDeleteOutcome.StaleDocumentInstance, 3),
			(DocumentDeleteOutcome.DocumentNotFound, 4),
			(DocumentDeleteOutcome.OperationInProgress, 5),
			(DocumentDeleteOutcome.ExternalFileConflict, 6),
			(DocumentDeleteOutcome.DeleteFailed, 7),
			(DocumentDeleteOutcome.Canceled, 8),
			(DocumentDeleteOutcome.NotOnDisk, 9)
		);
	}

	[TestMethod]
	public void DocumentDirectoryDeleteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentDirectoryDeleteOutcome.Unknown, 0),
			(DocumentDirectoryDeleteOutcome.Deleted, 1),
			(DocumentDirectoryDeleteOutcome.InvalidPath, 2),
			(DocumentDirectoryDeleteOutcome.OperationInProgress, 3),
			(DocumentDirectoryDeleteOutcome.ExternalFileConflict, 4),
			(DocumentDirectoryDeleteOutcome.DeleteFailed, 5),
			(DocumentDirectoryDeleteOutcome.Canceled, 6)
		);
	}

	[TestMethod]
	public void DocumentDirectoryRenameOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentDirectoryRenameOutcome.Unknown, 0),
			(DocumentDirectoryRenameOutcome.Renamed, 1),
			(DocumentDirectoryRenameOutcome.NoChange, 2),
			(DocumentDirectoryRenameOutcome.InvalidPath, 3),
			(DocumentDirectoryRenameOutcome.OperationInProgress, 4),
			(DocumentDirectoryRenameOutcome.ExternalFileConflict, 5),
			(DocumentDirectoryRenameOutcome.DestinationExists, 6),
			(DocumentDirectoryRenameOutcome.DestinationInUse, 7),
			(DocumentDirectoryRenameOutcome.DestinationBusy, 8),
			(DocumentDirectoryRenameOutcome.MoveFailed, 9),
			(DocumentDirectoryRenameOutcome.MoveStateUnknown, 10),
			(DocumentDirectoryRenameOutcome.Canceled, 11)
		);
	}

	[TestMethod]
	public void DocumentMutationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentMutationOutcome.Unknown, 0),
			(DocumentMutationOutcome.Changed, 1),
			(DocumentMutationOutcome.NoChange, 2),
			(DocumentMutationOutcome.StaleDocument, 3),
			(DocumentMutationOutcome.StaleDocumentInstance, 4),
			(DocumentMutationOutcome.DocumentNotFound, 5),
			(DocumentMutationOutcome.OperationInProgress, 6),
			(DocumentMutationOutcome.Canceled, 7)
		);
	}

	[TestMethod]
	public void DocumentOpenOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentOpenOutcome.Unknown, 0),
			(DocumentOpenOutcome.Opened, 1),
			(DocumentOpenOutcome.AlreadyOpen, 2),
			(DocumentOpenOutcome.InvalidPath, 3),
			(DocumentOpenOutcome.NotFound, 4),
			(DocumentOpenOutcome.IsDirectory, 5),
			(DocumentOpenOutcome.LoadFailed, 6),
			(DocumentOpenOutcome.Canceled, 7)
		);
	}

	[TestMethod]
	public void DocumentReleaseOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReleaseOutcome.Unknown, 0),
			(DocumentReleaseOutcome.Released, 1),
			(DocumentReleaseOutcome.UnsavedChanges, 2),
			(DocumentReleaseOutcome.StaleDocument, 3),
			(DocumentReleaseOutcome.StaleDocumentInstance, 4),
			(DocumentReleaseOutcome.DocumentNotFound, 5),
			(DocumentReleaseOutcome.OperationInProgress, 6),
			(DocumentReleaseOutcome.Canceled, 7)
		);
	}

	[TestMethod]
	public void DocumentReloadOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReloadOutcome.Unknown, 0),
			(DocumentReloadOutcome.Reloaded, 1),
			(DocumentReloadOutcome.Unchanged, 2),
			(DocumentReloadOutcome.StaleDocument, 3),
			(DocumentReloadOutcome.StaleDocumentInstance, 4),
			(DocumentReloadOutcome.DocumentNotFound, 5),
			(DocumentReloadOutcome.OperationInProgress, 6),
			(DocumentReloadOutcome.ExternalFileConflict, 7),
			(DocumentReloadOutcome.ReadFailed, 8),
			(DocumentReloadOutcome.Canceled, 9),
			(DocumentReloadOutcome.UnsavedChanges, 10),
			(DocumentReloadOutcome.NotOnDisk, 11),
			(DocumentReloadOutcome.FileMissing, 12)
		);
	}

	[TestMethod]
	public void DocumentRenameOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentRenameOutcome.Unknown, 0),
			(DocumentRenameOutcome.Renamed, 1),
			(DocumentRenameOutcome.NoChange, 2),
			(DocumentRenameOutcome.InvalidPath, 3),
			(DocumentRenameOutcome.StaleDocument, 4),
			(DocumentRenameOutcome.StaleDocumentInstance, 5),
			(DocumentRenameOutcome.DocumentNotFound, 6),
			(DocumentRenameOutcome.OperationInProgress, 7),
			(DocumentRenameOutcome.ExternalFileConflict, 8),
			(DocumentRenameOutcome.DestinationExists, 9),
			(DocumentRenameOutcome.DestinationInUse, 10),
			(DocumentRenameOutcome.DestinationBusy, 11),
			(DocumentRenameOutcome.MoveFailed, 12),
			(DocumentRenameOutcome.MoveStateUnknown, 13),
			(DocumentRenameOutcome.Canceled, 14),
			(DocumentRenameOutcome.NotOnDisk, 15)
		);
	}

	[TestMethod]
	public void DocumentSaveAsOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentSaveAsOutcome.Unknown, 0),
			(DocumentSaveAsOutcome.SavedAs, 1),
			(DocumentSaveAsOutcome.InvalidPath, 2),
			(DocumentSaveAsOutcome.StaleDocument, 3),
			(DocumentSaveAsOutcome.StaleDocumentInstance, 4),
			(DocumentSaveAsOutcome.DocumentNotFound, 5),
			(DocumentSaveAsOutcome.OperationInProgress, 6),
			(DocumentSaveAsOutcome.DestinationExists, 7),
			(DocumentSaveAsOutcome.DestinationInUse, 8),
			(DocumentSaveAsOutcome.DestinationBusy, 9),
			(DocumentSaveAsOutcome.ExternalFileConflict, 10),
			(DocumentSaveAsOutcome.WriteFailed, 11),
			(DocumentSaveAsOutcome.ReplacementStateUnknown, 12),
			(DocumentSaveAsOutcome.Canceled, 13)
		);
	}

	[TestMethod]
	public void DocumentDraftOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentDraftOutcome.Unknown, 0),
			(DocumentDraftOutcome.Written, 1),
			(DocumentDraftOutcome.Deleted, 2),
			(DocumentDraftOutcome.Canceled, 3),
			(DocumentDraftOutcome.Failed, 4)
		);
	}

	[TestMethod]
	public void FileDeleteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileDeleteOutcome.Unknown, 0),
			(FileDeleteOutcome.Deleted, 1),
			(FileDeleteOutcome.ExternalFileConflict, 2),
			(FileDeleteOutcome.DeleteFailed, 3),
			(FileDeleteOutcome.Canceled, 4)
		);
	}

	[TestMethod]
	public void FileDirectoryCreationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileDirectoryCreationOutcome.Unknown, 0),
			(FileDirectoryCreationOutcome.Created, 1),
			(FileDirectoryCreationOutcome.AlreadyExists, 2),
			(FileDirectoryCreationOutcome.CreateFailed, 3),
			(FileDirectoryCreationOutcome.Canceled, 4)
		);
	}

	[TestMethod]
	public void FileMoveOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileMoveOutcome.Unknown, 0),
			(FileMoveOutcome.Moved, 1),
			(FileMoveOutcome.DestinationExists, 2),
			(FileMoveOutcome.ExternalFileConflict, 3),
			(FileMoveOutcome.MoveFailed, 4),
			(FileMoveOutcome.MoveStateUnknown, 5),
			(FileMoveOutcome.Canceled, 6)
		);
	}

	[TestMethod]
	public void FileReplacementOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileReplacementOutcome.Unknown, 0),
			(FileReplacementOutcome.Replaced, 1),
			(FileReplacementOutcome.ExternalFileConflict, 2),
			(FileReplacementOutcome.DestinationExists, 3),
			(FileReplacementOutcome.ReplacementStateUnknown, 4),
			(FileReplacementOutcome.Failed, 5),
			(FileReplacementOutcome.Canceled, 6)
		);
	}

	[TestMethod]
	public void DocumentReplacementOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReplacementOutcome.Unknown, 0),
			(DocumentReplacementOutcome.ValidationFailed, 1),
			(DocumentReplacementOutcome.Completed, 2),
			(DocumentReplacementOutcome.Canceled, 3),
			(DocumentReplacementOutcome.PartiallyApplied, 4)
		);
	}

	[TestMethod]
	public void DocumentReplacementTargetOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReplacementTargetOutcome.Unknown, 0),
			(DocumentReplacementTargetOutcome.NotApplied, 1),
			(DocumentReplacementTargetOutcome.Applied, 2),
			(DocumentReplacementTargetOutcome.StateUnknown, 3)
		);
	}

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or (for non-flags enums) a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
