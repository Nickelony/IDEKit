namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Names one of the three texts a merge view shows above its result.</summary>
public enum MergeSide
{
	/// <summary>The common ancestor of the two sides.</summary>
	Base = 0,

	/// <summary>The side the user is on, which a text merge calls ours.</summary>
	Current = 1,

	/// <summary>The side that is merged in, which a text merge calls theirs.</summary>
	Incoming = 2,
}
