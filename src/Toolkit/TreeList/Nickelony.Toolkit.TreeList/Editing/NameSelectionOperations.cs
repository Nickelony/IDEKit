namespace Nickelony.Toolkit.TreeList;

/// <summary>Chooses the part of a name that the inline box selects, as the explorers of code editors do.</summary>
public static class NameSelectionOperations
{
	/// <summary>Gets the selection of a name.</summary>
	/// <param name="name">The name in the box.</param>
	/// <param name="isContainer">Whether the item is a container, whose name has no extension.</param>
	/// <param name="mode">Which part to select.</param>
	/// <returns>
	/// The span. A leading dot, as in <c>.gitignore</c>, starts the stem and not the extension, and a name without an extension selects
	/// all of it for every mode.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public static NameSelectionRange GetRange(string name, bool isContainer, NameSelectionMode mode)
	{
		ArgumentNullException.ThrowIfNull(name);

		int lastDot = name.LastIndexOf('.');

		if (isContainer || lastDot <= 0 || lastDot == name.Length - 1)
			return new NameSelectionRange(0, name.Length);

		return mode switch
		{
			NameSelectionMode.Stem => new NameSelectionRange(0, lastDot),
			NameSelectionMode.Extension => new NameSelectionRange(lastDot + 1, name.Length - lastDot - 1),
			_ => new NameSelectionRange(0, name.Length),
		};
	}

	/// <summary>Gets the mode after <paramref name="mode"/> in the F2 cycle: the stem, the whole name, the extension, the stem.</summary>
	/// <param name="mode">The current mode.</param>
	public static NameSelectionMode Next(NameSelectionMode mode)
	{
		return mode switch
		{
			NameSelectionMode.Stem => NameSelectionMode.All,
			NameSelectionMode.All => NameSelectionMode.Extension,
			_ => NameSelectionMode.Stem,
		};
	}
}
