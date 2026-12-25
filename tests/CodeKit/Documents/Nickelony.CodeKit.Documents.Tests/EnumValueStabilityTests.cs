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
	public void DocumentSaveOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentSaveOutcome.Unknown, 0),
			(DocumentSaveOutcome.Saved, 1),
			(DocumentSaveOutcome.StaleVersion, 2),
			(DocumentSaveOutcome.StaleInstance, 3),
			(DocumentSaveOutcome.DocumentNotFound, 4),
			(DocumentSaveOutcome.OperationInProgress, 5),
			(DocumentSaveOutcome.ExternalFileConflict, 6),
			(DocumentSaveOutcome.WriteFailed, 7),
			(DocumentSaveOutcome.ReplacementStateUnknown, 8),
			(DocumentSaveOutcome.Canceled, 9),
			(DocumentSaveOutcome.NotOnDisk, 10)
		);
	}

	[TestMethod]
	public void DocumentConflictResolutionModeValues_AreStable() =>
		AssertPinnedValues(
			(DocumentConflictResolutionMode.Unknown, 0),
			(DocumentConflictResolutionMode.ResolveWithDisk, 1),
			(DocumentConflictResolutionMode.ResolveWithLogical, 2)
		);

	[TestMethod]
	public void DocumentConflictResolutionOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentConflictResolutionOutcome.Unknown, 0),
			(DocumentConflictResolutionOutcome.ResolvedWithDisk, 1),
			(DocumentConflictResolutionOutcome.ResolvedWithLogical, 2),
			(DocumentConflictResolutionOutcome.StaleVersion, 3),
			(DocumentConflictResolutionOutcome.StaleInstance, 4),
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
			(DocumentDeleteOutcome.StaleVersion, 2),
			(DocumentDeleteOutcome.StaleInstance, 3),
			(DocumentDeleteOutcome.DocumentNotFound, 4),
			(DocumentDeleteOutcome.OperationInProgress, 5),
			(DocumentDeleteOutcome.ExternalFileConflict, 6),
			(DocumentDeleteOutcome.DeleteFailed, 7),
			(DocumentDeleteOutcome.Canceled, 8),
			(DocumentDeleteOutcome.NotOnDisk, 9)
		);
	}

	[TestMethod]
	public void DocumentFolderDeleteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentFolderDeleteOutcome.Unknown, 0),
			(DocumentFolderDeleteOutcome.Deleted, 1),
			(DocumentFolderDeleteOutcome.InvalidPath, 2),
			(DocumentFolderDeleteOutcome.OperationInProgress, 3),
			(DocumentFolderDeleteOutcome.ExternalFileConflict, 4),
			(DocumentFolderDeleteOutcome.DeleteFailed, 5),
			(DocumentFolderDeleteOutcome.Canceled, 6),
			(DocumentFolderDeleteOutcome.StaleVersion, 7)
		);
	}

	[TestMethod]
	public void DocumentFolderRenameOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentFolderRenameOutcome.Unknown, 0),
			(DocumentFolderRenameOutcome.Renamed, 1),
			(DocumentFolderRenameOutcome.Unchanged, 2),
			(DocumentFolderRenameOutcome.InvalidPath, 3),
			(DocumentFolderRenameOutcome.OperationInProgress, 4),
			(DocumentFolderRenameOutcome.ExternalFileConflict, 5),
			(DocumentFolderRenameOutcome.DestinationExists, 6),
			(DocumentFolderRenameOutcome.DestinationTracked, 7),
			(DocumentFolderRenameOutcome.DestinationBusy, 8),
			(DocumentFolderRenameOutcome.MoveFailed, 9),
			(DocumentFolderRenameOutcome.MoveStateUnknown, 10),
			(DocumentFolderRenameOutcome.Canceled, 11)
		);
	}

	[TestMethod]
	public void DocumentMutationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentMutationOutcome.Unknown, 0),
			(DocumentMutationOutcome.Changed, 1),
			(DocumentMutationOutcome.Unchanged, 2),
			(DocumentMutationOutcome.StaleVersion, 3),
			(DocumentMutationOutcome.StaleInstance, 4),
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
	public void DocumentCloseOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentCloseOutcome.Unknown, 0),
			(DocumentCloseOutcome.Closed, 1),
			(DocumentCloseOutcome.UnsavedChanges, 2),
			(DocumentCloseOutcome.StaleVersion, 3),
			(DocumentCloseOutcome.StaleInstance, 4),
			(DocumentCloseOutcome.DocumentNotFound, 5),
			(DocumentCloseOutcome.OperationInProgress, 6),
			(DocumentCloseOutcome.Canceled, 7)
		);
	}

	[TestMethod]
	public void DocumentReloadOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReloadOutcome.Unknown, 0),
			(DocumentReloadOutcome.Reloaded, 1),
			(DocumentReloadOutcome.Unchanged, 2),
			(DocumentReloadOutcome.StaleVersion, 3),
			(DocumentReloadOutcome.StaleInstance, 4),
			(DocumentReloadOutcome.DocumentNotFound, 5),
			(DocumentReloadOutcome.OperationInProgress, 6),
			(DocumentReloadOutcome.ExternalFileConflict, 7),
			(DocumentReloadOutcome.ReadFailed, 8),
			(DocumentReloadOutcome.Canceled, 9),
			(DocumentReloadOutcome.UnsavedChanges, 10),
			(DocumentReloadOutcome.NotOnDisk, 11),
			(DocumentReloadOutcome.FileMissing, 12),
			(DocumentReloadOutcome.BlockedByViews, 13)
		);
	}

	[TestMethod]
	public void DocumentRenameOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentRenameOutcome.Unknown, 0),
			(DocumentRenameOutcome.Renamed, 1),
			(DocumentRenameOutcome.Unchanged, 2),
			(DocumentRenameOutcome.InvalidPath, 3),
			(DocumentRenameOutcome.StaleVersion, 4),
			(DocumentRenameOutcome.StaleInstance, 5),
			(DocumentRenameOutcome.DocumentNotFound, 6),
			(DocumentRenameOutcome.OperationInProgress, 7),
			(DocumentRenameOutcome.ExternalFileConflict, 8),
			(DocumentRenameOutcome.DestinationExists, 9),
			(DocumentRenameOutcome.DestinationTracked, 10),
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
			(DocumentSaveAsOutcome.StaleVersion, 3),
			(DocumentSaveAsOutcome.StaleInstance, 4),
			(DocumentSaveAsOutcome.DocumentNotFound, 5),
			(DocumentSaveAsOutcome.OperationInProgress, 6),
			(DocumentSaveAsOutcome.DestinationExists, 7),
			(DocumentSaveAsOutcome.DestinationTracked, 8),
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
	public void FileWriteOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FileWriteOutcome.Unknown, 0),
			(FileWriteOutcome.Replaced, 1),
			(FileWriteOutcome.ExternalFileConflict, 2),
			(FileWriteOutcome.DestinationExists, 3),
			(FileWriteOutcome.ReplacementStateUnknown, 4),
			(FileWriteOutcome.WriteFailed, 5),
			(FileWriteOutcome.Canceled, 6)
		);
	}

	[TestMethod]
	public void DocumentReplacementOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(DocumentReplacementOutcome.Unknown, 0),
			(DocumentReplacementOutcome.ValidationFailed, 1),
			(DocumentReplacementOutcome.Applied, 2),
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
