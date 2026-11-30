namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the check that shows a name to be absent from its folder before the walk reads it as a part that is created later,
/// on the real disk.
/// </summary>
[TestClass]
public sealed class FinalPathResolverAbsenceTests
{
	[TestMethod]
	public void IsAbsent_OfANameThatTheFolderDoesNotHold_IsTrue()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("other.txt");

		Assert.IsTrue(FinalPathResolver.IsAbsent(folder.PathOf("missing.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfANameThatTheFolderHolds_IsFalse()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("present.txt");

		Assert.IsFalse(FinalPathResolver.IsAbsent(file));
		Assert.IsFalse(FinalPathResolver.IsAbsent(folder.CreateFolder("present-folder")));
	}

	[TestMethod]
	public void IsAbsent_OfANameInAFolderThatDoesNotExist_IsTrue()
	{
		using var folder = new LinkedFolder();

		Assert.IsTrue(FinalPathResolver.IsAbsent(folder.PathOf("no-folder", "name.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfANameBelowAFile_IsTrue()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("file.txt");

		Assert.IsTrue(FinalPathResolver.IsAbsent(Path.Combine(file, "name.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfANameThatDiffersOnlyInCase_IsFalse()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("Present.TXT");

		// A volume that folds case would open the entry by this name, so the name is not shown to be absent on any volume.
		Assert.IsFalse(FinalPathResolver.IsAbsent(folder.PathOf("present.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfANameThatDiffersOnlyInUnicodeForm_IsFalse()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("café.txt");

		// The same name with a combining accent, which a volume that folds the Unicode form would open as the entry.
		Assert.IsFalse(FinalPathResolver.IsAbsent(folder.PathOf("café.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfANameThatCannotBeNormalized_IsFalse()
	{
		using var folder = new LinkedFolder();

		Assert.IsFalse(FinalPathResolver.IsAbsent(folder.PathOf("lone-surrogate-\ud800.txt")));
	}

	[TestMethod]
	public void IsAbsent_OfAVolumeRoot_IsFalse() => Assert.IsFalse(FinalPathResolver.IsAbsent(Path.GetPathRoot(Path.GetTempPath())!));

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
	public void TryResolveByLinks_OfAPathBelowAFolderThatCannotBeListed_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string locked = folder.CreateFolder("locked");
		string below = Path.Combine(locked, "link-or-file.txt");

		try
		{
			File.SetUnixFileMode(locked, UnixFileMode.None);

			// A process that may read the folder anyway, as the superuser may, gives the check nothing to refuse.
			if (CanList(locked))
				Assert.Inconclusive("The process may search the folder in spite of its mode.");

			Assert.IsFalse(FinalPathResolver.TryResolveByLinks(below, out string finalPath));
			Assert.AreEqual(string.Empty, finalPath);
			Assert.IsFalse(LocalPath.TryGetFinalPath(below, out _));
		}
		finally
		{
			File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	private static bool CanList(string folder)
	{
		try
		{
			_ = Directory.EnumerateFileSystemEntries(folder).Any();
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return false;
		}
	}
}
