using System.Reflection;

namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class WritableFileTreeFileSystemDecoratorTests
{
	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	[TestMethod]
	public void AMemberThatIsNotOverridden_ForwardsToTheInnerFileSystem()
	{
		var decorator = new PassThroughFileSystem(_tree);

		string file = _tree.AddFile("folder/a.txt", length: 5);
		string folder = _tree.PathOf("folder");

		Assert.AreSequenceEqual([file], [.. decorator.ReadDirectory(folder).Select(entry => entry.FilePath)]);
		Assert.AreEqual(FileAttributes.Directory, decorator.GetAttributes(folder));
		Assert.IsTrue(decorator.DirectoryExists(folder));
		Assert.AreEqual(file, decorator.GetPathOnDisk(folder, "a.txt"));
		Assert.IsNull(decorator.ReadText(file));
		Assert.IsTrue(decorator.FileExists(file));
		Assert.AreEqual(5L, decorator.GetFileLength(file));
		Assert.AreEqual(_tree.GetLastWriteTimeUtc(file), decorator.GetLastWriteTimeUtc(file));

		_tree.HeldItem = file;
		Assert.AreEqual(file, decorator.FindHeldItem(folder));
	}

	[TestMethod]
	public void TheMembersThatChangeTheDisk_ForwardToTheInnerFileSystem()
	{
		var decorator = new PassThroughFileSystem(_tree);

		string folder = _tree.PathOf("folder");
		string file = _tree.PathOf("folder/a.txt");
		string moved = _tree.PathOf("folder/b.txt");
		string copied = _tree.PathOf("folder/c.txt");

		decorator.CreateDirectory(folder);
		decorator.CreateFile(file);
		decorator.Move(file, moved, overwrite: false);
		decorator.Copy(moved, copied, overwrite: false);
		decorator.Delete(moved, onlyIfEmpty: false);

		Assert.AreSequenceEqual(["folder", "folder/c.txt"], [.. _tree.Paths()]);

		string[] expected =
		[
			"create-folder folder",
			"create-file folder/a.txt",
			"move folder/a.txt -> folder/b.txt",
			"copy folder/b.txt -> folder/c.txt",
			"delete folder/b.txt",
		];

		Assert.AreSequenceEqual(expected, _tree.Log);
	}

	[TestMethod]
	public void AFailureOfTheInnerFileSystem_ReachesTheCaller()
	{
		var decorator = new PassThroughFileSystem(_tree);

		_ = Assert.ThrowsExactly<DirectoryNotFoundException>(() => decorator.ReadDirectory(_tree.PathOf("missing")));
	}

	[TestMethod]
	[DataRow(typeof(IFileTreeFileSystem))]
	[DataRow(typeof(IWritableFileTreeFileSystem))]
	public void EveryMemberOfTheInterfaces_IsAPublicVirtualMemberThatTheDecoratorDeclares(Type contract)
	{
		InterfaceMapping map = typeof(WritableFileTreeFileSystemDecorator).GetInterfaceMap(contract);

		Assert.IsNotEmpty(map.TargetMethods);

		for (int index = 0; index < map.TargetMethods.Length; index++)
		{
			MethodInfo? target = map.TargetMethods[index];
			string member = map.InterfaceMethods[index].Name;

			Assert.IsNotNull(target, $"{contract.Name}.{member} is not implemented by the decorator, so a default member would run instead.");
			Assert.AreEqual(typeof(WritableFileTreeFileSystemDecorator), target.DeclaringType, member);
			Assert.IsTrue(target is { IsPublic: true, IsVirtual: true, IsFinal: false }, $"{member} is public, virtual and not sealed.");
		}
	}

	[TestMethod]
	public void Constructor_WithoutAnInnerFileSystem_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new PassThroughFileSystem(null!));

	[TestMethod]
	public async Task ADecoratorThatOverridesDelete_ChangesOnlyTheDeleteAndTheServiceRecordsABarrier()
	{
		var recycled = new List<string>();
		var decorator = new RecyclingFileSystem(_tree, recycled);
		var service = new FileOperationService(fileSystem: decorator, namePolicy: FileNamePolicy.Windows);

		_ = _tree.AddFile("keep.txt");
		_ = await service.CreateAsync(_tree.Root, "a.txt", isFolder: false);

		FileOperationResult deleted = await service.DeleteAsync([Path.Combine(_tree.Root, "a.txt")]);

		Assert.IsTrue(deleted.Succeeded);
		Assert.AreSequenceEqual(["a.txt"], recycled.Select(path => Path.GetFileName(path)));
		Assert.AreSequenceEqual(["a.txt", "keep.txt"], [.. _tree.Paths()], "The override took the item, so the inner file system did not delete it.");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.NothingToApply, undo.Outcome);
		Assert.AreEqual("Nothing to undo after Delete a.txt.", undo.Message);
	}

	private sealed class PassThroughFileSystem(IWritableFileTreeFileSystem inner) : WritableFileTreeFileSystemDecorator(inner);

	private sealed class RecyclingFileSystem(IWritableFileTreeFileSystem inner, List<string> recycled) : WritableFileTreeFileSystemDecorator(inner)
	{
		public override void Delete(string path, bool onlyIfEmpty) => recycled.Add(path);
	}
}
