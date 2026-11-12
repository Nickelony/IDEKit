namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListControllerClipboardTests
{
	private static TreeListTestHost CreateHost()
	{
		return new(
			[
				TreeListTestHost.Folder("alpha", TreeListTestHost.File("one"), TreeListTestHost.Folder("deep", TreeListTestHost.File("leaf"))),
				TreeListTestHost.File("apple"),
				TreeListTestHost.File("banana"),
			]
		);
	}

	private static List<(TreeListClipboardKind Kind, string[] Keys)> Listen(TreeListTestHost host)
	{
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = [];
		host.Controller.ClipboardRequested += (object? _, ClipboardRequestedEventArgs<string> args) => requests.Add((args.Kind, [.. args.Keys]));

		return requests;
	}

	[TestMethod]
	[DataRow(TreeListKeyKind.Cut, TreeListClipboardKind.Cut)]
	[DataRow(TreeListKeyKind.Copy, TreeListClipboardKind.Copy)]
	public async Task CutAndCopy_RaiseTheRequestWithTheSelectedRootsInRowOrder(TreeListKeyKind key, TreeListClipboardKind expected)
	{
		using TreeListTestHost host = CreateHost();
		await host.Controller.ExpandAsync("alpha");
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = Listen(host);

		host.Controller.SelectRow(4, InputModifiers.None);
		host.Controller.SelectRow(1, InputModifiers.Control);
		host.Controller.SelectRow(0, InputModifiers.Control);

		Assert.IsTrue(host.Controller.HandleKey(key, InputModifiers.Control, 10));

		Assert.HasCount(1, requests);
		Assert.AreEqual(expected, requests[0].Kind);

		CollectionAssert.AreEqual(new[] { "alpha", "banana" }, requests[0].Keys);
	}

	[TestMethod]
	public void Copy_WithNothingSelected_TakesTheFocusedRow()
	{
		using TreeListTestHost host = CreateHost();
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = Listen(host);

		host.Controller.SelectRow(1, InputModifiers.None);
		host.Controller.SelectRow(1, InputModifiers.Control);

		Assert.AreEqual(0, host.Controller.SelectedCount);
		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Copy, InputModifiers.Control, 10));

		CollectionAssert.AreEqual(new[] { "apple" }, requests.Single().Keys);
	}

	[TestMethod]
	public void CutAndCopy_WithNoRowToTakeAreNotUsed()
	{
		using TreeListTestHost host = new([]);
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = Listen(host);

		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Cut, InputModifiers.Control, 10));
		Assert.IsFalse(host.Controller.HandleKey(TreeListKeyKind.Copy, InputModifiers.Control, 10));
		Assert.IsEmpty(requests);
	}

	[TestMethod]
	public void Paste_RaisesTheRequestWithTheFocusedRow()
	{
		using TreeListTestHost host = CreateHost();
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = Listen(host);

		host.Controller.SelectRow(2, InputModifiers.None);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Paste, InputModifiers.Control, 10));

		Assert.AreEqual(TreeListClipboardKind.Paste, requests.Single().Kind);
		CollectionAssert.AreEqual(new[] { "banana" }, requests.Single().Keys);
	}

	[TestMethod]
	public void Paste_WithNoFocusedRow_StillRaisesTheRequestWithNoKey()
	{
		using TreeListTestHost host = CreateHost();
		List<(TreeListClipboardKind Kind, string[] Keys)> requests = Listen(host);

		Assert.IsTrue(host.Controller.HandleKey(TreeListKeyKind.Paste, InputModifiers.Control, 10));

		Assert.AreEqual(TreeListClipboardKind.Paste, requests.Single().Kind);
		Assert.IsEmpty(requests.Single().Keys);
	}

	[TestMethod]
	[DataRow(TreeListKeyKind.Cut)]
	[DataRow(TreeListKeyKind.Copy)]
	[DataRow(TreeListKeyKind.Paste)]
	public void AClipboardKey_WithNoSubscriber_IsNotUsed(TreeListKeyKind key)
	{
		using TreeListTestHost host = CreateHost();
		host.Controller.SelectRow(1, InputModifiers.None);

		Assert.IsFalse(host.Controller.HandleKey(key, InputModifiers.Control, 10));
	}
}
