using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Carries the diff that a diff view computed after one of its texts changed.</summary>
public sealed class DiffUpdatedEventArgs : EventArgs
{
	/// <param name="result">The new diff.</param>
	/// <exception cref="ArgumentNullException"><paramref name="result"/> is <see langword="null"/>.</exception>
	public DiffUpdatedEventArgs(DiffResult result)
	{
		ArgumentNullException.ThrowIfNull(result);
		Result = result;
	}

	/// <summary>The diff between the original and the modified text of the view.</summary>
	public DiffResult Result { get; }
}
