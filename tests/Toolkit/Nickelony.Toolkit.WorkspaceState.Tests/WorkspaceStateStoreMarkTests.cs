using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Covers how a store marks the folder that it creates: the hidden attribute, the ignore file and the container folder
/// that holds a nested state folder.
/// </summary>
[TestClass]
public sealed class WorkspaceStateStoreMarkTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.ForCurrentPlatform;
	private static readonly JsonTypeInfo<FakeEntriesDocument> s_typeInfo = TestEntriesSerialization.Default.FakeEntriesDocument;

	public required TestContext TestContext { get; set; }
	private CancellationToken Token => TestContext.CancellationToken;

	// The attribute alone, not the dot of the name that hides a folder on a Unix-like system, where .NET reads the attribute from the name.
	private static bool IsHiddenByAttribute(string folderPath) =>
		OperatingSystem.IsWindows() && (File.GetAttributes(folderPath) & FileAttributes.Hidden) != 0;

	[TestMethod]
	public async Task DefaultOptions_HideNothingAndWriteNoIgnoreFile()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore plain = WorkspaceStateStore.CreateInWorkspace(temp.Path, ".state", s_policy);

		WorkspaceStateStore withDefault = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".other",
			pathComparison: s_policy,
			options: WorkspaceStateStoreOptions.Default
		);

		await plain.WriteAsync("a.bin", new byte[] { 1 }, Token);
		await withDefault.WriteAsync("a.bin", new byte[] { 1 }, Token);

		// The state file is the only entry of each folder.
		Assert.HasCount(1, Directory.GetFileSystemEntries(plain.StateFolderPath));
		Assert.HasCount(1, Directory.GetFileSystemEntries(withDefault.StateFolderPath));
		Assert.IsFalse(IsHiddenByAttribute(plain.StateFolderPath));
		Assert.IsFalse(IsHiddenByAttribute(withDefault.StateFolderPath));

		Assert.IsNull(WorkspaceStateStoreOptions.Default.IgnoreFileContent);
		Assert.IsNull(WorkspaceStateStoreOptions.Default.ContainerFolderName);
		Assert.IsFalse(WorkspaceStateStoreOptions.Default.HideFolder);
		Assert.AreEqual(".gitignore", WorkspaceStateStoreOptions.Default.IgnoreFileName);
	}

	[TestMethod]
	public async Task HideFolder_HidesTheStateFolderWhenTheWriteCreatesIt()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { HideFolder = true }
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.IsTrue(Directory.Exists(store.StateFolderPath));

		// Only Windows has the attribute, so any other platform stays visible by the attribute and the write still succeeds.
		Assert.AreEqual(OperatingSystem.IsWindows(), IsHiddenByAttribute(store.StateFolderPath));
	}

	[TestMethod]
	public async Task HideFolder_LeavesAFolderThatExistsAlone()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { HideFolder = true }
		);

		Directory.CreateDirectory(store.StateFolderPath);

		await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.IsFalse(IsHiddenByAttribute(store.StateFolderPath));
	}

	[TestMethod]
	public async Task IgnoreFile_IsWrittenIntoTheStateFolder_AsGivenWithoutAByteOrderMark()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { IgnoreFileContent = "*\r\n" }
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreSequenceEqual("*\r\n"u8.ToArray(), await File.ReadAllBytesAsync(Path.Combine(store.StateFolderPath, ".gitignore"), Token));
	}

	[TestMethod]
	public async Task IgnoreFile_WithAnotherName_IsWrittenUnderThatName()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { IgnoreFileName = ".hgignore", IgnoreFileContent = "syntax: glob\n*\n" }
		);

		await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual("syntax: glob\n*\n", await File.ReadAllTextAsync(Path.Combine(store.StateFolderPath, ".hgignore"), Token));
		Assert.IsFalse(File.Exists(Path.Combine(store.StateFolderPath, ".gitignore")));
	}

	[TestMethod]
	public async Task IgnoreFile_IsWrittenOnce_AndALaterWriteLeavesTheEditsOfTheUser()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { IgnoreFileContent = "*" }
		);

		string ignorePath = Path.Combine(store.StateFolderPath, ".gitignore");

		await store.WriteAsync("a.bin", new byte[] { 1 }, Token);
		await File.WriteAllTextAsync(ignorePath, "edited by the user", Token);

		await store.WriteAsync("b.bin", new byte[] { 2 }, Token);

		Assert.AreEqual("edited by the user", await File.ReadAllTextAsync(ignorePath, Token));

		// A user who deletes the ignore file keeps it deleted while the state folder exists.
		File.Delete(ignorePath);

		await store.WriteAsync("c.bin", new byte[] { 3 }, Token);

		Assert.IsFalse(File.Exists(ignorePath));
	}

	[TestMethod]
	public async Task IgnoreFile_ThatExistsBeforeTheStateFolder_IsNeverReplaced()
	{
		using var temp = new TemporaryFolder();

		string container = Directory.CreateDirectory(Path.Combine(temp.Path, ".tide")).FullName;
		string ignorePath = Path.Combine(container, ".gitignore");

		await File.WriteAllTextAsync(ignorePath, "/custom/\n", Token);

		var store = new WorkspaceStateStore(
			rootFolderPath: temp.Path,
			stateFolderPath: Path.Combine(container, "state"),
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { ContainerFolderName = ".tide", IgnoreFileContent = "/state/\n" }
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("/custom/\n", await File.ReadAllTextAsync(ignorePath, Token));
	}

	[TestMethod]
	public async Task ContainerFolder_ReceivesTheMarksOfANestedStateFolder()
	{
		using var temp = new TemporaryFolder();

		string container = Path.Combine(temp.Path, ".tide");
		string state = Path.Combine(container, "state");

		var store = new WorkspaceStateStore(
			rootFolderPath: temp.Path,
			stateFolderPath: state,
			pathComparison: s_policy,

			options: new WorkspaceStateStoreOptions
			{
				ContainerFolderName = ".tide",
				HideFolder = true,
				IgnoreFileContent = "/state/\n",
			}
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.AreEqual("/state/\n", await File.ReadAllTextAsync(Path.Combine(container, ".gitignore"), Token));
		Assert.AreEqual(OperatingSystem.IsWindows(), IsHiddenByAttribute(container));
		Assert.IsFalse(IsHiddenByAttribute(state));
		Assert.IsFalse(File.Exists(Path.Combine(state, ".gitignore")));
	}

	[TestMethod]
	public async Task ContainerFolder_ThatIsTheStateFolder_MarksIt()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { ContainerFolderName = ".state", IgnoreFileContent = "*" }
		);

		await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual("*", await File.ReadAllTextAsync(Path.Combine(store.StateFolderPath, ".gitignore"), Token));
	}

	[TestMethod]
	public async Task Marks_AreAppliedByTheWriteThatCreatesTheFolder_WhateverTheMember()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { IgnoreFileContent = "*" }
		);

		WorkspaceStateWriteResult result = await store.UpdateAsync(
			fileName: "entries.json",
			typeInfo: s_typeInfo,
			update: current => FakeEntriesDocument.With(current, "a", 1),
			cancellationToken: Token
		);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, result.Outcome);
		Assert.IsTrue(File.Exists(Path.Combine(store.StateFolderPath, ".gitignore")));
	}

	[TestMethod]
	public async Task ContainerFolder_ThatExistsAlready_IsMarkedWhenTheWriteCreatesTheStateFolder()
	{
		using var temp = new TemporaryFolder();

		string container = Directory.CreateDirectory(Path.Combine(temp.Path, ".tide")).FullName;

		var store = new WorkspaceStateStore(
			rootFolderPath: temp.Path,
			stateFolderPath: Path.Combine(container, "state"),
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { ContainerFolderName = ".tide", IgnoreFileContent = "/state/\n" }
		);

		await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual("/state/\n", await File.ReadAllTextAsync(Path.Combine(container, ".gitignore"), Token));
	}

	[TestMethod]
	public async Task AMarkThatFails_FailsTheWriteWithoutLeavingAnUnmarkedStateFolder()
	{
		using var temp = new TemporaryFolder();

		string container = Directory.CreateDirectory(Path.Combine(temp.Path, ".tide")).FullName;
		string state = Path.Combine(container, "state");

		// A folder holds the name of the ignore file, so the file can be neither created nor taken for an ignore file that exists.
		Directory.CreateDirectory(Path.Combine(container, ".gitignore"));

		var store = new WorkspaceStateStore(
			rootFolderPath: temp.Path,
			stateFolderPath: state,
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { ContainerFolderName = ".tide", IgnoreFileContent = "/state/\n" }
		);

		WorkspaceStateWriteResult result = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.Exception);

		// The next write must find the state folder missing and mark it again, so the failed write removed the folder it had created.
		Assert.IsFalse(Directory.Exists(state));
	}

	[TestMethod]
	public async Task AHideThatFails_WithoutAContainer_LeavesNoFolderBehind_AndTheNextWriteMarksTheFolder()
	{
		using var temp = new TemporaryFolder();

		string state = Path.Combine(temp.Path, ".state");
		string ignoreFile = Path.Combine(state, ".gitignore");
		bool failHide = true;
		List<bool> ignoreFileExistedWhenHiding = [];

		var store = new WorkspaceStateStore(
			normalizedRootFolderPath: LocalPath.Normalize(temp.Path),
			normalizedStateFolderPath: LocalPath.Normalize(state),
			pathComparison: s_policy,
			primitives: AtomicFilePrimitives.Default,
			options: new WorkspaceStateStoreOptions { HideFolder = true, IgnoreFileContent = "*\n" },
			hideFolder: _ =>
			{
				ignoreFileExistedWhenHiding.Add(File.Exists(ignoreFile));

				if (failHide)
					throw new UnauthorizedAccessException("The attribute cannot be set.");
			}
		);

		WorkspaceStateWriteResult failed = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Failed, failed.Outcome);

		// The folder holds nothing, so the write removed it, and a folder that stays would never be marked.
		Assert.IsFalse(Directory.Exists(state));

		failHide = false;

		WorkspaceStateWriteResult written = await store.WriteAsync("a.bin", new byte[] { 1 }, Token);

		Assert.AreEqual(WorkspaceStateWriteOutcome.Written, written.Outcome);
		Assert.AreEqual("*\n", await File.ReadAllTextAsync(ignoreFile, Token));

		// The folder is hidden before the ignore file exists, in the failed write and in the retry.
		CollectionAssert.AreEqual(new[] { false, false }, ignoreFileExistedWhenHiding);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("a/b")]
	[DataRow("..")]
	public void ContainerFolderName_ThatIsNoSingleName_Throws(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceStateStoreOptions { ContainerFolderName = name });

	[TestMethod]
	[DataRow("")]
	[DataRow("a/b")]
	[DataRow("..")]
	public void IgnoreFileName_ThatIsNoSingleName_Throws(string name) =>
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceStateStoreOptions { IgnoreFileName = name });

	[TestMethod]
	[DataRow("")]
	[DataRow("  \r\n")]
	public void IgnoreFileContent_ThatIsBlank_Throws(string content) =>
		Assert.ThrowsExactly<ArgumentException>(() => new WorkspaceStateStoreOptions { IgnoreFileContent = content });

	[TestMethod]
	public void ContainerFolder_ThatDoesNotHoldTheStateFolder_Throws()
	{
		using var temp = new TemporaryFolder();

		var options = new WorkspaceStateStoreOptions { ContainerFolderName = ".tide" };

		WorkspaceStateStore Create(string stateFolderPath) =>
			new(rootFolderPath: temp.Path, stateFolderPath, pathComparison: s_policy, options);

		// A sibling of the state folder, a folder that only shares a name prefix with it, and a state folder outside the root.
		Assert.ThrowsExactly<ArgumentException>(() => Create(Path.Combine(temp.Path, "other", "state")));
		Assert.ThrowsExactly<ArgumentException>(() => Create(Path.Combine(temp.Path, ".tide2", "state")));
		Assert.ThrowsExactly<ArgumentException>(() => Create(Path.Combine(Path.GetTempPath(), "outside-state")));

		// The folder name of CreateInWorkspace is the state folder, so a container of another name holds nothing.
		Assert.ThrowsExactly<ArgumentException>(() =>
			WorkspaceStateStore.CreateInWorkspace(
				rootFolderPath: temp.Path,
				folderName: ".state",
				pathComparison: s_policy,
				options
			)
		);
	}

	[TestMethod]
	public void ContainerFolder_IsComparedUnderThePolicyOfTheStore()
	{
		using var temp = new TemporaryFolder();

		var options = new WorkspaceStateStoreOptions { ContainerFolderName = ".TIDE" };
		string state = Path.Combine(temp.Path, ".tide", "state");

		WorkspaceStateStore Create(LocalPathComparisonPolicy pathComparison) =>
			new(rootFolderPath: temp.Path, stateFolderPath: state, pathComparison, options);

		Assert.ThrowsExactly<ArgumentException>(() => Create(LocalPathComparisonPolicy.CaseSensitive));
		Assert.AreEqual(state, Create(LocalPathComparisonPolicy.CaseInsensitive).StateFolderPath);
	}

	[TestMethod]
	public void CreatingAStoreWithOptions_TouchesNothingOnDisk()
	{
		using var temp = new TemporaryFolder();

		WorkspaceStateStore store = WorkspaceStateStore.CreateInWorkspace(
			rootFolderPath: temp.Path,
			folderName: ".state",
			pathComparison: s_policy,
			options: new WorkspaceStateStoreOptions { HideFolder = true, IgnoreFileContent = "*" }
		);

		Assert.IsFalse(Directory.Exists(store.StateFolderPath));
	}
}
