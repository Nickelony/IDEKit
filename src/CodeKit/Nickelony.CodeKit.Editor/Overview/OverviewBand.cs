namespace Nickelony.CodeKit.Editor.Overview;

/// <summary>A vertical band of an overview ruler, in device-independent units from the top of the ruler.</summary>
/// <param name="Top">The distance from the top of the ruler to the top of the band.</param>
/// <param name="Height">The height of the band.</param>
public readonly record struct OverviewBand(double Top, double Height)
{
	/// <summary>The distance from the top of the ruler to the bottom of the band.</summary>
	public double Bottom => Top + Height;
}
