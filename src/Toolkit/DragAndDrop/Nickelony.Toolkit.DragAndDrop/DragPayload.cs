namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a drag carries to a drop target: the session of a source in this hub, or the files and the text
/// of a drag from outside, with the kind of items it names.
/// </summary>
public sealed class DragPayload
{
	private readonly DragDescriptor? _foreign;

	internal DragPayload(DragSession? session, DragDescriptor? foreign, IReadOnlyList<string> filePaths, string? text)
	{
		Session = session;
		_foreign = foreign;

		FilePaths = filePaths;
		Text = text;
	}

	/// <summary>The session of the drag, or <see langword="null"/> when the drag comes from outside this hub.</summary>
	public DragSession? Session { get; }

	/// <summary>
	/// The kind of items that a drag of another hub or process names, or <see langword="null"/> when the drag
	/// names none.
	/// </summary>
	public string? ForeignSourceKind => _foreign?.SourceKind;

	/// <summary>Whether the drag names a source of another process; an ended session of this process is not.</summary>
	public bool IsFromOtherProcess => _foreign is { } foreign && foreign.ProcessId != Environment.ProcessId;

	/// <summary>
	/// Whether the drag names a session of this process that this hub does not hold, so its source belongs
	/// to another hub.
	/// </summary>
	/// <remarks>
	/// A target sees a drag of this process only while that drag runs, so a descriptor of this process
	/// that no session of the hub answers to names a source under another hub, and the target would refuse every drop
	/// with no visible cause.
	/// </remarks>
	public bool IsFromOtherHub => _foreign is { } foreign && foreign.ProcessId == Environment.ProcessId;

	/// <summary>The paths of the files the drag carries.</summary>
	public IReadOnlyList<string> FilePaths { get; }

	/// <summary>The text the drag carries, or <see langword="null"/>.</summary>
	public string? Text { get; }

	/// <summary>
	/// Whether the drag came from outside this hub: another application, another process or a source of another hub.
	/// </summary>
	public bool IsExternal => Session is null;

	/// <summary>Returns the dragged items when they are of a type.</summary>
	/// <typeparam name="TSource">The type of the items the caller accepts.</typeparam>
	/// <param name="items">The items when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the drag comes from a session whose items
	/// are all of the type; otherwise, <see langword="false"/>.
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
