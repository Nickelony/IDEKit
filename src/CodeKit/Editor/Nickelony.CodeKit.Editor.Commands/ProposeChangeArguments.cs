using System.ComponentModel;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// The arguments of the command that proposes edits to one or more documents for the person to review.
/// </summary>
/// <param name="Edits">The replacements, each applied to the proposal of its document after the ones before it.</param>
/// <param name="Description">What the change does, for the title of the review.</param>
internal sealed record ProposeChangeArguments(
	[property: Description(
		"The replacements to propose. Several may name one document, and each finds its text in the result of the ones before it."
	)]
		IReadOnlyList<ProposedEdit> Edits,

	[property: Description("A short sentence about what the change does, shown as the title of the review.")] string? Description = null
);
