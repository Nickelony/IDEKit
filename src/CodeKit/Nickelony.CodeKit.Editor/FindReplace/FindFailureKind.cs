namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>Why a find could not run, which <see cref="FindController"/> reports instead of throwing.</summary>
public enum FindFailureKind
{
	/// <summary>The find ran.</summary>
	None = 0,

	/// <summary>The regular expression is malformed.</summary>
	InvalidPattern = 1,

	/// <summary>A match attempt ran past <see cref="FindController.MatchTimeout"/>.</summary>
	TimedOut = 2,
}
