namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// Computes how fast a control scrolls while the pointer drags near the start or the end of its layout axis.
/// </summary>
public static class AutoScrollCalculator
{
	private const double EdgeSize = 35.0;
	private const double SpeedFactor = 0.3;
	private const double MaxStep = 14.0;

	/// <summary>Returns the scroll step for a pointer position.</summary>
	/// <param name="position">The position of the pointer along the layout axis, relative to the viewport.</param>
	/// <param name="viewportExtent">The extent of the viewport along the layout axis.</param>
	/// <returns>
	/// A negative step near the start edge, a positive step near the end edge and zero elsewhere. The step grows
	/// with the depth into the edge band, from 1 to a cap of 14.
	/// </returns>
	/// <remarks>
	/// A viewport shorter than four edge bands uses a quarter of its extent as the band.
	/// </remarks>
	public static double GetStep(double position, double viewportExtent)
	{
		if (viewportExtent <= 0.0)
			return 0.0;

		double edge = Math.Min(EdgeSize, viewportExtent / 4.0);

		if (position < edge)
			return -StepForDepth(edge - Math.Max(position, 0.0));

		double fromEnd = viewportExtent - position;

		return fromEnd < edge ? StepForDepth(edge - Math.Max(fromEnd, 0.0)) : 0.0;
	}

	private static double StepForDepth(double depth) => Math.Min(MaxStep, Math.Max(1.0, SpeedFactor * depth));
}
