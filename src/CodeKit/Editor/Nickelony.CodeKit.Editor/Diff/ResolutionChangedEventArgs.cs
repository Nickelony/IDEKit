using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Carries the merge that a merge view holds after a conflict was settled, edited or reopened.</summary>
public sealed class ResolutionChangedEventArgs : EventArgs
{
	/// <param name="result">The merge with the decisions taken so far.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public ResolutionChangedEventArgs(MergeResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		Result = result;
	}

	/// <summary>The merge with the decisions taken so far.</summary>
	public MergeResult Result { get; }

	/// <summary>The number of conflicts that have no decision.</summary>
	public int UnresolvedCount => Result.Conflicts.Count(conflict => !Result.Decisions.ContainsKey(conflict.Index));

	/// <summary>
	/// Whether every conflict has a decision, so the result text holds no conflict markers of the merge.
	/// </summary>
	public bool IsResolved => Result.IsResolved;
}
