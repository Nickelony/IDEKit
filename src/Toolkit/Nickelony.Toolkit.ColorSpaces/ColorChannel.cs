namespace Nickelony.Toolkit.ColorSpaces;

/// <summary>Names one component of a color that an editor changes on its own.</summary>
/// <remarks>
/// The enum can grow as the package learns another color space, and an existing value keeps its meaning.
/// </remarks>
public enum ColorChannel
{
	/// <summary>The hue of an <see cref="HsvColor"/>, as a position on the full circle.</summary>
	Hue = 0,

	/// <summary>The saturation of an <see cref="HsvColor"/>.</summary>
	Saturation = 1,

	/// <summary>The value, the brightness of the strongest channel, of an <see cref="HsvColor"/>.</summary>
	Value = 2,

	/// <summary>The red channel.</summary>
	Red = 3,

	/// <summary>The green channel.</summary>
	Green = 4,

	/// <summary>The blue channel.</summary>
	Blue = 5,

	/// <summary>The alpha channel.</summary>
	Alpha = 6,
}
