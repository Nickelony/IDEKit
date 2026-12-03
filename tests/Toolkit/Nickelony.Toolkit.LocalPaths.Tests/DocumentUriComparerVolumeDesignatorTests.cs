namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the drive letter, and the server and share of a UNC path, which Windows reads without regard to case
/// under any policy.
/// </summary>
[TestClass]
public sealed class DocumentUriComparerVolumeDesignatorTests
{
	private static readonly DocumentUriComparer s_sensitive = new DocumentIdentityPolicy
	{
		DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
	}.Comparer;

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void ADriveLetter_UnderACaseSensitiveDefault_NamesOneVolumeWhateverItsCase()
	{
		var lower = DocumentUri.FromLocalPath(@"c:\Work\A.cs");
		var upper = DocumentUri.FromLocalPath(@"C:\Work\A.cs");

		Assert.IsTrue(s_sensitive.Equals(lower, upper));
		Assert.AreEqual(0, s_sensitive.Compare(lower, upper));
		Assert.AreEqual(s_sensitive.GetHashCode(lower), s_sensitive.GetHashCode(upper));

		// The folders below the drive still follow the rule.
		Assert.IsFalse(s_sensitive.Equals(lower, DocumentUri.FromLocalPath(@"C:\Work\a.cs")));
		Assert.IsFalse(s_sensitive.Equals(lower, DocumentUri.FromLocalPath(@"C:\WORK\A.cs")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TheServerAndTheShareOfAUncPath_UnderACaseSensitiveDefault_NameOneVolumeWhateverTheirCase()
	{
		var first = DocumentUri.FromLocalPath(@"\\Server\Share\Work\A.cs");
		var second = DocumentUri.FromLocalPath(@"\\SERVER\share\Work\A.cs");

		Assert.IsTrue(s_sensitive.Equals(first, second));
		Assert.AreEqual(s_sensitive.GetHashCode(first), s_sensitive.GetHashCode(second));

		Assert.IsFalse(s_sensitive.Equals(first, DocumentUri.FromLocalPath(@"\\SERVER\share\work\A.cs")));
		Assert.IsFalse(s_sensitive.Equals(first, DocumentUri.FromLocalPath(@"\\SERVER\share2\Work\A.cs")));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void AFolderOnADrive_UnderACaseSensitiveDefault_HoldsThePathsOfTheDriveWhateverItsCase()
	{
		Assert.IsTrue(s_sensitive.IsFolderOrDescendant(@"C:\Work\Src\A.cs", @"c:\Work"));
		Assert.IsTrue(s_sensitive.TryGetRelativePath(@"C:\Work\Src\A.cs", @"c:\Work", out string relativePath));
		Assert.AreEqual(@"Src\A.cs", relativePath);

		Assert.IsFalse(s_sensitive.IsFolderOrDescendant(@"C:\Work\Src\A.cs", @"c:\WORK"));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void AVolumeRoot_NamesTheSameVolumeWhateverTheCaseOfItsDriveLetter()
	{
		var policy = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [@"c:\Work\wsl"] = LocalPathComparisonPolicy.CaseInsensitive },
		};

		// Under the volume the rule ignores case, so the two spellings are one document whichever spelling of the drive leads into it.
		Assert.IsTrue(policy.Comparer.Equals(DocumentUri.FromLocalPath(@"C:\Work\wsl\SRC\a.cs"), DocumentUri.FromLocalPath(@"c:\Work\wsl\src\A.cs")));
	}
}
