namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class ChangedEventArgsTests
{
	[TestMethod]
	public void Constructor_CarriesTheListsAndTheContributor()
	{
		var changed = new ChangedEventArgs(addedIds: ["a"], removedIds: ["b"], replacedIds: ["c"], contributor: "acme");

		Assert.AreSequenceEqual(["a"], changed.AddedIds);
		Assert.AreSequenceEqual(["b"], changed.RemovedIds);
		Assert.AreSequenceEqual(["c"], changed.ReplacedIds);
		Assert.AreEqual("acme", changed.Contributor);
	}

	[TestMethod]
	public void Constructor_WithoutAContributor_ReportsNull() => Assert.IsNull(new ChangedEventArgs([], [], []).Contributor);

	[TestMethod]
	public void Constructor_CopiesTheLists()
	{
		List<string> added = ["a"];
		var changed = new ChangedEventArgs(added, [], []);

		added.Add("b");

		Assert.AreSequenceEqual(["a"], changed.AddedIds);
		Assert.IsNotInstanceOfType<List<string>>(changed.AddedIds);
	}

	[TestMethod]
	public void Constructor_ANullList_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChangedEventArgs(null!, [], []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChangedEventArgs([], null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new ChangedEventArgs([], [], null!));
	}
}
