namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// An item of the in-memory trees of the tests: a name that is also its key, and children that a test edits.
/// </summary>
internal sealed class FakeNode(string name, params FakeNode[] children)
{
	public string Name { get; set; } = name;

	public List<FakeNode> Children { get; } = [.. children];

	public bool IsFolder { get; init; }

	public override string ToString() => Name;
}
