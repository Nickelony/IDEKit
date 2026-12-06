using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class SidecarLineFileTests
{
	private const string SidecarExtension = ".bkmrk";

	private readonly List<TemporaryFolder> _directories = [];

	/// <summary>
	/// Restores the sidecar as the tolerant <see cref="SidecarLineFile.TryRestore"/> contract does, returning an empty
	/// list for a missing or unreadable sidecar. The restore scenarios assert the returned numbers;
	/// the <c>TryRestore_</c> tests cover the failure classification itself.
	/// </summary>
	private static IReadOnlyList<int> RestoreLines(string filePath, string sidecarExtension) =>
		SidecarLineFile.TryRestore(filePath, sidecarExtension, out IReadOnlyList<int> lineNumbers) ? lineNumbers : [];

	private string CreateTempPath(out string directory)
	{
		var temp = new TemporaryFolder("SidecarLineFileTests-");

		_directories.Add(temp);
		directory = temp.Path;

		return temp.GetFilePath("document.txt");
	}

	[TestCleanup]
	public void Cleanup()
	{
		// Best-effort removal of this instance's temporary directories only, so a concurrent test
		// run keeps its own fixtures.
		foreach (TemporaryFolder directory in _directories)
			directory.Dispose();

		_directories.Clear();
	}

	[TestMethod]
	public void Save_ThenRestore_RoundTripsLineNumbers()
	{
		string filePath = CreateTempPath(out _);

		bool saved = SidecarLineFile.Save(filePath, [1, 5, 9], SidecarExtension);
		Assert.IsTrue(saved);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);
		Assert.AreSequenceEqual([1, 5, 9], [.. restored]);
	}

	[TestMethod]
	public void Save_WritesOneLineNumberPerLineWithThePortableLineTerminator()
	{
		// The content is byte-identical on every platform: one invariant-culture line number per
		// line, each terminated by a single \n regardless of the platform line terminator.
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [1, 5, 9], SidecarExtension);

		Assert.AreEqual("1\n5\n9\n", File.ReadAllText(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension)));
	}

	[TestMethod]
	public void Save_WritesBomlessUtf8Bytes()
	{
		// The byte-level assertion pins the encoding: UTF-8 without a byte-order mark and LF endings.
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [1, 5, 9], SidecarExtension);

		byte[] bytes = File.ReadAllBytes(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension));

		Assert.AreSequenceEqual(Encoding.UTF8.GetBytes("1\n5\n9\n"), bytes);
	}

	[TestMethod]
	[DoNotParallelize]
	public void SaveAndRestore_UnderNonInvariantCulture_WritesInvariantDigits()
	{
		// Entries are written and parsed with the invariant culture, so the current culture cannot
		// change the sidecar contents.
		string filePath = CreateTempPath(out _);

		CultureInfo originalCulture = CultureInfo.CurrentCulture;
		CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
			CultureInfo.CurrentUICulture = new CultureInfo("ar-SA");

			Assert.IsTrue(SidecarLineFile.Save(filePath, [1, 5, 9], SidecarExtension));
			Assert.AreSequenceEqual([1, 5, 9], [.. RestoreLines(filePath, SidecarExtension)]);
			Assert.AreSequenceEqual(["1", "5", "9"], File.ReadAllLines(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension)));
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}

	[TestMethod]
	public void Save_DuplicatesAndUnsortedInput_AreNormalized()
	{
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [9, 1, 5, 1], SidecarExtension);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);
		Assert.AreSequenceEqual([1, 5, 9], [.. restored]);
	}

	[TestMethod]
	public void Save_EmptySet_DeletesExistingSidecar()
	{
		string filePath = CreateTempPath(out _);
		SidecarLineFile.Save(filePath, [1, 2], SidecarExtension);

		Assert.IsTrue(File.Exists(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension)));

		SidecarLineFile.Save(filePath, [], SidecarExtension);

		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension)));
		Assert.IsEmpty(RestoreLines(filePath, SidecarExtension));
	}

	[TestMethod]
	public void Save_EmptyFilePath_ReturnsFalse()
	{
		bool saved = SidecarLineFile.Save(string.Empty, [1], SidecarExtension);
		Assert.IsFalse(saved);
	}

	[TestMethod]
	public void Save_InvalidPath_ReturnsFalseAndRestoresNothing()
	{
		// A path the file system rejects is reported as a failed operation, matching TryRestore.
		Assert.IsFalse(SidecarLineFile.Save("bad\0name.txt", [1], SidecarExtension));
		Assert.IsEmpty(RestoreLines("bad\0name.txt", SidecarExtension));
	}

	[TestMethod]
	public void TryRestore_InvalidEntries_AreSkipped()
	{
		string filePath = CreateTempPath(out _);
		File.WriteAllLines(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension), ["1", "abc", "2", "-3", "0"]);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);

		// Invalid and non-positive entries are ignored.
		Assert.AreSequenceEqual([1, 2], [.. restored]);
	}

	[TestMethod]
	public void GetSidecarPath_CustomExtension_IsHonored() => Assert.AreEqual("doc.txt.bkmrk", SidecarLineFile.GetSidecarPath("doc.txt", ".bkmrk"));

	[TestMethod]
	public void GetSidecarPath_BlankExtension_Throws()
	{
		// A blank extension must not degenerate to the document path, so it is rejected instead of
		// falling back to any default.
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", string.Empty));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", "   "));
	}

	[TestMethod]
	public void GetSidecarPath_BlankFilePath_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("   ", SidecarExtension));

	[TestMethod]
	public void GetSidecarPath_TrailingDirectorySeparator_Throws()
	{
		// A trailing separator names a directory; concatenating would silently place the sidecar
		// inside that directory instead of next to a document.
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt" + Path.DirectorySeparatorChar, SidecarExtension));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt" + Path.AltDirectorySeparatorChar, SidecarExtension));
	}

	[TestMethod]
	public void Save_TrailingDirectorySeparator_ReturnsFalse()
	{
		string directoryPath = CreateTempPath(out _) + Path.DirectorySeparatorChar;
		Assert.IsFalse(SidecarLineFile.Save(directoryPath, [1], SidecarExtension));
	}

	[TestMethod]
	public void TryRestore_TrailingDirectorySeparator_ReturnsEmpty()
	{
		string directoryPath = CreateTempPath(out _) + Path.DirectorySeparatorChar;
		Assert.IsEmpty(RestoreLines(directoryPath, SidecarExtension));
	}

	[TestMethod]
	public void Save_BlankExtension_Throws()
	{
		string filePath = CreateTempPath(out _);

		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.Save(filePath, [2], sidecarExtension: string.Empty));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.TryRestore(filePath, sidecarExtension: string.Empty, out _));
	}

	[TestMethod]
	public void Save_ReplacesSidecarWithoutLeavingTemporaryFile()
	{
		string filePath = CreateTempPath(out string directory);

		SidecarLineFile.Save(filePath, [1], SidecarExtension);
		SidecarLineFile.Save(filePath, [1, 2], SidecarExtension);

		Assert.IsEmpty(Directory.GetFiles(directory, "*.tmp"));
		Assert.AreSequenceEqual([1, 2], [.. RestoreLines(filePath, SidecarExtension)]);
	}

	[TestMethod]
	public void Save_NonPositiveLineNumbers_AreIgnoredWhileValidNumbersRemain()
	{
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [1, 0, -3, 2], SidecarExtension);

		Assert.AreSequenceEqual([1, 2], [.. RestoreLines(filePath, SidecarExtension)]);
	}

	[TestMethod]
	public void Save_DegenerateSet_FailsAndKeepsExistingSidecar()
	{
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [3, 7], SidecarExtension);

		string sidecarPath = SidecarLineFile.GetSidecarPath(filePath, SidecarExtension);

		// A non-empty set whose entries are all below one is a caller bug: the save fails and the
		// healthy sidecar stays intact instead of being deleted by the degenerate set.
		Assert.IsFalse(SidecarLineFile.Save(filePath, [0, -1], SidecarExtension));
		Assert.IsTrue(File.Exists(sidecarPath));
		Assert.AreSequenceEqual([3, 7], [.. RestoreLines(filePath, SidecarExtension)]);
	}

	[TestMethod]
	public void GetSidecarPath_ExtensionWithoutLeadingDot_IsNormalized()
	{
		Assert.AreEqual("doc.txt.bkmrk", SidecarLineFile.GetSidecarPath("doc.txt", "bkmrk"));
		Assert.AreEqual("doc.txt.bkmrk", SidecarLineFile.GetSidecarPath("doc.txt", " .bkmrk "));
	}

	[TestMethod]
	public void GetSidecarPath_DegenerateExtension_Throws()
	{
		// A trailing dot is stripped by Windows, so raw "." would make the sidecar path resolve to
		// the document itself; separators would target a different directory.
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", "."));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", ".."));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", ".bkmrk."));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", "bkmrk\\x"));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.GetSidecarPath("doc.txt", "bkmrk/x"));
	}

	[TestMethod]
	public void ValidateExtension_ValidExtension_DoesNotThrow()
	{
		SidecarLineFile.ValidateExtension(".bkmrk");
		SidecarLineFile.ValidateExtension("bkmrk");
		SidecarLineFile.ValidateExtension(" .bkmrk ");
	}

	[TestMethod]
	public void ValidateExtension_Blank_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.ValidateExtension(string.Empty));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.ValidateExtension("   "));
	}

	[TestMethod]
	[DataRow(".bkmrk:stream")]
	[DataRow(".bkmrk*")]
	[DataRow(".bkmrk?")]
	[DataRow(".bkmrk\"x")]
	[DataRow(".bkmrk<x")]
	[DataRow(".bkmrk>x")]
	[DataRow(".bkmrk|x")]
	[DataRow(".bkmrk\tx")]
	[DataRow(".bkmrk\nx")]
	public void ValidateExtension_PortableRejectedCharacters_ThrowOnEveryPlatform(string extension)
	{
		// The rejected set is fixed rather than platform-dependent, so the same extension is
		// accepted or rejected on every operating system.
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.ValidateExtension(extension));
	}

	[TestMethod]
	public void Save_DegenerateExtension_Throws()
	{
		string filePath = CreateTempPath(out _);

		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.Save(filePath, [1], sidecarExtension: "."));
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.TryRestore(filePath, sidecarExtension: ".", out _));
	}

	[TestMethod]
	public void Save_MissingParentDirectory_ReturnsFalse()
	{
		string filePath = CreateTempPath(out string directory);
		string missingDirectoryPath = Path.Combine(directory, "missing", "document.txt");

		Assert.IsFalse(SidecarLineFile.Save(missingDirectoryPath, [1], SidecarExtension));
		Assert.IsEmpty(RestoreLines(missingDirectoryPath, SidecarExtension));
	}

	[TestMethod]
	public void TryRestore_DuplicateAndUnsortedEntries_AreNormalized()
	{
		string filePath = CreateTempPath(out _);

		File.WriteAllLines(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension), ["5", "1", "1", "2"]);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);

		Assert.AreSequenceEqual([1, 2, 5], [.. restored]);
	}

	[TestMethod]
	public void TryRestore_WhitespacePaddedEntries_AreParsed()
	{
		string filePath = CreateTempPath(out _);
		File.WriteAllLines(SidecarLineFile.GetSidecarPath(filePath, SidecarExtension), [" 5 ", "\t2\t"]);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);

		Assert.AreSequenceEqual([2, 5], [.. restored]);
	}

	[TestMethod]
	public void Save_ConcurrentSaves_LeaveOneCompleteSidecarWithoutTemporaryFiles()
	{
		string filePath = CreateTempPath(out string directory);
		bool[] results = new bool[8];

		Parallel.For(0, results.Length, i => results[i] = SidecarLineFile.Save(filePath, [i + 1], SidecarExtension));

		// Concurrent saves cannot corrupt the sidecar: at least one save succeeds, the surviving
		// sidecar is one complete save, and the folder holds that sidecar and nothing else. A save that loses a
		// replacement race reports false instead of retrying, so not every result must be true.
		Assert.Contains(result => result, results);

		IReadOnlyList<int> restored = RestoreLines(filePath, SidecarExtension);

		Assert.HasCount(1, restored);
		Assert.IsTrue(restored[0] is >= 1 and <= 8);

		string[] files = Directory.GetFiles(directory);

		Assert.HasCount(1, files, string.Join(", ", files.Select(Path.GetFileName)));
	}

	[TestMethod]
	[DataRow(AtomicWriteOutcome.Failed)]
	[DataRow(AtomicWriteOutcome.PublishStateUnknown)]
	[DataRow(AtomicWriteOutcome.Rejected)]
	[DataRow(AtomicWriteOutcome.Canceled)]
	public void Save_WhenTheAtomicWriteDoesNotComplete_ReturnsFalseAndKeepsThePreviousContents(AtomicWriteOutcome outcome)
	{
		string filePath = CreateTempPath(out _);

		SidecarLineFile.Save(filePath, [1], SidecarExtension);

		// The injected outcome stands in for a destination another handle holds open without sharing -
		// the way a replace fails on an otherwise healthy machine, and one the file system cannot be
		// made to produce on every platform. Every outcome but a completed write is a failed save.
		var fileSystem = new ThrowingSidecarFileSystem
		{
			WriteOutcome = outcome,
			WriteFailureMessage = "The destination is held open by another handle.",
		};

		bool saved = SidecarLineFile.SaveWithFileSystem(filePath, lineNumbers: [1, 2], SidecarExtension, fileSystem);

		Assert.IsFalse(saved);
		Assert.AreSequenceEqual([1], [.. RestoreLines(filePath, SidecarExtension)]);
	}

	[TestMethod]
	public void Save_WhenTheWriterKeepsAStagedFile_DeletesItAndReturnsFalse()
	{
		string filePath = CreateTempPath(out string directory);
		string stagedPath = Path.Combine(directory, ".kept.tmp");

		File.WriteAllText(stagedPath, "2\n");

		var fileSystem = new ThrowingSidecarFileSystem { WriteOutcome = AtomicWriteOutcome.PublishStateUnknown, WriteStagedFilePath = stagedPath };

		bool saved = SidecarLineFile.SaveWithFileSystem(filePath, lineNumbers: [2], SidecarExtension, fileSystem);

		Assert.IsFalse(saved);
		Assert.IsFalse(File.Exists(stagedPath), "The staged file would stay hidden in the folder of the document.");
	}

	[TestMethod]
	public void Save_OverAnExistingSidecar_ReplacesItWithoutLeavingATemporaryFile()
	{
		string filePath = CreateTempPath(out string directory);

		Assert.IsTrue(SidecarLineFile.Save(filePath, [1, 2], SidecarExtension));
		Assert.IsTrue(SidecarLineFile.Save(filePath, [7], SidecarExtension));

		Assert.AreSequenceEqual([7], [.. RestoreLines(filePath, SidecarExtension)]);
		Assert.IsEmpty(Directory.GetFiles(directory, "*.tmp"));
	}

	[TestMethod]
	public void Save_SidecarPathIsDirectory_ReturnsFalseAndCleansUpTemporaryFile()
	{
		string filePath = CreateTempPath(out string directory);
		string sidecarPath = SidecarLineFile.GetSidecarPath(filePath, SidecarExtension);

		// A directory at the sidecar path makes the replace step fail on every OS, which exercises
		// the same recovery path without relying on platform-specific lock behavior.
		Directory.CreateDirectory(sidecarPath);

		bool saved = SidecarLineFile.Save(filePath, [1, 2], SidecarExtension);

		Assert.IsFalse(saved);
		Assert.IsEmpty(Directory.GetFiles(directory, "*.tmp"));
	}

	[TestMethod]
	public void TryRestore_MissingSidecar_SucceedsWithNoLines()
	{
		using var directory = new TemporaryFolder("SidecarLineFileTests-");

		string documentPath = directory.GetFilePath("doc.txt");

		Assert.IsTrue(SidecarLineFile.TryRestore(documentPath, ".bkmrk", out IReadOnlyList<int> lineNumbers));
		Assert.IsEmpty(lineNumbers);
	}

	[TestMethod]
	public void TryRestore_BlankPath_ReportsFailure()
	{
		Assert.IsFalse(SidecarLineFile.TryRestore("   ", ".bkmrk", out IReadOnlyList<int> lineNumbers));
		Assert.IsEmpty(lineNumbers);
	}

	[TestMethod]
	public void TryRestore_DirectoryOccupiesTheSidecarPath_ReportsFailure()
	{
		using var directory = new TemporaryFolder("SidecarLineFileTests-");
		string documentPath = directory.GetFilePath("doc.txt");

		// A directory at the sidecar path can never hold saved line numbers, so the restore reports
		// a storage failure instead of "nothing was saved".
		Directory.CreateDirectory(SidecarLineFile.GetSidecarPath(documentPath, ".bkmrk"));

		Assert.IsFalse(SidecarLineFile.TryRestore(documentPath, ".bkmrk", out IReadOnlyList<int> lineNumbers));
		Assert.IsEmpty(lineNumbers);
	}

	[TestMethod]
	public void TryRestore_WhenTheReadFails_ReportsFailure()
	{
		using var directory = new TemporaryFolder("SidecarLineFileTests-");
		string documentPath = directory.GetFilePath("doc.txt");

		Assert.IsTrue(SidecarLineFile.Save(documentPath, [1, 2], ".bkmrk"));

		// The injected failure stands in for a sidecar another handle holds open without sharing, so the
		// branch is pinned on every platform. An unreadable sidecar is a storage failure, not "nothing
		// was saved".
		var fileSystem = new ThrowingSidecarFileSystem { ReadFailureMessage = "The sidecar is held open by another handle." };

		using var logger = new RecordingLogger();

		Assert.IsFalse(
			SidecarLineFile.TryRestoreWithFileSystem(
				filePath: documentPath,
				sidecarExtension: ".bkmrk",
				out IReadOnlyList<int> lineNumbers,
				fileSystem,
				logger
			)
		);

		Assert.IsEmpty(lineNumbers);

		RecordingLogger.LogEntry entry = logger.Entries.Single();

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("could not be read", entry.Message);
		Assert.IsNotNull(entry.ExceptionMessage);
		Assert.Contains("held open", entry.ExceptionMessage);
	}

	[TestMethod]
	public void TryRestore_ByteOrderMarkAndLoneCrTerminator_AreAccepted()
	{
		using var directory = new TemporaryFolder("SidecarLineFileTests-");
		string documentPath = directory.GetFilePath("doc.txt");

		// The read honors a byte-order mark and accepts any line terminator, including a lone CR.
		File.WriteAllText(SidecarLineFile.GetSidecarPath(documentPath, ".bkmrk"), "4\r2", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

		Assert.IsTrue(SidecarLineFile.TryRestore(documentPath, ".bkmrk", out IReadOnlyList<int> restored));

		Assert.AreSequenceEqual([2, 4], [.. restored]);
	}

	[TestMethod]
	public void Rename_MovesTheNumbersToTheNewSidecarAndDeletesTheOldOne()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [3, 1, 8], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		Assert.AreSequenceEqual([1, 3, 8], [.. RestoreLines(newPath, SidecarExtension)]);
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(oldPath, SidecarExtension)));
		Assert.IsEmpty(Directory.GetFiles(directory, ".*.tmp"));
	}

	[TestMethod]
	public void Rename_ReplacesASidecarThatSitsAtTheNewPath()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [4], SidecarExtension);
		SidecarLineFile.Save(newPath, [9, 10], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		Assert.AreSequenceEqual([4], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_OfADocumentWithNoSidecar_DeletesTheSidecarAtTheNewPath()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		// A deleted document left this sidecar behind, and it must not come back with the document that takes the name.
		SidecarLineFile.Save(newPath, [6], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		Assert.IsEmpty(RestoreLines(newPath, SidecarExtension));
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(newPath, SidecarExtension)));
	}

	[TestMethod]
	public void Rename_OfADocumentWhoseSidecarHoldsNoValidNumber_DeletesBothSidecars()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");
		string oldSidecarPath = SidecarLineFile.GetSidecarPath(oldPath, SidecarExtension);

		File.WriteAllText(oldSidecarPath, "text\n0\n-4\n");
		SidecarLineFile.Save(newPath, [6], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		Assert.IsFalse(File.Exists(oldSidecarPath));
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(newPath, SidecarExtension)));
	}

	[TestMethod]
	public void Rename_OfADocumentWithNoSidecar_WhenTheDeleteOfTheNewSidecarFails_ReturnsFalse()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(newPath, [6], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem { DeleteFailureMessage = "The new sidecar is held open by another handle." };

		Assert.IsFalse(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual([6], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_OnOneVolume_MovesTheSidecarInOneStepAndNeverHoldsBothNames()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [3, 1], SidecarExtension);
		SidecarLineFile.Save(newPath, [9], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem();

		Assert.IsTrue(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual(
			["Move"],
			[.. fileSystem.Operations],
			"The rename on one volume must be a single move, never a write followed by a delete."
		);

		Assert.AreSequenceEqual([1, 3], [.. RestoreLines(newPath, SidecarExtension)]);
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(oldPath, SidecarExtension)));
	}

	[TestMethod]
	public void Rename_OnOneVolume_WhenTheMoveFails_ReturnsFalseAndLeavesBothSidecarsAsTheyWere()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [3, 1], SidecarExtension);
		SidecarLineFile.Save(newPath, [9], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem { MoveFailureMessage = "The sidecar is held open by another handle." };

		Assert.IsFalse(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual([1, 3], [.. RestoreLines(oldPath, SidecarExtension)]);
		Assert.AreSequenceEqual([9], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_BetweenVolumes_WritesTheNewSidecarAndThenDeletesTheOldOne()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [3, 1], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem { SameVolume = false };

		Assert.IsTrue(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual(["WriteAllText", "Delete"], [.. fileSystem.Operations]);
		Assert.AreSequenceEqual([1, 3], [.. RestoreLines(newPath, SidecarExtension)]);
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(oldPath, SidecarExtension)));
	}

	[TestMethod]
	public void FileSystemSharesVolume_IsTrueForTwoPathsOfOneFolder()
	{
		string path = CreateTempPath(out string directory);
		Assert.IsTrue(SidecarFileSystem.Default.SharesVolume(path, Path.Combine(directory, "sub", "other.txt")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void FileSystemSharesVolume_IsFalseForTwoDrives() =>
		Assert.IsFalse(SidecarFileSystem.Default.SharesVolume(@"C:\one\a.txt", @"D:\two\b.txt"));

	[TestMethod]
	public void Rename_ToAnotherFolder_MovesTheSidecarAcross()
	{
		string oldPath = CreateTempPath(out _);
		using var other = new TemporaryFolder("SidecarLineFileTests-");
		string newPath = other.GetFilePath("document.txt");
		SidecarLineFile.Save(oldPath, [2], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		Assert.AreSequenceEqual([2], [.. RestoreLines(newPath, SidecarExtension)]);
		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(oldPath, SidecarExtension)));
	}

	[TestMethod]
	[DataRow(AtomicWriteOutcome.Failed)]
	[DataRow(AtomicWriteOutcome.PublishStateUnknown)]
	[DataRow(AtomicWriteOutcome.Canceled)]
	public void Rename_WhenTheWriteDoesNotComplete_ReturnsFalseAndLeavesTheOldSidecarWhole(AtomicWriteOutcome outcome)
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [1, 2], SidecarExtension);
		SidecarLineFile.Save(newPath, [7], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem { SameVolume = false, WriteOutcome = outcome };

		Assert.IsFalse(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual([1, 2], [.. RestoreLines(oldPath, SidecarExtension)]);
		Assert.AreSequenceEqual([7], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_WhenTheDeleteFails_ReturnsFalseAndLeavesBothSidecars()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [5], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem
		{
			SameVolume = false,
			DeleteFailureMessage = "The old sidecar is held open by another handle.",
		};

		Assert.IsFalse(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.AreSequenceEqual([5], [.. RestoreLines(oldPath, SidecarExtension)]);
		Assert.AreSequenceEqual([5], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_WhenTheOldSidecarCannotBeRead_ReturnsFalseAndWritesNothing()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "renamed.txt");

		SidecarLineFile.Save(oldPath, [5], SidecarExtension);

		var fileSystem = new ThrowingSidecarFileSystem { ReadFailureMessage = "The old sidecar is held open by another handle." };

		Assert.IsFalse(SidecarLineFile.RenameWithFileSystem(oldFilePath: oldPath, newFilePath: newPath, SidecarExtension, fileSystem));

		Assert.IsFalse(File.Exists(SidecarLineFile.GetSidecarPath(newPath, SidecarExtension)));
		Assert.AreSequenceEqual([5], [.. RestoreLines(oldPath, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_ToTheSamePath_KeepsTheSidecar()
	{
		string path = CreateTempPath(out _);
		SidecarLineFile.Save(path, [3], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(path, path, SidecarExtension));

		Assert.AreSequenceEqual([3], [.. RestoreLines(path, SidecarExtension)]);
	}

	[TestMethod]
	public void Rename_ToAPathThatDiffersInCaseOnly_KeepsTheNumbers()
	{
		string oldPath = CreateTempPath(out string directory);
		string newPath = Path.Combine(directory, "DOCUMENT.TXT");

		SidecarLineFile.Save(oldPath, [3], SidecarExtension);

		Assert.IsTrue(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

		// On a file system that ignores case, both paths name one sidecar, which must survive; elsewhere the rename moves it.
		Assert.AreSequenceEqual([3], [.. RestoreLines(newPath, SidecarExtension)]);
	}

	[TestMethod]
	[DataRow("", "x.txt")]
	[DataRow("   ", "x.txt")]
	[DataRow("x.txt", "")]
	[DataRow("x.txt", "   ")]
	public void Rename_OfABlankPath_ReturnsFalse(string oldPath, string newPath) =>
		Assert.IsFalse(SidecarLineFile.Rename(oldPath, newPath, SidecarExtension));

	[TestMethod]
	public void Rename_OfAPathThatEndsInASeparator_ReturnsFalse()
	{
		string path = CreateTempPath(out string directory);

		Assert.IsFalse(SidecarLineFile.Rename(path, directory + Path.DirectorySeparatorChar, SidecarExtension));
		Assert.IsFalse(SidecarLineFile.Rename(directory + Path.DirectorySeparatorChar, path, SidecarExtension));
	}

	[TestMethod]
	public void Rename_WithABlankExtension_Throws()
	{
		string path = CreateTempPath(out string directory);
		Assert.ThrowsExactly<ArgumentException>(() => SidecarLineFile.Rename(path, Path.Combine(directory, "renamed.txt"), " "));
	}
}
