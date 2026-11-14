namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>Asks the host what a restored layout does with one saved tab.</summary>
/// <param name="tab">The saved tab.</param>
/// <param name="groupId">The <see cref="EditorGroup.Id"/> of the group that holds it.</param>
/// <returns>
/// <see cref="EditorTabRestoreDecision.Keep"/> for a document that remains, with the host's object for the tab,
/// and <see cref="EditorTabRestoreDecision.Drop"/> otherwise.
/// </returns>
public delegate EditorTabRestoreDecision EditorTabRestorer(EditorTabState tab, string groupId);

/// <summary>The answer of an <see cref="EditorTabRestorer"/>: keep the saved tab, with the host's object for it, or drop it.</summary>
public sealed record EditorTabRestoreDecision
{
	private static readonly EditorTabRestoreDecision s_drop = new();

	private EditorTabRestoreDecision() { }

	/// <summary>Drops the tab, as the answer for a document that is gone.</summary>
	public static EditorTabRestoreDecision Drop => s_drop;

	/// <summary>Whether the tab stays in the restored layout.</summary>
	public bool IsKept { get; private init; }

	/// <summary>
	/// The host's object for the tab, which <see cref="EditorTab.Tag"/> returns, or <see langword="null"/> while the host sets it later
	/// with <see cref="EditorLayout.SetTag"/>.
	/// </summary>
	public object? Tag { get; private init; }

	/// <summary>Keeps the tab.</summary>
	/// <param name="tag">The host's object for the tab, or <see langword="null"/> when the host makes the view later.</param>
	/// <returns>The answer that keeps the tab.</returns>
	public static EditorTabRestoreDecision Keep(object? tag = null) => new() { IsKept = true, Tag = tag };
}
