namespace Nickelony.Toolkit.Tasks;

/// <summary>Chooses how a matcher reads the file name that a tool prints.</summary>
/// <remarks>
/// The enum can grow as a matcher learns another way to read a file name, and an existing value keeps its meaning. A host
/// passes a mode to a matcher and does not switch over it.
/// </remarks>
public enum ProblemFileLocationMode
{
	/// <summary>
	/// The name is a full path as the tool printed it, so a name that is not fully qualified names no file.
	/// </summary>
	Absolute = 1,

	/// <summary>
	/// The name is relative to <see cref="ProblemMatcher.BaseDirectory"/>, or to the folder that the session is created
	/// with when that is <see langword="null"/>, and a fully qualified name stays as it is.
	/// </summary>
	Relative = 2,

	/// <summary>
	/// The name is tried as a full path and then relative to <see cref="ProblemMatcher.BaseDirectory"/>,
	/// or to the folder that the session is created with when that is <see langword="null"/>, and the first candidate
	/// that names an existing file wins.
	/// </summary>
	/// <remarks>
	/// When neither candidate names an existing file, the first candidate that can be formed is used.
	/// </remarks>
	AutoDetect = 3,
}
