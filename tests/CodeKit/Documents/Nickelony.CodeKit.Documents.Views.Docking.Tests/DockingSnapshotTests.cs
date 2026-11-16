using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.CodeKit.Documents.Views.Docking.Tests;

[TestClass]
public sealed class DockingSnapshotTests
{
	private static readonly object s_paneA = new();
	private static readonly object s_paneB = new();
	private static readonly object s_documentA = new();
	private static readonly object s_documentB = new();

	[TestMethod]
	public void TwoSnapshotsOfTheSameShape_Match()
	{
		Assert.IsTrue(Columns([1, 1]).Matches(Columns([1, 1])));
		Assert.IsTrue(Columns([1, 3]).Matches(Columns([25, 75])), "Sizes compare as shares, in any scale.");
	}

	[TestMethod]
	public void ASizeThatIsNotANumber_MatchesAnEqualShare()
	{
		Assert.IsTrue(Columns([double.NaN, double.NaN]).Matches(Columns([1, 1])));
		Assert.IsTrue(Columns(null).Matches(Columns([2, 2])));
		Assert.IsFalse(Columns([double.NaN, 1]).Matches(Columns([1, 3])));
	}

	[TestMethod]
	public void AnotherSizeOrOrientationOrCountOrPane_DoesNotMatch()
	{
		Assert.IsFalse(Columns([1, 1]).Matches(Columns([1, 2])));
		Assert.IsFalse(Columns([1, 1]).Matches(Split(EditorSplitOrientation.Rows, [1, 1])));
		Assert.IsFalse(Columns([1, 1]).Matches(Pane(s_paneA, s_documentA)));
		Assert.IsFalse(Pane(s_paneA, s_documentA).Matches(Pane(s_paneB, s_documentA)));
		Assert.IsFalse(Pane(s_paneA, s_documentA).Matches(Pane(s_paneA, s_documentB)));
		Assert.IsFalse(Pane(s_paneA, s_documentA, s_documentB).Matches(Pane(s_paneA, s_documentB, s_documentA)));
		Assert.IsFalse(Pane(null, s_documentA).Matches(Pane(null, s_documentA)), "A pane the library lacks never matches.");
	}

	[TestMethod]
	public void AnAreaMatches_OnlyWithTheSameBoundsAndMaximizedFlag()
	{
		var area = new DockingAreaSnapshot
		{
			Key = s_paneA,
			Root = Pane(s_paneB, s_documentA),
			Bounds = new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4),
		};

		Assert.IsTrue(area.Matches(area with { }));
		Assert.IsFalse(area.Matches(area with { Bounds = new WindowBounds(X: 1, Y: 2, Width: 3, Height: 5) }));
		Assert.IsFalse(area.Matches(area with { IsMaximized = true }));
	}

	[TestMethod]
	public void FloatingWindows_MatchByKeyInAnyOrder()
	{
		var first = new DockingAreaSnapshot { Key = s_paneA, Root = Pane(s_paneA, s_documentA) };
		var second = new DockingAreaSnapshot { Key = s_paneB, Root = Pane(s_paneB, s_documentB) };
		var main = new DockingAreaSnapshot { Root = Pane(new object(), new object()) };
		var wanted = new DockingSnapshot { Main = main, Floating = [first, second] };

		Assert.IsTrue(wanted.Matches(wanted with { Floating = [second, first] }));
		Assert.IsFalse(wanted.Matches(wanted with { Floating = [first] }));
		Assert.IsFalse(wanted.Matches(wanted with { ActivePaneKey = s_paneA }));
	}

	[TestMethod]
	public void ALibraryWithNoFocusedPane_MatchesTheActivePaneAgainstThePaneThatLastHadTheFocus()
	{
		var main = new DockingAreaSnapshot { Root = Pane(s_paneA, s_documentA) };
		var wanted = new DockingSnapshot { Main = main, ActivePaneKey = s_paneA };

		Assert.IsTrue(wanted.Matches(wanted with { ActivePaneKey = null, LastActivePaneKey = s_paneA }));
		Assert.IsFalse(wanted.Matches(wanted with { ActivePaneKey = null, LastActivePaneKey = s_paneB }));

		Assert.IsTrue(
			wanted.Matches(wanted with { ActivePaneKey = null, LastActivePaneKey = null }),
			"A library that reports no pane has no opinion."
		);

		Assert.IsTrue(wanted.Matches(wanted with { ActivePaneKey = s_paneA, LastActivePaneKey = s_paneB }), "The pane that has the focus wins.");
	}

	private static DockingNodeSnapshot Pane(object? pane, params object[] documents)
	{
		return new DockingNodeSnapshot
		{
			Pane = new DockingPaneSnapshot
			{
				Key = pane,
				Tabs = [.. documents.Select(document => new DockingTabSnapshot { Key = document })],
				ActiveIndex = 0,
			},
		};
	}

	private static DockingNodeSnapshot Columns(double[]? sizes) => Split(EditorSplitOrientation.Columns, sizes);

	private static DockingNodeSnapshot Split(EditorSplitOrientation orientation, double[]? sizes)
	{
		return new DockingNodeSnapshot
		{
			Orientation = orientation,
			Children = [Pane(s_paneA, s_documentA), Pane(s_paneB, s_documentB)],
			Sizes = sizes,
		};
	}
}
