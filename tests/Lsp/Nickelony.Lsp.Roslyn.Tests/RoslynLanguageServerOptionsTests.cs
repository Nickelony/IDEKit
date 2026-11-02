namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>Covers the Roslyn session option normalization.</summary>
[TestClass]
public sealed class RoslynLanguageServerOptionsTests
{
	[TestMethod]
	public void Default_BoundsTheProjectsAndTheFoldersOfTheWalk()
	{
		RoslynLanguageServerOptions options = RoslynLanguageServerOptions.Default;

		Assert.AreEqual(200, options.AutoLoadProjectsMaximum);
		Assert.AreEqual(5000, options.AutoLoadFoldersMaximum);
		Assert.IsTrue(options.ShowCompletionItemsFromUnimportedNamespaces);
	}

	[TestMethod]
	public void AutoLoadProjectsMaximum_AcceptsNullForNoCap() =>
		Assert.IsNull(new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = null }.AutoLoadProjectsMaximum);

	[TestMethod]
	public void AutoLoadFoldersMaximum_RejectsZeroAndNegativeValues()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { AutoLoadFoldersMaximum = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { AutoLoadFoldersMaximum = -1 });
	}

	[TestMethod]
	public void AutoLoadFoldersMaximum_AcceptsAPositiveValueAndNull()
	{
		Assert.AreEqual(1, new RoslynLanguageServerOptions { AutoLoadFoldersMaximum = 1 }.AutoLoadFoldersMaximum);
		Assert.IsNull(new RoslynLanguageServerOptions { AutoLoadFoldersMaximum = null }.AutoLoadFoldersMaximum);
	}

	[TestMethod]
	public void AutoLoadProjectsMaximum_RejectsANegativeValue() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = -1 });

	[TestMethod]
	public void AutoLoadProjectsMaximum_AcceptsZeroAndPositiveValues()
	{
		Assert.AreEqual(0, new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 0 }.AutoLoadProjectsMaximum);
		Assert.AreEqual(500, new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 500 }.AutoLoadProjectsMaximum);
	}

	[TestMethod]
	public void Options_CompareByValue()
	{
		Assert.AreEqual(
			new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 10 },
			new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 10 }
		);

		Assert.AreNotEqual(
			new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 10 },
			new RoslynLanguageServerOptions { AutoLoadProjectsMaximum = 11 }
		);
	}
}
