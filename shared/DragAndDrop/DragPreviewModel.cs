#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>What a <see cref="DragPreview"/> shows: the dragged items and the label of the drag.</summary>
/// <remarks>
/// The default template of the preview draws the <see cref="Label"/>. A template of a host draws
/// the <see cref="Items"/> as it likes, such as a stack of the first few, and reads <see cref="Count"/> for a badge.
/// </remarks>
public sealed class DragPreviewModel
{
	/// <summary>Creates the model of a preview.</summary>
	/// <param name="items">The dragged items in visual order.</param>
	/// <param name="label">The text of the drag, such as the name of the one item or the number of items.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="items"/> or <paramref name="label"/> is <see langword="null"/>.
	/// </exception>
	public DragPreviewModel(IReadOnlyList<object> items, string label)
	{
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(label);

		Items = items;
		Label = label;
	}

	/// <summary>The dragged items in visual order.</summary>
	public IReadOnlyList<object> Items { get; }

	/// <summary>The number of dragged items.</summary>
	public int Count => Items.Count;

	/// <summary>The text of the drag, as the source policy labels it.</summary>
	public string Label { get; }
}
