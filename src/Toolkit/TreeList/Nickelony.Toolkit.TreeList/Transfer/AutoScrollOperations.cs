namespace Nickelony.Toolkit.TreeList;

/// <summary>Computes how fast the list scrolls while the pointer drags near its top or bottom edge.</summary>
internal static class AutoScrollOperations
{
	private const double EdgeSize = 35.0;
	private const double SpeedFactor = 0.3;
	private const double MaxStep = 14.0;

	/// <summary>Gets the scroll step for a pointer position.</summary>
	/// <param name="pointerY">The vertical position of the pointer in the viewport.</param>
	/// <param name="viewportHeight">The height of the viewport.</param>
	/// <returns>
	/// A negative step near the top edge, a positive step near the bottom edge and zero elsewhere. The step grows with the depth into the edge band,
	/// from 1 to a cap of 14; a viewport shorter than four edge bands uses a quarter of its height as the band.
	/// </returns>
	internal static double GetStep(double pointerY, double viewportHeight)
	{
		if (viewportHeight <= 0.0)
			return 0.0;

		double edge = Math.Min(EdgeSize, viewportHeight / 4.0);

		if (pointerY < edge)
			return -StepForDepth(edge - Math.Max(pointerY, 0.0));

		double fromBottom = viewportHeight - pointerY;

		return fromBottom < edge ? StepForDepth(edge - Math.Max(fromBottom, 0.0)) : 0.0;
	}

	private static double StepForDepth(double depth) => Math.Min(MaxStep, Math.Max(1.0, SpeedFactor * depth));
}
