namespace Nickelony.Toolkit.LocalPaths.Tests;

[TestClass]
public sealed class DocumentUriTests
{
	private static readonly string s_base = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DocumentUriTests"));

	[TestMethod]
	public void FromLocalPath_IsAFileUriWithTheNormalizedPath()
	{
		string path = Path.Combine(path1: s_base, path2: "Sub Folder", path3: "..", path4: "a%41b #1.cs");

		DocumentUri uri = DocumentUri.FromLocalPath(path);

		Assert.IsTrue(uri.IsFile);
		Assert.AreEqual("file", uri.Scheme);
		Assert.AreEqual(LocalPath.Normalize(path), uri.LocalPath);
		Assert.AreEqual(FileUriConversion.FromPath(path), uri.ToString());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow(@"\\?\C:\Maps\Level.map", @"C:\Maps\Level.map")]
	[DataRow(@"\\?\UNC\server\share\Level.map", @"\\server\share\Level.map")]
	public void FromLocalPath_OnWindows_ForAnExtendedLengthPath_NamesTheSameDocumentAsItsStandardPath(string extendedPath, string standardPath)
	{
		DocumentUri extended = DocumentUri.FromLocalPath(extendedPath);
		DocumentUri standard = DocumentUri.FromLocalPath(standardPath);

		Assert.AreEqual(standardPath, extended.LocalPath);
		Assert.AreEqual(standard.ToString(), extended.ToString());
		Assert.IsTrue(new DocumentIdentityPolicy().Comparer.Equals(extended, standard));

		// The text of the URI reads back to the path the URI carries.
		Assert.IsTrue(DocumentUri.TryParse(extended.ToString(), FileUriAuthorityPolicy.AllowRemote, out DocumentUri? parsed));
		Assert.AreEqual(extended.LocalPath, parsed.LocalPath);
	}

	[TestMethod]
	public void FromLocalPath_WithARelativePath_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => DocumentUri.FromLocalPath(Path.Combine("relative", "a.cs")));
		Assert.ThrowsExactly<ArgumentException>(() => DocumentUri.FromLocalPath(" "));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentUri.FromLocalPath(null!));
	}

	[TestMethod]
	public void TryParse_TheTextOfAFileUri_RoundTripsThroughFileUriConversion()
	{
		string path = Path.Combine(s_base, "src", "Level 1 #2 100%.cs");
		string text = FileUriConversion.FromPath(path);

		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));
		Assert.AreEqual(text, uri.ToString());
		Assert.AreEqual(LocalPath.Normalize(path), uri.LocalPath);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	[DataRow("file:///c:/work/src/a.cs")]
	[DataRow("file:///c%3A/work/src/a.cs")]
	[DataRow("file:///c%3a/work/src/a.cs")]
	[DataRow("file:///C:/work/src/a.cs")]
	[DataRow("file:///C%3A/work/src/a.cs")]
	[DataRow("FILE:///c:/work/src/a.cs")]
	public void TryParse_EveryDriveColonSpelling_NamesOneDocumentWithOneWireText(string text)
	{
		DocumentIdentityPolicy policy = new();

		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));
		Assert.IsTrue(DocumentUri.TryParse("file:///c:/work/src/a.cs", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? reference));

		Assert.IsTrue(uri.IsFile);
		Assert.IsTrue(policy.Comparer.Equals(reference, uri));
		Assert.AreEqual(policy.Comparer.GetHashCode(reference), policy.Comparer.GetHashCode(uri));
		Assert.AreEqual(@"c:\work\src\a.cs", uri.LocalPath, ignoreCase: true);
		Assert.AreEqual(FileUriConversion.FromPath(uri.LocalPath), uri.ToString());
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void TryParse_WithARemoteAuthority_ReadsAUncPathOnlyWhenTheHostAllowsIt()
	{
		Assert.IsFalse(DocumentUri.TryParse("file://server/share/dir/a.cs", FileUriAuthorityPolicy.LocalOnly, out _));
		Assert.IsTrue(DocumentUri.TryParse("file://server/share/dir/a.cs", FileUriAuthorityPolicy.AllowRemote, out DocumentUri? uri));

		Assert.AreEqual(@"\\server\share\dir\a.cs", uri.LocalPath);
		Assert.AreEqual("file://server/share/dir/a.cs", uri.ToString());
		Assert.IsTrue(DocumentUri.TryParse(uri.ToString(), FileUriAuthorityPolicy.AllowRemote, out DocumentUri? again));
		Assert.AreEqual(uri.LocalPath, again.LocalPath);
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void TryParse_WithARemoteAuthority_IsRejectedOnUnixWhateverTheHostAllows()
	{
		Assert.IsFalse(DocumentUri.TryParse("file://server/share/dir/a.cs", FileUriAuthorityPolicy.LocalOnly, out _));
		Assert.IsFalse(DocumentUri.TryParse("file://server/share/dir/a.cs", FileUriAuthorityPolicy.AllowRemote, out _));
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
	public void TryParse_APosixFileUri_KeepsTheEscapedSpelling()
	{
		Assert.IsTrue(DocumentUri.TryParse("file:///home/user/My%20Dir/a%2541.lua", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));

		Assert.AreEqual("/home/user/My Dir/a%41.lua", uri.LocalPath);
		Assert.AreEqual("file:///home/user/My%20Dir/a%2541.lua", uri.ToString());
	}

	[TestMethod]
	public void TryParse_ALocalhostFileUri_IsLocalUnderEitherPolicy()
	{
		string text = FileUriConversion.FromPath(Path.Combine(s_base, "a.cs")).Replace("file:///", "file://localhost/", StringComparison.Ordinal);

		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));
		Assert.AreEqual(LocalPath.Normalize(Path.Combine(s_base, "a.cs")), uri.LocalPath);
	}

	[TestMethod]
	[DataRow("untitled:Untitled-1", "untitled", "untitled:Untitled-1")]
	[DataRow("UNTITLED:Untitled-1", "untitled", "untitled:Untitled-1")]
	[DataRow("git:/repo/src/A.cs?%7b%22ref%22%3a%22HEAD%22%7d", "git", "git:/repo/src/A.cs?%7B%22ref%22%3A%22HEAD%22%7D")]
	[DataRow("inmemory://Model/1", "inmemory", "inmemory://Model/1")]
	[DataRow("vscode-notebook-cell:/a.ipynb#W0sZmlsZQ%3d%3d", "vscode-notebook-cell", "vscode-notebook-cell:/a.ipynb#W0sZmlsZQ%3D%3D")]
	[DataRow("custom+v1.2:opaque%2", "custom+v1.2", "custom+v1.2:opaque%2")]
	public void TryParse_AnyOtherScheme_LowercasesTheSchemeAndUppercasesPercentEscapesOnly(string text, string scheme, string expected)
	{
		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri));

		Assert.AreEqual(scheme, uri.Scheme);
		Assert.AreEqual(expected, uri.ToString());
		Assert.IsFalse(uri.IsFile);
		Assert.IsNull(uri.LocalPath);
	}

	[TestMethod]
	[DataRow("git:/repo/A.cs?%7b%22ref%22%7d")]
	[DataRow("untitled:Untitled-1")]
	[DataRow("inmemory://Model/1")]
	public void TryParse_TheTextOfAnOpaqueUri_ParsesBackToTheSameText(string text)
	{
		Assert.IsTrue(DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? first));
		Assert.IsTrue(DocumentUri.TryParse(first.ToString(), FileUriAuthorityPolicy.AllowRemote, out DocumentUri? second));

		Assert.AreEqual(first.ToString(), second.ToString());
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("no-scheme")]
	[DataRow("/rooted/path.cs")]
	[DataRow(":Untitled-1")]
	[DataRow("1abc:x")]
	[DataRow("-abc:x")]
	[DataRow("a b:x")]
	[DataRow("untitled:")]
	[DataRow("git:/a b")]
	[DataRow("git:/a\tb")]
	[DataRow("git:/a\u007Fb")]
	[DataRow(" git:/a")]
	[DataRow("file:")]
	[DataRow(@"C:\Work\a.cs", DisplayName = "A Windows path is no URI with the scheme c")]
	[DataRow("c:/Work/a.cs", DisplayName = "A drive path with slashes is no URI with the scheme c")]
	[DataRow("c:a.cs", DisplayName = "A drive-relative path is no URI with the scheme c")]
	[DataRow("c:../../../Windows/win.ini", DisplayName = "A drive-relative path that climbs is no URI with the scheme c")]
	[DataRow("Z:..", DisplayName = "A drive-relative parent is no URI with the scheme z")]
	[DataRow("x:y", DisplayName = "Any one-letter scheme is a drive")]
	[DataRow(@"\\server\share\a.cs")]
	[DataRow(@"git:/repo\A.cs", DisplayName = "A backslash is no URI character")]
	public void TryParse_TextThatIsNoDocumentUri_ReturnsFalse(string? text)
	{
		Assert.IsFalse(DocumentUri.TryParse(text, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? uri));
		Assert.IsNull(uri);
	}

	[TestMethod]
	public void Untitled_IsAnOpaqueUriWithoutAPath()
	{
		DocumentUri uri = DocumentUri.Untitled("Untitled-1");

		Assert.AreEqual("untitled:Untitled-1", uri.ToString());
		Assert.AreEqual("untitled", uri.Scheme);
		Assert.IsFalse(uri.IsFile);
		Assert.IsNull(uri.LocalPath);
	}

	[TestMethod]
	public void Untitled_EscapesWhatAUriReserves()
	{
		DocumentUri uri = DocumentUri.Untitled("My file/1:%");

		Assert.AreEqual("untitled:My%20file%2F1%3A%25", uri.ToString());
		Assert.IsTrue(DocumentUri.TryParse(uri.ToString(), FileUriAuthorityPolicy.LocalOnly, out DocumentUri? parsed));
		Assert.AreEqual(uri.ToString(), parsed.ToString());
	}

	[TestMethod]
	public void Untitled_WithoutAName_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentUri.Untitled(null!));
		Assert.ThrowsExactly<ArgumentException>(() => DocumentUri.Untitled(string.Empty));
		Assert.ThrowsExactly<ArgumentException>(() => DocumentUri.Untitled("  "));
	}

	[TestMethod]
	public void Equality_OfTwoUrisBuiltFromOneSpelling_HoldsWhateverTheInstance()
	{
		string path = Path.Combine(s_base, "Equality", "a.cs");

		DocumentUri first = DocumentUri.FromLocalPath(path);
		DocumentUri second = DocumentUri.FromLocalPath(path);

		Assert.IsTrue(DocumentUri.TryParse(first.ToString(), FileUriAuthorityPolicy.LocalOnly, out DocumentUri? reparsed));

		Assert.AreNotSame(first, second);
		Assert.AreEqual(first, second);
		Assert.IsTrue(first == second);
		Assert.IsFalse(first != second);
		Assert.IsTrue(first.Equals((object)second));
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
		Assert.AreEqual(first, reparsed);
		Assert.AreEqual(first.GetHashCode(), reparsed.GetHashCode());
		Assert.AreEqual(DocumentUri.Untitled("Untitled-1"), DocumentUri.Untitled("Untitled-1"));
	}

	[TestMethod]
	public void Equality_ComparesTheNormalizedTextOrdinally_SoACaseVariantIsAnotherUriAndAPolicyWidensIt()
	{
		DocumentUri lower = DocumentUri.Untitled("scratch");
		DocumentUri upper = DocumentUri.Untitled("Scratch");
		DocumentUri file = DocumentUri.FromLocalPath(Path.Combine(s_base, "Equality", "a.cs"));
		DocumentUri fileVariant = DocumentUri.FromLocalPath(Path.Combine(s_base, "Equality", "A.cs"));

		Assert.AreNotEqual(lower, upper);
		Assert.AreNotEqual(file, fileVariant);
		Assert.IsFalse(file == fileVariant);
		Assert.IsFalse(file.Equals(null));
		Assert.IsFalse(file.Equals("not a uri"));
		Assert.IsTrue(new DocumentIdentityPolicy { FileDefault = LocalPathComparisonPolicy.CaseInsensitive }.Comparer.Equals(file, fileVariant));
	}

	[TestMethod]
	public void Equality_OfNullOperands_FollowsTheUsualRules()
	{
		DocumentUri uri = DocumentUri.Untitled("Untitled-1");
		DocumentUri? none = null;

		Assert.IsTrue(none == null);
		Assert.IsFalse(uri == none);
		Assert.IsFalse(none == uri);
		Assert.IsTrue(uri != none);
		Assert.IsFalse(none != null);
	}

	[TestMethod]
	public void ARecordWithAUri_ComparesByTheUriValue()
	{
		string path = Path.Combine(s_base, "Equality", "a.cs");
		Dictionary<DocumentUri, int> byUri = new() { [DocumentUri.FromLocalPath(path)] = 1 };

		Assert.IsTrue(byUri.TryGetValue(DocumentUri.FromLocalPath(path), out int value));
		Assert.AreEqual(1, value);
		Assert.AreEqual((DocumentUri.FromLocalPath(path), 3), (DocumentUri.FromLocalPath(path), 3));
	}
}
