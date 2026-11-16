using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Toolkit.QuickPick.Files.Tests;

/// <summary>
/// Covers the options of the files mode: the defaults, and the validation of each option when it is assigned.
/// </summary>
[TestClass]
public sealed class FileQuickPickOptionsTests
{
	[TestMethod]
	public void Default_ExcludesNothing() => Assert.IsEmpty(FileQuickPickOptions.Default.ExcludeGlobs);

	[TestMethod]
	public void Default_HoldsFiftyThousandFilesAndTheUnsavedText()
	{
		Assert.AreEqual(50_000, FileQuickPickOptions.Default.MaxFileCount);
		Assert.AreEqual("unsaved", FileQuickPickOptions.Default.UnsavedText);
	}

	[TestMethod]
	public void Default_TextsAreEnglish()
	{
		FileQuickPickOptions options = FileQuickPickOptions.Default;

		Assert.AreEqual("Files", options.Name);
		Assert.AreEqual("Type the name of a file to open", options.Placeholder);
		Assert.AreEqual("No matching files", options.EmptyText);
		Assert.AreEqual("recently opened", options.RecentGroupLabel);
		Assert.AreEqual("file results", options.FileGroupLabel);
	}

	[TestMethod]
	public void Texts_ANullTextThrowsAndANullGroupLabelDrawsNoSeparator()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileQuickPickOptions { Name = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileQuickPickOptions { Placeholder = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileQuickPickOptions { EmptyText = null! });
		Assert.IsNull(new FileQuickPickOptions { RecentGroupLabel = null }.RecentGroupLabel);
		Assert.IsNull(new FileQuickPickOptions { FileGroupLabel = null }.FileGroupLabel);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(int.MinValue)]
	public void MaxFileCount_ZeroOrNegative_Throws(int value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FileQuickPickOptions { MaxFileCount = value });

	[TestMethod]
	public void MaxFileCount_APositiveValue_IsKept()
	{
		Assert.AreEqual(1, new FileQuickPickOptions { MaxFileCount = 1 }.MaxFileCount);
		Assert.AreEqual(int.MaxValue, new FileQuickPickOptions { MaxFileCount = int.MaxValue }.MaxFileCount);
	}

	[TestMethod]
	public void UnsavedText_NullIsAllowedAndKept() => Assert.IsNull(new FileQuickPickOptions { UnsavedText = null }.UnsavedText);

	[TestMethod]
	public void ExcludeGlobs_AreCopiedWhenAssigned()
	{
		List<string> globs = ["bin"];
		FileQuickPickOptions options = new() { ExcludeGlobs = globs };

		globs.Add("obj");

		Assert.AreSequenceEqual(["bin"], options.ExcludeGlobs);
	}

	[TestMethod]
	public void ExcludeGlobs_NullListOrNullEntry_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileQuickPickOptions { ExcludeGlobs = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileQuickPickOptions { ExcludeGlobs = [null!] });
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void ExcludeGlobs_BlankEntry_Throws(string glob) =>
		Assert.ThrowsExactly<ArgumentException>(() => new FileQuickPickOptions { ExcludeGlobs = [glob] });
}
