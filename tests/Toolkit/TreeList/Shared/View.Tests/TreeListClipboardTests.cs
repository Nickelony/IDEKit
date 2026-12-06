#if AVALONIA
using Avalonia.Input;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows.Input;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the clipboard keys of the view and the files clipboard of the toolkit, the half of cut, copy and paste
/// that only a toolkit can do.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListClipboardTests
{
	[TestMethod]
	[DataRow(Key.X, TreeListKeyKind.Cut)]
	[DataRow(Key.C, TreeListKeyKind.Copy)]
	[DataRow(Key.V, TreeListKeyKind.Paste)]
	public void MapKey_OfALetterWithControl_GivesTheClipboardKey(Key letter, TreeListKeyKind expected) =>
		Assert.AreEqual(expected, TreeListSeam.MapKey(letter, InputModifiers.Primary));

	[TestMethod]
	[DataRow(Key.X)]
	[DataRow(Key.C)]
	[DataRow(Key.V)]
	public void MapKey_OfALetterWithShiftOrAltOrNoControl_GivesNone(Key letter)
	{
		Assert.IsNull(TreeListSeam.MapKey(letter, InputModifiers.None));
		Assert.IsNull(TreeListSeam.MapKey(letter, InputModifiers.Primary | InputModifiers.Shift));
		Assert.IsNull(TreeListSeam.MapKey(letter, InputModifiers.Primary | InputModifiers.Alt));
		Assert.IsNull(TreeListSeam.MapKey(letter, InputModifiers.Shift));
	}

	[TestMethod]
	public void MapKey_OfFWithControl_GivesTheFilterKey_AndOfFWithShiftOrAltOrNoControl_GivesNone()
	{
		Assert.AreEqual(TreeListKeyKind.Filter, TreeListSeam.MapKey(Key.F, InputModifiers.Primary));

		Assert.IsNull(TreeListSeam.MapKey(Key.F, InputModifiers.None));
		Assert.IsNull(TreeListSeam.MapKey(Key.F, InputModifiers.Primary | InputModifiers.Shift));
		Assert.IsNull(TreeListSeam.MapKey(Key.F, InputModifiers.Primary | InputModifiers.Alt));
	}

#if AVALONIA
	[TestMethod]
	public void MapKey_OfFWithCommand_GivesTheFilterKey() => Assert.AreEqual(TreeListKeyKind.Filter, TreeListSeam.MapKey(Key.F, InputModifiers.Secondary));

	[TestMethod]
	[DataRow(Key.X, TreeListKeyKind.Cut)]
	[DataRow(Key.C, TreeListKeyKind.Copy)]
	[DataRow(Key.V, TreeListKeyKind.Paste)]
	public void MapKey_OfALetterWithCommand_GivesTheClipboardKey(Key letter, TreeListKeyKind expected) =>
		Assert.AreEqual(expected, TreeListSeam.MapKey(letter, InputModifiers.Secondary));
#endif // AVALONIA

	[TestMethod]
	public void AClipboardKey_ReachesTheSubscriberOfTheController_AndIsPassedOnWithoutOne()
	{
		using ViewTestHost host = new([new FakeViewNode("a"), new FakeViewNode("b")]);
		List<TreeListClipboardKind> kinds = [];

		host.Press(1);
		host.Release(1);

		Assert.IsFalse(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Copy, Text: null, InputModifiers.Primary)));

		host.Controller.ClipboardRequested += (object? _, ClipboardRequestedEventArgs<string> args) => kinds.Add(args.Kind);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Copy, Text: null, InputModifiers.Primary)));
		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Paste, Text: null, InputModifiers.Primary)));

		Assert.AreSequenceEqual([TreeListClipboardKind.Copy, TreeListClipboardKind.Paste], kinds);
	}

	[TestMethod]
	public void AClipboardKey_WhileTheRenameBoxIsOpen_IsLeftToTheBox()
	{
		using ViewTestHost host = new([new FakeViewNode("a")]);
		int requests = 0;

		host.Controller.ClipboardRequested += (_, _) => requests++;
		host.Press(0);
		host.Release(0);

		_ = host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None));

		Assert.IsFalse(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Paste, Text: null, InputModifiers.Primary)));
		Assert.AreEqual(0, requests);
	}
}
