using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>One fold for an editor to create, in the offsets of the text the provider read.</summary>
/// <param name="Range">
/// The text the fold hides: from the end of the first line of the range, so that line stays visible, to the end
/// of its last line. The range is never empty.
/// </param>
/// <param name="Kind">What the region is, as the provider classified it.</param>
/// <param name="CollapsedText">
/// The text that stands in for the hidden text, or <see langword="null"/> for the editor's own placeholder.
/// </param>
public sealed record FoldPlan(TextRange Range, FoldingRangeKind Kind, string? CollapsedText);
