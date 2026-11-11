using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Client.Tests;

/// <summary>Covers the identity that coalesces diagnostics payloads: a file URI under the case rule of its volume, and any other text exactly.</summary>
[TestClass]
public sealed class DiagnosticsDocumentKeyTests
{
	private static readonly string s_folder = Path.Combine(Path.GetTempPath(), "diagnostics-key-tests");

	private static IEqualityComparer<DiagnosticsDocumentKey> Comparer(LocalPathComparisonPolicy fileDefault) =>
		DiagnosticsDocumentKey.CreateComparer(new DocumentIdentityPolicy { FileDefault = fileDefault });

	private static DiagnosticsDocumentKey KeyOf(string path) =>
		DiagnosticsDocumentKey.FromUri(FileUriConversion.FromPath(Path.Combine(s_folder, path)));

	[TestMethod]
	public void FromUri_ForAFileUri_NamesTheDocumentOfItsPath()
	{
		DiagnosticsDocumentKey key = KeyOf("a.lua");
		Assert.AreEqual(Path.Combine(s_folder, "a.lua"), key.Document?.LocalPath);
	}

	[TestMethod]
	public void FromUri_ForAnUntitledUri_NamesAnOpaqueDocument()
	{
		DiagnosticsDocumentKey key = DiagnosticsDocumentKey.FromUri("untitled:Untitled-1");

		Assert.IsNotNull(key.Document);
		Assert.IsNull(key.Document.LocalPath);
	}

	[TestMethod]
	public void FromUri_ForTextThatIsNoUri_NamesNoDocument()
	{
		DiagnosticsDocumentKey key = DiagnosticsDocumentKey.FromUri("not a uri");

		Assert.IsNull(key.Document);
		Assert.AreEqual("not a uri", key.Text);
	}

	[TestMethod]
	public void Comparer_ForTwoSpellingsOfTheDriveColon_FindsOneDocument()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows paths start with a drive.");

		IEqualityComparer<DiagnosticsDocumentKey> comparer = Comparer(LocalPathComparisonPolicy.CaseSensitive);

		DiagnosticsDocumentKey plain = DiagnosticsDocumentKey.FromUri("file:///C:/diagnostics-key/a.lua");
		DiagnosticsDocumentKey encoded = DiagnosticsDocumentKey.FromUri("file:///C%3A/diagnostics-key/a.lua");

		Assert.IsTrue(comparer.Equals(plain, encoded));
		Assert.AreEqual(comparer.GetHashCode(plain), comparer.GetHashCode(encoded));
	}

	[TestMethod]
	public void Comparer_ForFileUrisThatDifferOnlyByCase_FollowsTheCaseRule()
	{
		DiagnosticsDocumentKey upper = KeyOf("File.lua");
		DiagnosticsDocumentKey lower = KeyOf("file.lua");

		IEqualityComparer<DiagnosticsDocumentKey> insensitive = Comparer(LocalPathComparisonPolicy.CaseInsensitive);
		IEqualityComparer<DiagnosticsDocumentKey> sensitive = Comparer(LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsTrue(insensitive.Equals(upper, lower));
		Assert.AreEqual(insensitive.GetHashCode(upper), insensitive.GetHashCode(lower));
		Assert.IsFalse(sensitive.Equals(upper, lower));
	}

	[TestMethod]
	public void Comparer_ForFileUrisOfACaseSensitiveVolume_KeepsThemApartWhileTheRestFollowTheDefault()
	{
		string volume = Path.Combine(s_folder, "sensitive");

		IEqualityComparer<DiagnosticsDocumentKey> comparer = DiagnosticsDocumentKey.CreateComparer(
			new DocumentIdentityPolicy
			{
				FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
				Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
			}
		);

		Assert.IsFalse(comparer.Equals(KeyOf(Path.Combine("sensitive", "A.lua")), KeyOf(Path.Combine("sensitive", "a.lua"))));
		Assert.IsTrue(comparer.Equals(KeyOf("A.lua"), KeyOf("a.lua")));
	}

	[TestMethod]
	public void Comparer_ForOtherSchemes_ComparesTheExactTextEvenWhereFileNamesIgnoreCase()
	{
		IEqualityComparer<DiagnosticsDocumentKey> comparer = Comparer(LocalPathComparisonPolicy.CaseInsensitive);

		DiagnosticsDocumentKey first = DiagnosticsDocumentKey.FromUri("untitled:Untitled-1");
		DiagnosticsDocumentKey second = DiagnosticsDocumentKey.FromUri("untitled:untitled-1");

		Assert.IsFalse(comparer.Equals(first, second));
		Assert.IsTrue(comparer.Equals(first, DiagnosticsDocumentKey.FromUri("untitled:Untitled-1")));
	}

	[TestMethod]
	public void Comparer_ForTextThatIsNoUri_ComparesTheExactTextAndNeverEqualsADocument()
	{
		IEqualityComparer<DiagnosticsDocumentKey> comparer = Comparer(LocalPathComparisonPolicy.CaseInsensitive);

		DiagnosticsDocumentKey bad = DiagnosticsDocumentKey.FromUri("not a uri");

		Assert.IsTrue(comparer.Equals(bad, DiagnosticsDocumentKey.FromUri("not a uri")));
		Assert.IsFalse(comparer.Equals(bad, DiagnosticsDocumentKey.FromUri("NOT A URI")));
		Assert.IsFalse(comparer.Equals(bad, DiagnosticsDocumentKey.FromUri("untitled:not-a-uri")));
	}
}
