using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that expands or collapses one row of the hierarchy panel.</summary>
/// <param name="Index">
/// The zero-based position of the row in the panel, as the rows of the hierarchy answer give it.
/// </param>
internal sealed record ToggleHierarchyArguments(
	[property: Description(
		"The zero-based index of the row in the hierarchy panel. An expanded row collapses, and a collapsed row loads its children once and expands."
	)]
		int Index
);
