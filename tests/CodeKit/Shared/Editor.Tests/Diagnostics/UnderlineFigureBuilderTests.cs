using Nickelony.CodeKit.Editor.Diagnostics;
#if AVALONIA
using Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[TestClass]
public sealed class UnderlineFigureBuilderTests
{
	private const double Tolerance = 1e-9;

	// A 17-DIP line box with its bottom edge at 37: the baseline sits the amplitude of 1.35 and the inset of 0.7 above the bottom edge, so the
	// crests are at 33.6 and the troughs at 36.3.
	private const double Crest = 33.6;
	private const double Trough = 36.3;

	// The wave falls from a crest 1.25 left of the left edge to the first trough 1.75 right of it, so the left edge lies on the fall at 1.25 of 3.
	private const double StartY = 34.725;

	[TestMethod]
	public void BuildSquiggle_Defaults_FollowThePatternOfVisualStudioCode()
	{
		var builder = new UnderlineFigureBuilder();

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 10.0, y: 20.0, width: 12.0, height: 17.0));

		// A period of 6, so a trough every 6 and a crest halfway between; the first trough is 1.75 from the left edge, as in the 6-wide tile
		// that Visual Studio Code repeats, and the figure is cut at the right edge in the middle of the fall toward the next trough.
		AssertPoints(
			figure,

			[
				new Point(10.0, StartY),
				new Point(11.75, Trough),
				new Point(14.75, Crest),
				new Point(17.75, Trough),
				new Point(20.75, Crest),
				new Point(22.0, StartY),
			]
		);
	}

	[TestMethod]
	public void BuildSquiggle_Options_SetTheAmplitudeThePeriodAndTheInset()
	{
		var builder = new UnderlineFigureBuilder
		{
			Options = UnderlineGeometryOptions.Default with { SquiggleAmplitude = 3.0, SquigglePeriod = 16.0, SquiggleInset = 2.0 },
		};

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 0.0, y: 20.0, width: 8.0, height: 17.0));

		// The baseline sits the amplitude and the inset above the bottom edge, which puts the troughs at 35 and the crests at 29, and the first
		// trough lies 7/24 of the period from the left edge.
		AssertPoints(figure, [new Point(0.0, 31.5), new Point(14.0 / 3.0, 35.0), new Point(8.0, 32.5)]);
	}

	[TestMethod]
	public void BuildSquiggle_AtTheShortestPeriod_BuildsAFigureWhoseSizeFollowsTheWidth()
	{
		var builder = new UnderlineFigureBuilder
		{
			Options = UnderlineGeometryOptions.Default with { SquigglePeriod = UnderlineGeometryOptions.MinSquigglePeriod },
		};

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 0.0, y: 0.0, width: 1_000.0, height: 17.0));

		double halfPeriod = UnderlineGeometryOptions.MinSquigglePeriod / 2.0;
		double firstTrough = UnderlineGeometryOptions.MinSquigglePeriod * 7.0 / 24.0;

		// The start point, one vertex for each half period of the width, and the point on the right edge.
		Assert.AreEqual(2 + (int)Math.Ceiling((1_000.0 - firstTrough) / halfPeriod), figure.Count);
	}

	[TestMethod]
	public void BuildStraight_Options_SetTheInset()
	{
		var builder = new UnderlineFigureBuilder { Options = UnderlineGeometryOptions.Default with { StraightInset = 3.0 } };

		IReadOnlyList<Point> figure = builder.BuildStraight(new Rect(x: 4.0, y: 20.0, width: 6.0, height: 17.0));

		AssertPoints(figure, [new Point(4.0, 34.0), new Point(10.0, 34.0)]);
	}

	[TestMethod]
	public void BuildSquiggle_WidthBetweenVertices_EndsOnTheSlopeAtTheRightEdge()
	{
		var builder = new UnderlineFigureBuilder();

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 0.0, y: 20.0, width: 5.0, height: 17.0));

		// The wave is cut where it meets the edge, a twelfth of the way from the crest at 4.75 to the trough at 7.75.
		AssertPoints(
			figure,
			[new Point(0.0, StartY), new Point(1.75, Trough), new Point(4.75, Crest), new Point(5.0, Crest + (0.25 / 3.0 * (Trough - Crest)))]
		);
	}

	[TestMethod]
	public void BuildSquiggle_RectangleWithoutWidth_YieldsTheStartPointAlone()
	{
		var builder = new UnderlineFigureBuilder();

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 6.0, y: 20.0, width: 0.0, height: 17.0));

		AssertPoints(figure, [new Point(6.0, StartY)]);
	}

	[TestMethod]
	public void BuildSquiggle_AnyWidth_StaysInsideTheRectangleAndBetweenTheCrestAndTheTrough()
	{
		var builder = new UnderlineFigureBuilder();

		foreach (double width in new[] { 2.0, 3.0, 7.5, 40.0, 123.4 })
		{
			var rect = new Rect(x: 12.0, y: 20.0, width, height: 17.0);

			IReadOnlyList<Point> figure = builder.BuildSquiggle(rect);

			foreach (Point point in figure)
			{
				Assert.IsGreaterThanOrEqualTo(rect.Left, point.X, $"Width {width}: a point left of the rectangle.");
				Assert.IsLessThanOrEqualTo(rect.Right, point.X, $"Width {width}: a point right of the rectangle.");
				Assert.IsGreaterThanOrEqualTo(Crest - Tolerance, point.Y, $"Width {width}: a point above the crests.");
				Assert.IsLessThanOrEqualTo(Trough + Tolerance, point.Y, $"Width {width}: a point below the troughs.");
			}

			Assert.AreEqual(
				expected: rect.Left,
				actual: figure[0].X,
				delta: Tolerance,
				message: $"Width {width}: the wave must start at the left edge."
			);

			Assert.AreEqual(
				expected: rect.Right,
				actual: figure[^1].X,
				delta: Tolerance,
				message: $"Width {width}: the wave must end at the right edge."
			);
		}
	}

	[TestMethod]
	public void BuildSquiggle_AnyWidth_NoSegmentIsSteeperThanTheWave()
	{
		var builder = new UnderlineFigureBuilder();

		UnderlineGeometryOptions options = builder.Options;
		double steepest = 2.0 * options.SquiggleAmplitude / (options.SquigglePeriod / 2.0);

		for (double width = 2.0; width <= 30.0; width += 0.25)
		{
			IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 12.0, y: 20.0, width, height: 17.0));

			for (int index = 1; index < figure.Count; index++)
			{
				double run = figure[index].X - figure[index - 1].X;
				double rise = Math.Abs(figure[index].Y - figure[index - 1].Y);

				Assert.IsGreaterThan(Tolerance, run, $"Width {width}: segment {index} is vertical, so a miter join turns it into a spike.");
				Assert.IsLessThanOrEqualTo(steepest + Tolerance, rise / run, $"Width {width}: segment {index} is steeper than the wave.");
			}
		}
	}

	[TestMethod]
	public void BuildSquiggle_RectangleShorterThanTheWave_ShrinksTheAmplitudeToFit()
	{
		var builder = new UnderlineFigureBuilder();

		// With the inset of 0.7 left, a 2.7-high rectangle holds a wave of 2 units from crest to trough.
		var rect = new Rect(x: 0.0, y: 20.0, width: 12.0, height: 2.7);

		foreach (Point point in builder.BuildSquiggle(rect))
		{
			Assert.IsGreaterThanOrEqualTo(rect.Top - Tolerance, point.Y);
			Assert.IsLessThanOrEqualTo(rect.Bottom - 0.7 + Tolerance, point.Y);
		}
	}

	[TestMethod]
	public void BuildSquiggle_RectangleNoTallerThanTheInset_YieldsAFlatLine()
	{
		var builder = new UnderlineFigureBuilder();

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 0.0, y: 20.0, width: 12.0, height: 0.5));

		Assert.IsTrue(figure.All(point => point.Y == figure[0].Y));
	}

	[TestMethod]
	public void BuildSquiggle_AfterAnotherFigure_ReturnsOnlyTheNewFigure()
	{
		var builder = new UnderlineFigureBuilder();

		_ = builder.BuildSquiggle(new Rect(x: 10.0, y: 20.0, width: 40.0, height: 17.0));

		IReadOnlyList<Point> figure = builder.BuildSquiggle(new Rect(x: 10.0, y: 20.0, width: 0.0, height: 17.0));

		AssertPoints(figure, [new Point(10.0, StartY)]);
	}

	[TestMethod]
	public void BuildStraight_RunsAlongTheBottomEdgeOneUnitAboveIt()
	{
		var builder = new UnderlineFigureBuilder();

		IReadOnlyList<Point> figure = builder.BuildStraight(new Rect(x: 10.0, y: 20.0, width: 30.0, height: 17.0));

		AssertPoints(figure, [new Point(10.0, 36.0), new Point(40.0, 36.0)]);
	}

	[TestMethod]
	public void BuildStraight_AfterASquiggle_ReturnsOnlyTheStraightFigure()
	{
		var builder = new UnderlineFigureBuilder();

		_ = builder.BuildSquiggle(new Rect(x: 10.0, y: 20.0, width: 40.0, height: 17.0));

		IReadOnlyList<Point> figure = builder.BuildStraight(new Rect(x: 10.0, y: 20.0, width: 30.0, height: 17.0));

		AssertPoints(figure, [new Point(10.0, 36.0), new Point(40.0, 36.0)]);
	}

	private static void AssertPoints(IReadOnlyList<Point> actual, Point[] expected)
	{
		Assert.HasCount(expected.Length, actual);

		for (int index = 0; index < expected.Length; index++)
		{
			Assert.AreEqual(expected: expected[index].X, actual: actual[index].X, delta: Tolerance, message: $"X of point {index}.");
			Assert.AreEqual(expected: expected[index].Y, actual: actual[index].Y, delta: Tolerance, message: $"Y of point {index}.");
		}
	}
}
