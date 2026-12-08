#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies where the inline box of a create or a rename sits: its text starts where the label text of an ordinary
/// row starts, and the box never enters the icon slot, whatever inset its style gives the text.
/// </summary>
[STATestClass]
public sealed class TreeListRenameBoxPlacementTests
{
	private const double Tolerance = 0.5;

	private static FakeViewNode[] Tree() => [new FakeViewNode("a", new FakeViewNode("b", new FakeViewNode("c"), new FakeViewNode("d")))];

	private static void Await(Task task) => DispatcherTestHelpers.PumpUntil(() => task.IsCompleted);

	// Shows rows a, b and c, so c is at the depth of 2, and a sits at the depth of 0.
	private static ViewTestHost CreateHost()
	{
		ViewTestHost host = new(Tree());

		Await(host.Controller.ExpandAsync("a"));
		Await(host.Controller.ExpandAsync("b"));

		host.UpdateLayout();
		host.View.Refresh();

		return host;
	}

	private static void OpenRename(ViewTestHost host, int row)
	{
		host.Press(row);
		host.Release(row);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None)));

		host.UpdateLayout();
	}

	private static TreeListRowElement RowOf(ViewTestHost host, int row) => host.View.RealizedRows.First(element => element.RowIndex == row);

	// The x of the first text of the label of a row, in the coordinates of the canvas that the box is placed in, read from the realized label part.
	private static double LabelTextX(ViewTestHost host, TreeListRowElement row)
	{
		var text = (Element)row.LabelPart!.Children[0];

		return XIn(text, 0.0, host.View.CanvasPart!);
	}

	// The x of the right edge of the icon slot of a row, in the coordinates of the canvas, which no box may enter.
	private static double IconSlotRight(ViewTestHost host, TreeListRowElement row) =>
		XIn(row.IconPart!, TreeListSeam.GetWidth(row.IconPart!), host.View.CanvasPart!);

	// The x of the first character of the box, in the coordinates of the canvas.
	private static double BoxTextX(ViewTestHost host)
	{
		TextBox box = host.View.RenameBox.EditBox;

#if AVALONIA
		TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().First();
		double scroll = presenter.FindAncestorOfType<ScrollViewer>()?.Offset.X ?? 0.0;

		return XIn(presenter, scroll, host.View.CanvasPart!);
#else
		return XIn(box, box.GetRectFromCharacterIndex(0).Left + box.HorizontalOffset, host.View.CanvasPart!);
#endif // AVALONIA
	}

	private static double XIn(Element element, double x, Element ancestor) =>
#if AVALONIA
		element.TranslatePoint(new Point(x, 0.0), ancestor)!.Value.X;
#else
		element.TranslatePoint(new Point(x, 0.0), ancestor).X;
#endif // AVALONIA

	private static double BoxLeft(ViewTestHost host) => Canvas.GetLeft(host.View.RenameBox.EditBox);

	private static void SetPadding(TextBox box, double horizontal) => box.Padding = new Thickness(horizontal, 0.0, horizontal, 0.0);

	[TestMethod]
	[DataRow(0)]
	[DataRow(2)]
	public void ARename_StartsTheTextOfTheBoxWhereTheLabelTextStarts(int row)
	{
		using ViewTestHost host = CreateHost();

		OpenRename(host, row);
		host.View.RenameBox.EditBox.Text = "name";
		host.UpdateLayout();

		Assert.AreEqual(LabelTextX(host, RowOf(host, row)), BoxTextX(host), Tolerance);
		Assert.IsGreaterThanOrEqualTo(IconSlotRight(host, RowOf(host, row)), BoxLeft(host) + Tolerance, "The box stays out of the icon slot.");
	}

	[TestMethod]
	[DataRow(null, 0)]
	[DataRow("a", 1)]
	[DataRow("b", 2)]
	public void ACreate_StartsTheTextOfTheBoxWhereTheLabelTextOfTheRowsAtItsDepthStarts(string? parent, int placeholderRow)
	{
		using ViewTestHost host = CreateHost();

		Await(
			parent is null
				? host.Controller.BeginCreateInRootAsync(isContainer: false)
				: host.Controller.BeginCreateAsync(parent, isContainer: false)
		);
		host.UpdateLayout();

		Assert.IsTrue(host.View.IsRenameOpen);
		Assert.AreEqual(placeholderRow, host.Controller.Edit?.RowIndex);

		host.View.RenameBox.EditBox.Text = "name";
		host.UpdateLayout();

		// The placeholder is realized as a row of its own, and the box covers its label.
		TreeListRowElement placeholder = RowOf(host, placeholderRow);

		Assert.AreEqual(LabelTextX(host, placeholder), BoxTextX(host), Tolerance);
		Assert.IsGreaterThanOrEqualTo(IconSlotRight(host, placeholder), BoxLeft(host) + Tolerance, "The box stays out of the icon slot.");
	}

	[TestMethod]
	public void ARowThatIsDeeper_LeavesTheBoxOneIndentFurtherRight()
	{
		using ViewTestHost host = CreateHost();

		OpenRename(host, 0);

		double shallow = BoxLeft(host);

		host.Controller.CancelEdit();
		OpenRename(host, 2);

		Assert.AreEqual(shallow + (2 * host.View.IndentWidth), BoxLeft(host), Tolerance);
	}

	[TestMethod]
	public void ABoxWhoseInsetExceedsTheGap_StopsAtTheSlotOfTheIcon()
	{
		using ViewTestHost host = CreateHost();

		SetPadding(host.View.RenameBox.EditBox, 8.0);
		OpenRename(host, 2);

		Assert.AreEqual(LabelTextX(host, RowOf(host, 2)) - TreeListRowElement.LabelGap, BoxLeft(host), Tolerance);
		Assert.IsGreaterThan(LabelTextX(host, RowOf(host, 2)), BoxTextX(host), "The text of such a box starts right of the label by the excess.");
	}

	[TestMethod]
	public void ABoxThatIsRestyledWhileItIsOpen_IsPlacedAgainByTheNextUpdate()
	{
		using ViewTestHost host = CreateHost();

		SetPadding(host.View.RenameBox.EditBox, 0.0);
		OpenRename(host, 2);

		double narrow = BoxLeft(host);

		SetPadding(host.View.RenameBox.EditBox, 8.0);
		host.UpdateLayout();
		host.View.Refresh();

		Assert.IsLessThan(narrow, BoxLeft(host), "A larger inset moves the box left, until it reaches the slot of the icon.");
		Assert.AreEqual(LabelTextX(host, RowOf(host, 2)) - TreeListRowElement.LabelGap, BoxLeft(host), Tolerance);
	}

	[TestMethod]
	public void TheMessageFrame_StartsWhereTheBoxStarts()
	{
		using ViewTestHost host = CreateHost();

		host.EditPolicy.Issue = new TreeListEditIssue(TreeListEditSeverity.Error, "The name is taken.");
		OpenRename(host, 2);
		host.View.RenameBox.EditBox.Text = "cc";

		DispatcherTestHelpers.PumpUntil(() => host.Controller.Edit?.Issue is not null);
		host.UpdateLayout();

		Assert.AreEqual(BoxLeft(host), Canvas.GetLeft(host.View.RenameBox.MessageFrame), Tolerance);
		Assert.IsGreaterThanOrEqualTo(IconSlotRight(host, RowOf(host, 2)), Canvas.GetLeft(host.View.RenameBox.MessageFrame) + Tolerance);
	}

	[TestMethod]
	public void ARowDrawsItsLabelWhereTheLabelPositionSays_AndASegmentIsFoundFromThere()
	{
		using ViewTestHost host = new([]);
		TreeListRowElement element = new(host.View);

		using IDisposable scope = TestHost.Realize(element);

		var layout = new TreeListViewLayout(RowHeight: 22.0, IndentWidth: 16.0, Width: 300.0);
		var descriptor = new TreeListItemDescriptor("x/y") { Segments = ["x", "y"] };
		var row = new TreeListRow(Index: 0, Key: "x/y", Kind: TreeListRowKind.Item, Depth: 1, descriptor);

		element.Bind(row, layout, listHasFocus: false, iconContent: "#");
		TextBlockStyleTestHelpers.LayOut(element);

		var first = (Element)element.LabelPart!.Children[0];
		double left = XIn(first, 0.0, element);

		Assert.AreEqual(TreeListRowElement.GetLabelLeft(row, layout), left, Tolerance);

		double expected = TreeListRowElement.DefaultRowInset + 16.0 + TreeListRowElement.ExpanderWidth;

		expected += TreeListRowElement.IconWidth + TreeListRowElement.LabelGap;

		Assert.AreEqual(expected, left, Tolerance);

		double width = TreeListSeam.GetWidth(first);

		Assert.AreEqual(0, element.GetSegmentAt(left + 0.5, row, layout));
		Assert.AreEqual(0, element.GetSegmentAt(left + width - 0.5, row, layout));
		Assert.AreEqual(1, element.GetSegmentAt(left + width + 0.5, row, layout));
	}
}
