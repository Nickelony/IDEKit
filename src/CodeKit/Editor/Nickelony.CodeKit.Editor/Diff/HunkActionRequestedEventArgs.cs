using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Carries the hunk whose icon the user clicked in a diff view, before the view acts on it.</summary>
public sealed class HunkActionRequestedEventArgs : EventArgs
{
	/// <param name="hunk">The hunk of the current diff.</param>
	/// <param name="action">What the icon does.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hunk"/> is <see langword="null"/>.</exception>
	public HunkActionRequestedEventArgs(DiffHunk hunk, DiffHunkActionKind action)
	{
		ArgumentNullException.ThrowIfNull(hunk);

		Hunk = hunk;
		Action = action;
	}

	/// <summary>The hunk of the current diff.</summary>
	public DiffHunk Hunk { get; }

	/// <summary>What the icon does.</summary>
	public DiffHunkActionKind Action { get; }

	/// <summary>
	/// Whether a handler performed the action itself, so the view leaves its texts alone.
	/// The default is <see langword="false"/>.
	/// </summary>
	public bool Handled { get; set; }
}
