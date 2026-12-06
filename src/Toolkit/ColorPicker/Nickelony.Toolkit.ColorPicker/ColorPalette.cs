using System.Collections.ObjectModel;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker;

/// <summary>
/// A named list of color slots, each holding a color or nothing, that a picker shows as a grid of swatches.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IsEditable"/> says whether the user may assign a slot from the picker; the owner of the palette changes
/// it at any time with <see cref="SetSlot"/> and <see cref="Replace"/>. <see cref="Changed"/> follows each change,
/// so a host that keeps the custom colors of a user saves them there. A grid observes the palette only while it is
/// shown, so a palette that lives as long as the application does not keep the grids of closed pickers alive.
/// </para>
/// <para>
/// A palette is used from one thread, the thread of the picker that shows it.
/// </para>
/// </remarks>
public sealed class ColorPalette
{
	private ReadOnlyCollection<ArgbColor?> _slots;

	/// <summary>
	/// Creates a palette that copies the slots, so a later change to the source does not reach the palette.
	/// </summary>
	/// <param name="name">The name that a picker shows above the swatches.</param>
	/// <param name="slots">The slots in order; <see langword="null"/> is an empty slot.</param>
	/// <param name="isEditable">
	/// <see langword="true"/> when the user may assign and clear a slot from the picker.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="name"/> or <paramref name="slots"/> is <see langword="null"/>.
	/// </exception>
	public ColorPalette(string name, IEnumerable<ArgbColor?> slots, bool isEditable = false)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(slots);

		Name = name;
		IsEditable = isEditable;

		ArgbColor?[] copy = [.. slots];

		_slots = Array.AsReadOnly(copy);
	}

	/// <summary>Raised after a slot or the whole list changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The name that a picker shows above the swatches.</summary>
	public string Name { get; }

	/// <summary>Whether the user may assign and clear a slot from the picker.</summary>
	public bool IsEditable { get; }

	/// <summary>
	/// The slots in order, where <see langword="null"/> is an empty slot; a later change gives a new list and leaves
	/// this one as it was.
	/// </summary>
	/// <remarks>
	/// The list is read-only all the way down: a cast of it reaches no storage that the palette uses.
	/// </remarks>
	public IReadOnlyList<ArgbColor?> Slots => _slots;

	/// <summary>Replaces the color of one slot.</summary>
	/// <param name="index">The index of the slot.</param>
	/// <param name="color">The new color, or <see langword="null"/> to empty the slot.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="index"/> is negative or not below the number of slots.
	/// </exception>
	public void SetSlot(int index, ArgbColor? color)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _slots.Count);

		if (_slots[index] == color)
			return;

		ArgbColor?[] changed = [.. _slots];
		changed[index] = color;
		_slots = Array.AsReadOnly(changed);

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>Replaces every slot, which also changes the number of slots.</summary>
	/// <param name="slots">The new slots in order; <see langword="null"/> is an empty slot.</param>
	/// <exception cref="ArgumentNullException"><paramref name="slots"/> is <see langword="null"/>.</exception>
	public void Replace(IEnumerable<ArgbColor?> slots)
	{
		ArgumentNullException.ThrowIfNull(slots);

		ArgbColor?[] replaced = [.. slots];

		if (replaced.SequenceEqual(_slots))
			return;

		_slots = Array.AsReadOnly(replaced);

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
