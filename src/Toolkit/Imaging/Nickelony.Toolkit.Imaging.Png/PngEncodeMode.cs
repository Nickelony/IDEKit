namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>Which trade the PNG encoder makes between the size of the file and the time it takes.</summary>
public enum PngEncodeMode
{
	/// <summary>
	/// Each row takes the filter that leaves the smallest residuals and the data is deflated at the optimal level, which writes the
	/// smallest file and takes the longest. A file that is written once, such as an icon, wants this.
	/// </summary>
	Smallest = 0,

	/// <summary>
	/// Each row takes the Sub filter and the data is deflated at the fastest level, which writes a larger file in a fraction of the
	/// time. A texture that is written on every save wants this.
	/// </summary>
	Fast = 1,
}
