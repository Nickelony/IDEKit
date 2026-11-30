namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>The choices of one encode of a PNG file.</summary>
public sealed record PngEncodeOptions
{
	private readonly PngEncodeMode _mode;

	/// <summary>The options that an encode uses unless the caller gives its own.</summary>
	public static PngEncodeOptions Default { get; } = new();

	/// <summary>The trade between the size of the file and the time it takes; defaults to <see cref="PngEncodeMode.Smallest"/>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is no member of <see cref="PngEncodeMode"/>.</exception>
	public PngEncodeMode Mode
	{
		get => _mode;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "The mode is no member of PngEncodeMode.");

			_mode = value;
		}
	}
}
