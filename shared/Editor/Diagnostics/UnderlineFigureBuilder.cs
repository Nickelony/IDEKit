using Nickelony.CodeKit.Editor.Diagnostics;
#if AVALONIA
using Avalonia;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

#else
using System.Windows;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>
/// Builds the point sequences of the zig-zag and straight underlines that <see cref="DiagnosticsRenderer"/> strokes
/// under line-box rectangles.
/// </summary>
/// <remarks>
/// A figure is an open polyline: its first point starts it and every later point continues it. The builder reads
/// no text view, so the underline math runs against a rectangle alone. It reuses one point list for every figure,
/// so a figure is valid until the next <c>Build</c> call, and the builder is for single-threaded use.
/// </remarks>
internal sealed class UnderlineFigureBuilder
{
	// The distance from the left edge to the first trough, as a fraction of the period. The wave of Visual Studio Code puts its first trough
	// there, because the tile of its pattern starts at that phase.
	private const double FirstTroughFraction = 7.0 / 24.0;

	private readonly List<Point> _figure = [];

	/// <summary>
	/// The layout of the figures: the amplitude, period and inset of a squiggle and the inset of a straight line.
	/// </summary>
	internal UnderlineGeometryOptions Options { get; set; } = UnderlineGeometryOptions.Default;

	/// <summary>Builds the zig-zag figure of a rectangle.</summary>
	/// <param name="rect">The line-box rectangle to underline.</param>
	/// <returns>The points of the figure, valid until the next <c>Build</c> call.</returns>
	/// <remarks>
	/// The wave is a triangle wave whose crests and troughs lie the amplitude above and below a baseline,
	/// and its lowest points keep the inset above the rectangle's bottom edge, so no point leaves the rectangle;
	/// an amplitude that does not fit a short rectangle shrinks to fit. The figure starts at the left edge
	/// at a fixed phase of the wave, falling toward its first trough, and stops where the wave meets the right edge,
	/// so the last segment has the slope of every other and a miter join never turns the end into a spike.
	/// A rectangle without width yields its start point alone.
	/// </remarks>
	internal IReadOnlyList<Point> BuildSquiggle(Rect rect)
	{
		_figure.Clear();

		double halfPeriod = Options.SquigglePeriod / 2.0;
		double inset = Options.SquiggleInset;
		double amplitude = Math.Min(Options.SquiggleAmplitude, Math.Max(0.0, rect.Height - inset) / 2.0);
		double baseline = rect.Bottom - amplitude - inset;

		// The vertices of the wave, a trough and a crest in turn, lie half a period apart. The first is a trough, and the crest before it is
		// the virtual vertex that the start point lies after.
		double firstVertexX = rect.Left + (Options.SquigglePeriod * FirstTroughFraction);

		double previousX = firstVertexX - halfPeriod;
		double previousY = baseline - amplitude;

		_figure.Add(
			new Point(rect.Left, Interpolate(fromX: previousX, fromY: previousY, toX: firstVertexX, toY: baseline + amplitude, x: rect.Left))
		);

		for (int index = 0; ; index++)
		{
			double vertexX = firstVertexX + (index * halfPeriod);
			double vertexY = baseline + (index % 2 == 0 ? amplitude : -amplitude);

			if (vertexX >= rect.Right)
			{
				if (rect.Right > rect.Left)
					_figure.Add(new Point(rect.Right, Interpolate(fromX: previousX, fromY: previousY, toX: vertexX, toY: vertexY, x: rect.Right)));

				return _figure;
			}

			_figure.Add(new Point(vertexX, vertexY));

			previousX = vertexX;
			previousY = vertexY;
		}
	}

	/// <summary>Builds the straight figure of a rectangle, along its bottom edge.</summary>
	/// <param name="rect">The line-box rectangle to underline.</param>
	/// <returns>The two points of the figure, valid until the next <c>Build</c> call.</returns>
	internal IReadOnlyList<Point> BuildStraight(Rect rect)
	{
		_figure.Clear();

		double y = rect.Bottom - Options.StraightInset;

		_figure.Add(new Point(rect.Left, y));
		_figure.Add(new Point(rect.Right, y));

		return _figure;
	}

	private static double Interpolate(double fromX, double fromY, double toX, double toY, double x) =>
		fromY + ((x - fromX) / (toX - fromX) * (toY - fromY));
}
