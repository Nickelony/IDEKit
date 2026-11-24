namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class FindScopeKindTests
{
	[TestMethod]
	public void SpansDocuments_IsTrueOnlyForTheScopesPastTheDocument()
	{
		Assert.IsFalse(FindScopeKind.CurrentBlock.SpansDocuments());
		Assert.IsFalse(FindScopeKind.Selection.SpansDocuments());
		Assert.IsFalse(FindScopeKind.CurrentDocument.SpansDocuments());
		Assert.IsTrue(FindScopeKind.OpenDocuments.SpansDocuments());
		Assert.IsTrue(FindScopeKind.Project.SpansDocuments());
	}

	[TestMethod]
	public void TheScopes_AreInTheOrderThatTheBarListsThem()
	{
		Assert.AreSequenceEqual(
			[FindScopeKind.CurrentBlock, FindScopeKind.Selection, FindScopeKind.CurrentDocument, FindScopeKind.OpenDocuments, FindScopeKind.Project],
			[.. Enum.GetValues<FindScopeKind>().OrderBy(static kind => (int)kind)]
		);
	}

	[TestMethod]
	public void FindScopeOption_ShowsItsLabel() => Assert.AreEqual("Current block (Level)", new FindScopeOption(FindScopeKind.CurrentBlock, "Current block (Level)").ToString());
}
