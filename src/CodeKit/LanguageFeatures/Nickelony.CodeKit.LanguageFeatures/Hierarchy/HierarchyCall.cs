using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Hierarchy;

/// <summary>
/// Represents one caller or callee of an item of a call hierarchy, with the places where the call is made.
/// </summary>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional construction
/// and deconstruction keep compiling.
/// </remarks>
/// <param name="Item">
/// The symbol that makes the calls when the answer lists callers, and the symbol that is called when it lists callees.
/// </param>
/// <param name="CallRanges">
/// The ranges of the calls. They lie in the document of <paramref name="Item"/> for a caller, and in the document
/// of the item that was expanded for a callee, so the ranges always address the text of the caller.
/// </param>
public sealed record HierarchyCall(HierarchyItem Item, IReadOnlyList<TextPositionRange> CallRanges);
