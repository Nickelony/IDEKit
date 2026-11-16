namespace Nickelony.Toolkit.Tasks;

/// <summary>Chooses how a matcher reads the file name that a tool prints.</summary>
public enum ProblemFileLocationMode
{
	/// <summary>
	/// The name is a full path as the tool printed it, so a name that is not fully qualified names no file.
	/// </summary>
	Absolute = 1,

	/// <summary>The name is relative to the folder of the matcher, and a fully qualified name stays as it is.</summary>
	Relative = 2,

	/// <summary>
	/// The name is tried as a full path and then relative to the folder, and the first that names
	/// an existing file wins; when neither does, the first that can be formed is used.
	/// </summary>
	Either = 3,
}
