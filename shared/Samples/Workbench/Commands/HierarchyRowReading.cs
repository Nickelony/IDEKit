namespace Nickelony.Samples;

/// <summary>One row of the hierarchy panel as a command reports it.</summary>
/// <param name="Index">
/// The position of the row in the panel, which the command that expands or collapses a row takes.
/// </param>
/// <param name="Depth">The number of parents above the row; a root has depth 0.</param>
/// <param name="Name">The name of the function or type.</param>
/// <param name="Detail">The short line beside the name, or <see langword="null"/>.</param>
/// <param name="State">
/// <c>collapsed</c> when the children are not shown and may exist, <c>expanded</c> when they are shown,
/// <c>leaf</c> when the provider listed none, and <c>loading</c> while the provider answers.
/// </param>
/// <param name="Path">The full path of the document the row opens when chosen.</param>
/// <param name="Start">
/// The position the row opens at: the first call for a caller or a callee, the name otherwise.
/// </param>
internal sealed record HierarchyRowReading(int Index, int Depth, string Name, string? Detail, string State, string Path, SamplePosition Start);
