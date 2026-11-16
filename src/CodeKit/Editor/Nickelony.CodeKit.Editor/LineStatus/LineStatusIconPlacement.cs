namespace Nickelony.CodeKit.Editor.LineStatus;

/// <summary>The uniform scale and the offsets that place an icon's geometry in a line-status margin.</summary>
/// <remarks>
/// <see cref="LineStatusIconOperations.Place"/> computes it. <c>OffsetX</c> centers the scaled icon in the margin,
/// and <c>OffsetY</c> moves the top edge of the scaled icon to the origin; the margin adds the icon's vertical position
/// within its line to <c>OffsetY</c>.
/// </remarks>
public readonly record struct LineStatusIconPlacement(double Scale, double IconHeight, double OffsetX, double OffsetY);
