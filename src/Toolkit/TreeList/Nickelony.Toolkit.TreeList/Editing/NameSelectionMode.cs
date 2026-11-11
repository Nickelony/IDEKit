namespace Nickelony.Toolkit.TreeList;

/// <summary>Which part of a name the inline box selects; F2 cycles through them.</summary>
internal enum NameSelectionMode
{
	/// <summary>The name without its extension.</summary>
	Stem = 0,

	/// <summary>The whole name.</summary>
	All = 1,

	/// <summary>The extension without its dot.</summary>
	Extension = 2,
}
