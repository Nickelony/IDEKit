namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>Covers the Roslyn session option normalization.</summary>
[TestClass]
public sealed class RoslynLanguageServerOptionsTests
{
	[TestMethod]
	public void Default_BoundsTheProjectsAndTheFoldersOfTheWalk()
	{
		RoslynLanguageServerOptions options = RoslynLanguageServerOptions.Default;

		Assert.AreEqual(200, options.MaxAutoLoadProjects);
		Assert.AreEqual(5000, options.MaxAutoLoadFolders);
		Assert.IsTrue(options.ShowCompletionItemsFromUnimportedNamespaces);
	}

	[TestMethod]
	public void MaxAutoLoadProjects_AcceptsNullForNoCap() =>
		Assert.IsNull(new RoslynLanguageServerOptions { MaxAutoLoadProjects = null }.MaxAutoLoadProjects);

	[TestMethod]
	public void MaxAutoLoadFolders_RejectsZeroAndNegativeValues()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { MaxAutoLoadFolders = 0 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { MaxAutoLoadFolders = -1 });
	}

	[TestMethod]
	public void MaxAutoLoadFolders_AcceptsAPositiveValueAndNull()
	{
		Assert.AreEqual(1, new RoslynLanguageServerOptions { MaxAutoLoadFolders = 1 }.MaxAutoLoadFolders);
		Assert.IsNull(new RoslynLanguageServerOptions { MaxAutoLoadFolders = null }.MaxAutoLoadFolders);
	}

	[TestMethod]
	public void MaxAutoLoadProjects_RejectsANegativeValue() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RoslynLanguageServerOptions { MaxAutoLoadProjects = -1 });

	[TestMethod]
	public void MaxAutoLoadProjects_AcceptsZeroAndPositiveValues()
	{
		Assert.AreEqual(0, new RoslynLanguageServerOptions { MaxAutoLoadProjects = 0 }.MaxAutoLoadProjects);
		Assert.AreEqual(500, new RoslynLanguageServerOptions { MaxAutoLoadProjects = 500 }.MaxAutoLoadProjects);
	}

	[TestMethod]
	public void Options_CompareByValue()
	{
		Assert.AreEqual(
			new RoslynLanguageServerOptions { MaxAutoLoadProjects = 10 },
			new RoslynLanguageServerOptions { MaxAutoLoadProjects = 10 }
		);

		Assert.AreNotEqual(
			new RoslynLanguageServerOptions { MaxAutoLoadProjects = 10 },
			new RoslynLanguageServerOptions { MaxAutoLoadProjects = 11 }
		);
	}
}
