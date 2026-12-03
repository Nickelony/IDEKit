using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Editor.Tests.NavigationHistoryTestHost;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class NavigationHistoryIdentityTests
{
	// A case-sensitive volume inside a platform whose files are otherwise case-insensitive, such as a Linux volume mounted on Windows.
	private static readonly DocumentIdentityPolicy s_caseSensitiveVolume = new()
	{
		DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
		VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [Folder] = LocalPathComparisonPolicy.CaseSensitive },
	};

	private static readonly DocumentIdentityPolicy s_caseInsensitive = new() { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive };

	[TestMethod]
	public void Observe_OnACaseSensitiveVolume_TwoSpellingsAreTwoDocuments()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseSensitiveVolume });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri lower = host.Open("file.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(lower, 6);

		// A case-insensitive comparison would call both one document, and the move from one to the other would be a near move.
		Assert.IsTrue(host.History.CanGoBack);
		Assert.AreEqual(At(upper, 5), host.GoBack(At(lower, 6)));
	}

	[TestMethod]
	public void Observe_OnACaseInsensitiveVolume_TwoSpellingsAreOneDocument()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseInsensitive });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri lower = host.Open("file.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(lower, 6);

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Back_OnACaseSensitiveVolume_DoesNotPassOverTheOtherSpelling()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseSensitiveVolume });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri lower = host.Open("file.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(lower, 5);

		// The two places hold the same offsets, in documents the volume tells apart.
		Assert.AreEqual(At(upper, 5), host.GoBack(At(lower, 5)));
	}

	[TestMethod]
	public void HandleTextChanged_OnACaseSensitiveVolume_MovesThePlacesOfTheSpelledDocumentOnly()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseSensitiveVolume });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri lower = host.Open("file.lua");

		host.MoveTo(upper, 50);
		host.MoveTo(lower, 50);
		host.MoveTo(lower, 150);

		host.Insert(upper, offset: 0, "inserted\n");

		Assert.AreEqual(At(lower, 50), host.GoBack(At(lower, 150)));
		Assert.AreEqual(AtOffset(upper, (50 * LineWidth) + 9), host.GoBack(At(lower, 50)));
	}

	[TestMethod]
	public void HandleDocumentDeleted_OnACaseSensitiveVolume_DropsTheSpelledDocumentOnly()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseSensitiveVolume });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri lower = host.Open("file.lua");
		DocumentUri other = host.Open("other.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(lower, 5);
		host.MoveTo(other, 5);

		host.History.HandleDocumentDeleted(upper);

		Assert.AreEqual(At(lower, 5), host.GoBack(At(other, 5)));
		Assert.IsNull(host.GoBack(At(lower, 5)));
	}

	[TestMethod]
	public void HandleDocumentDeleted_OnACaseInsensitiveVolume_DropsEverySpelling()
	{
		var host = new NavigationHistoryTestHost(new NavigationHistoryOptions { IdentityPolicy = s_caseInsensitive });

		DocumentUri upper = host.Open("File.lua");
		DocumentUri other = host.Open("other.lua");

		host.MoveTo(upper, 5);
		host.MoveTo(other, 5);

		host.History.HandleDocumentDeleted(DocumentUri.FromLocalPath(Path.Combine(Folder, "file.lua")));

		Assert.IsFalse(host.History.CanGoBack);
	}

	[TestMethod]
	public void Options_DefaultsAreTheBoundsOfAnEditorHistory()
	{
		Assert.AreEqual(50, NavigationHistoryOptions.Default.MaxPlaces);
		Assert.AreEqual(10, NavigationHistoryOptions.Default.MergeLineDistance);
		Assert.IsNotNull(NavigationHistoryOptions.Default.IdentityPolicy);
	}

	[TestMethod]
	public void Options_RejectBoundsBelowOne()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => _ = new NavigationHistoryOptions { MaxPlaces = 0 });
		Assert.Throws<ArgumentOutOfRangeException>(() => _ = new NavigationHistoryOptions { MergeLineDistance = 0 });
		Assert.Throws<ArgumentNullException>(() => _ = new NavigationHistoryOptions { IdentityPolicy = null! });
	}
}
