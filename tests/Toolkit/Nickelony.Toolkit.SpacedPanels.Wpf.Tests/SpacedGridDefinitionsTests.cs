using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using static Nickelony.Toolkit.SpacedPanels.Wpf.Tests.SpacedPanelTestHelpers;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// Verifies that the string shorthand of the grid definitions fills the real definitions, and that the element form
/// and the code form of <see cref="Grid.ColumnDefinitions"/> keep working beside it.
/// </summary>
[STATestClass]
public sealed class SpacedGridDefinitionsTests
{
	private const string Namespaces =
		"xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:tk='clr-namespace:Nickelony.Toolkit.SpacedPanels.Wpf;assembly=Nickelony.Toolkit.SpacedPanels.Wpf'";

	private static SpacedGrid Parse(string xaml) => (SpacedGrid)XamlReader.Parse(xaml);

	private static string Lengths(SpacedGrid grid)
	{
		string columns = string.Join(' ', grid.ColumnDefinitions.Select(column => column.Width.ToString()));
		string rows = string.Join(' ', grid.RowDefinitions.Select(row => row.Height.ToString()));

		return $"{columns} / {rows}";
	}

	[TestMethod]
	public void TheAttributesFillTheRealDefinitions()
	{
		SpacedGrid grid = Parse($"<tk:SpacedGrid {Namespaces} ColumnDefinitions='Auto,*,2*,32' RowDefinitions='Auto,*' ColumnSpacing='8'/>");

		Assert.AreEqual(4, grid.ColumnDefinitions.Count);
		Assert.AreEqual(2, grid.RowDefinitions.Count);
		Assert.AreEqual(GridLength.Auto, grid.ColumnDefinitions[0].Width);
		Assert.AreEqual(new GridLength(1, GridUnitType.Star), grid.ColumnDefinitions[1].Width);
		Assert.AreEqual(new GridLength(2, GridUnitType.Star), grid.ColumnDefinitions[2].Width);
		Assert.AreEqual(new GridLength(32), grid.ColumnDefinitions[3].Width);
		Assert.AreEqual(GridLength.Auto, grid.RowDefinitions[0].Height);
		Assert.AreEqual(8, grid.ColumnSpacing);
	}

	[TestMethod]
	public void TheElementFormStillFillsTheDefinitions()
	{
		SpacedGrid grid = Parse(
			$"<tk:SpacedGrid {Namespaces} ColumnSpacing='8'>"
				+ "<Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*' MinWidth='20'/></Grid.ColumnDefinitions>"
				+ "<Grid.RowDefinitions><RowDefinition Height='30'/></Grid.RowDefinitions>"
				+ "</tk:SpacedGrid>"
		);

		Assert.AreEqual(2, grid.ColumnDefinitions.Count);
		Assert.AreEqual(20, grid.ColumnDefinitions[1].MinWidth);
		Assert.AreEqual(1, grid.RowDefinitions.Count);
	}

	[TestMethod]
	public void TheShorthandAndTheElementFormLayOutTheSame()
	{
		SpacedGrid shorthand = Parse(
			$"<tk:SpacedGrid {Namespaces} ColumnDefinitions='Auto,*' ColumnSpacing='8'><Border Width='40' Height='10'/><Border Width='5' Height='10' Grid.Column='1'/></tk:SpacedGrid>"
		);

		SpacedGrid element = Parse(
			$"<tk:SpacedGrid {Namespaces} ColumnSpacing='8'><Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition Width='*'/></Grid.ColumnDefinitions><Border Width='40' Height='10'/><Border Width='5' Height='10' Grid.Column='1'/></tk:SpacedGrid>"
		);

		shorthand.Layout(200, 10);
		element.Layout(200, 10);

		Assert.AreEqual(Slots(element), Slots(shorthand));
		Assert.AreEqual("[0,0,40,10] [48,0,152,10]", Slots(shorthand));
	}

	[TestMethod]
	public void TheShorthandReplacesTheDefinitionsThatAreThere()
	{
		SpacedGrid grid = new();

		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(99) });
		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });

		var parsed = (ColumnDefinitionCollection)new ColumnDefinitionsConverter().ConvertFrom("Auto,*")!;

		grid.ColumnDefinitions = parsed;

		Assert.AreEqual(2, grid.ColumnDefinitions.Count);
		Assert.AreEqual(GridLength.Auto, grid.ColumnDefinitions[0].Width);
		Assert.AreSame(grid.ColumnDefinitions, ((Grid)grid).ColumnDefinitions);
	}

	[TestMethod]
	public void CodeKeepsAddingAndIndexingTheDefinitionsOfTheGrid()
	{
		SpacedGrid grid = new();

		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
		grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

		Assert.AreEqual(new GridLength(40), grid.ColumnDefinitions[0].Width);
		Assert.AreSame(((Grid)grid).RowDefinitions, grid.RowDefinitions);
	}

	[TestMethod]
	public void AssigningTheOwnCollectionChangesNothing()
	{
		SpacedGrid grid = new();

		grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
		grid.ColumnDefinitions = grid.ColumnDefinitions;

		Assert.AreEqual(1, grid.ColumnDefinitions.Count);
	}

	[TestMethod]
	public void TheShorthandKeepsTheMinimumMaximumAndSharedGroupOfACopiedDefinition()
	{
		Grid other = new();

		other.ColumnDefinitions.Add(
			new ColumnDefinition
			{
				Width = new GridLength(3, GridUnitType.Star),
				MinWidth = 10,
				MaxWidth = 90,
				SharedSizeGroup = "labels",
			}
		);

		SpacedGrid grid = new();

		grid.ColumnDefinitions = other.ColumnDefinitions;

		Assert.AreEqual(1, other.ColumnDefinitions.Count);
		Assert.AreEqual(10, grid.ColumnDefinitions[0].MinWidth);
		Assert.AreEqual(90, grid.ColumnDefinitions[0].MaxWidth);
		Assert.AreEqual("labels", grid.ColumnDefinitions[0].SharedSizeGroup);
	}

	[TestMethod]
	public void AnInvalidShorthandFailsTheParse()
	{
		Assert.Throws<XamlParseException>(() => Parse($"<tk:SpacedGrid {Namespaces} ColumnDefinitions='Auto,,*'/>"));
		Assert.Throws<XamlParseException>(() => Parse($"<tk:SpacedGrid {Namespaces} RowDefinitions='-1'/>"));
	}

	[TestMethod]
	public void ACompiledXamlPageFillsTheDefinitionsFromTheShorthandAndTheElementForm()
	{
		StubDefinitionsView view = new();

		Assert.AreEqual("Auto * 2* 32 / Auto *", Lengths(view.Shorthand));
		Assert.AreEqual(8, view.Shorthand.ColumnSpacing);
		Assert.AreEqual("Auto * / Auto", Lengths(view.ElementForm));
	}

	[TestMethod]
	public void TheShorthandTakesPartInTheLayoutLikeAnyDefinition()
	{
		SpacedGrid grid = Parse(
			$"<tk:SpacedGrid {Namespaces} ColumnDefinitions='*,*' ColumnSpacing='10'><Border Height='10'/><Border Height='10' Grid.Column='1'/></tk:SpacedGrid>"
		);

		grid.Layout(210, 10);

		Assert.AreEqual(100, grid.ColumnDefinitions[0].ActualWidth);
		Assert.AreEqual(100, grid.ColumnDefinitions[1].ActualWidth);
		Assert.AreEqual("[0,0,100,10] [110,0,100,10]", Slots(grid));
	}
}
