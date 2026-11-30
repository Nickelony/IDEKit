namespace Nickelony.Toolkit.Imaging.Psd;

/// <summary>The size and channels of the flattened image of a PSD file.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="Channels">The number of channels that the image data holds.</param>
/// <param name="BytesPerSample">The bytes of one sample: 1, 2 or 4.</param>
/// <param name="Large">Whether the file is a PSB, whose row length table has four bytes to an entry.</param>
internal readonly record struct PsdLayout(int Width, int Height, int Channels, int BytesPerSample, bool Large);
