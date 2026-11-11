namespace Nickelony.Toolkit.TreeList;

/// <summary>What a drag carries to a drop target: the session of a tree in this process, or only files and text from outside.</summary>
public sealed class TreeListDragPayload
{
	private readonly TreeListDragDescriptor? _foreign;

	internal TreeListDragPayload(TreeListDragSession? session, TreeListDragDescriptor? foreign, IReadOnlyList<string> files, string? text)
	{
		Session = session;
		_foreign = foreign;

		Files = files;
		Text = text;
	}

	/// <summary>The session of the drag, or <see langword="null"/> when the drag comes from outside this hub.</summary>
	public TreeListDragSession? Session { get; }

	/// <summary>
	/// The kind of items that a drag of a tree list from outside this hub names, or <see langword="null"/> when the drag names none.
	/// </summary>
	public string? ForeignSourceKind => _foreign?.SourceKind;

	/// <summary>Whether the drag names a tree list of another process; an ended session of this process is not.</summary>
	public bool IsFromOtherProcess => _foreign is { } foreign && foreign.ProcessId != Environment.ProcessId;

	/// <summary>The paths of the files the drag carries.</summary>
	public IReadOnlyList<string> Files { get; }

	/// <summary>The text the drag carries, or <see langword="null"/>.</summary>
	public string? Text { get; }

	/// <summary>Whether the drag came from outside this hub: another application, another process or a tree of another hub.</summary>
	public bool IsExternal => Session is null;

	/// <summary>Gets the dragged items when they are of a type.</summary>
	/// <typeparam name="TSource">The type of the items the caller accepts.</typeparam>
	/// <param name="items">The items when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the drag comes from a session whose items are all of the type; otherwise, <see langword="false"/>.
	/// </returns>
	public bool TryGetItems<TSource>(out IReadOnlyList<TSource> items)
	{
		if (Session is { } session && session.Items.All(item => item is TSource))
		{
			items = [.. session.Items.Cast<TSource>()];
			return true;
		}

		items = [];
		return false;
	}
}
