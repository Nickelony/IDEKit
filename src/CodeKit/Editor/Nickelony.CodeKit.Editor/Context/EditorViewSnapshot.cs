using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>What one editor shows of a document at one moment, in the terms of the text model.</summary>
/// <param name="Text">The text of the document as the editor holds it.</param>
/// <param name="CaretOffset">The zero-based offset of the caret.</param>
/// <param name="Selection">The selected range; an empty range is a caret without a selection.</param>
/// <param name="FirstVisibleLineIndex">
/// The zero-based first line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
/// <param name="LastVisibleLineIndex">
/// The zero-based last line the editor shows, or <see langword="null"/> when it has not been laid out.
/// </param>
public sealed record EditorViewSnapshot(string Text, int CaretOffset, TextRange Selection, int? FirstVisibleLineIndex, int? LastVisibleLineIndex);
