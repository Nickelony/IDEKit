namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class ClientCodeActionTests
{
	private static ClientCodeAction WithChildren(IReadOnlyList<ClientCodeAction>? children) => new() { Title = "Menu", Children = children };

	[TestMethod]
	public void Children_WhenAssignedNull_IsTheEmptyList()
	{
		// The setter accepts null without a nullable warning, and the getter never returns it.
		ClientCodeAction action = WithChildren(null);

		Assert.IsEmpty(action.Children);
	}

	[TestMethod]
	public void Children_WhenAssignedAList_IsACopyInMenuOrder()
	{
		var children = new List<ClientCodeAction> { new() { Title = "First" }, new() { Title = "Second" } };
		var action = new ClientCodeAction { Title = "Menu", Children = children };

		children.Add(new ClientCodeAction { Title = "Third" });

		Assert.AreSequenceEqual(["First", "Second"], [.. action.Children.Select(static child => child.Title)]);
	}

	[TestMethod]
	public void Children_WhenAnElementIsNull_ThrowsArgumentException() =>
		Assert.ThrowsExactly<ArgumentException>(() => new ClientCodeAction { Title = "Menu", Children = [null!] });
}
