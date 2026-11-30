namespace Nickelony.Toolkit.Imaging.Png;

/// <summary>Which trade the PNG encoder makes between the size of the file and the time it takes.</summary>
/// <remarks>
/// A host that switches over the mode keeps a default branch, because a later release may add a member for another trade.
/// </remarks>
public enum PngEncodeMode
{
	/// <summary>
	/// The data is deflated at the optimal level, and each row takes the filter that leaves the smallest residuals of the five
	/// that PNG defines, which writes a small file and takes the longest. A file that is written once, such as an icon, wants this.
	/// </summary>
	Optimal = 0,

	/// <summary>
	/// Each row takes the Sub filter and the data is deflated at the fastest level, which writes a larger file in a fraction of the
	/// time. A texture that is written on every save wants this.
	/// </summary>
	Fast = 1,
}
