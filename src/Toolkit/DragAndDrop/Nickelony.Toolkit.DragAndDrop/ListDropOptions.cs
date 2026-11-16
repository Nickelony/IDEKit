using System.Collections;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// Stores how the built-in policies change a list: the hooks that insert, remove and move items, and the clone
/// of a copy.
/// </summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> and override only the hooks needed with a <c>with</c> expression. A host that wraps
/// an <c>ObservableCollection&lt;T&gt;</c> sets <see cref="Move"/> to its <c>Move</c>, which raises one change,
/// and a host with a model or an undo stack sets each hook to call its commands. A host that needs more writes
/// an <see cref="IDropPolicy"/> over <see cref="DropRequest.InsertIndex"/> and <see cref="DropRequest.TargetItem"/>.
/// </para>
/// <para>
/// The hooks run on the UI thread.
/// </para>
/// </remarks>
public sealed record ListDropOptions
{
	private readonly Action<IList, int, object> _insert = static (list, index, item) => list.Insert(index, item);
	private readonly Action<IList, int> _remove = static (list, index) => list.RemoveAt(index);
	private readonly DragOptions _drag = DragOptions.Default;

	/// <summary>
	/// The default options: the calls of <see cref="IList"/>, no move hook, no copy and the default drag options.
	/// </summary>
	public static ListDropOptions Default { get; } = new();

	/// <summary>Inserts an item into a list at an index; the default calls <see cref="IList.Insert"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Action<IList, int, object> Insert
	{
		get => _insert;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_insert = value;
		}
	}

	/// <summary>Removes the item at an index from a list; the default calls <see cref="IList.RemoveAt"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Action<IList, int> Remove
	{
		get => _remove;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_remove = value;
		}
	}

	/// <summary>
	/// Moves the item at an index to another index of the same list;
	/// <see langword="null"/> removes and inserts instead.
	/// </summary>
	/// <remarks>
	/// The policy calls it only for the reorder of one item, with the index the item has once the list is without it.
	/// </remarks>
	public Action<IList, int, int>? Move { get; init; }

	/// <summary>
	/// Creates the copy of an item that a copy between two lists inserts, or is <see langword="null"/> for items
	/// that offer no copy.
	/// </summary>
	public Func<object, object>? CloneItem { get; init; }

	/// <summary>The keys that turn a move into a copy or a link.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public DragOptions Drag
	{
		get => _drag;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_drag = value;
		}
	}
}
