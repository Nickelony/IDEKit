using Nickelony.CodeKit.Markdown.Model;

namespace Nickelony.CodeKit.Markdown.Planning;

/// <summary>An inline node of a Markdown render plan, with every layout decision already made.</summary>
/// <remarks>
/// <see cref="MarkdownRenderPlanner"/> builds the tree from the content model, and an emitter creates one toolkit
/// element per node. The nodes carry no toolkit type, brush or font; the emitter resolves those from the theme.
/// </remarks>
public abstract record MarkdownInlinePlan
{
	private protected MarkdownInlinePlan() { }
}

/// <summary>Literal text shown with the surrounding block's style.</summary>
/// <param name="Text">The text to show.</param>
public sealed record MarkdownTextPlan(string Text) : MarkdownInlinePlan;

/// <summary>An inline code span, shown in a bordered code surface.</summary>
/// <remarks>
/// The surface is an embedded control, so it lies outside the text range
/// of the block and a selection skips it. <see cref="MarkdownRenderPlanner"/> plans <see cref="MarkdownCodeTextPlan"/>
/// instead while content interaction is enabled. <c>MaxWidth</c> is the widest the text may grow before it wraps
/// inside the border.
/// </remarks>
public sealed record MarkdownCodeSpanPlan(
	string Text,
	MarkdownThickness Padding,
	MarkdownThickness BorderThickness,
	double CornerRadius,
	double MaxWidth
) : MarkdownInlinePlan;

/// <summary>
/// An inline code span shown as text of the surrounding block, in the code font on the code background.
/// </summary>
/// <param name="Text">The code text.</param>
/// <remarks>
/// The text takes part in the block's text range, so a selection and a copy include it. It has no border,
/// padding or corner radius, because those belong to an embedded control.
/// </remarks>
public sealed record MarkdownCodeTextPlan(string Text) : MarkdownInlinePlan;

/// <summary>A link, which keeps its link affordances whether or not a click can open it.</summary>
/// <param name="OpenableUri">
/// The absolute target the renderer may open, or <see langword="null"/> when the link is not activatable: its target
/// is not absolute, its scheme is not supported, or the options set no opener.
/// </param>
/// <param name="IsFocusable">
/// Whether the link is a keyboard stop: only an openable link is one, and only while
/// <see cref="MarkdownRenderOptions.AllowLinkFocus"/>, or <see cref="MarkdownRenderOptions.AllowContentInteraction"/>
/// when it is <see langword="null"/>, is <see langword="true"/>.
/// </param>
/// <param name="Inlines">The link's displayed content.</param>
public sealed record MarkdownLinkPlan(Uri? OpenableUri, bool IsFocusable, IReadOnlyList<MarkdownInlinePlan> Inlines) : MarkdownInlinePlan
{
	/// <summary>Whether the link is underlined; <see langword="true"/> unless the options turn it off.</summary>
	public bool IsUnderlined { get; init; } = true;

	/// <summary>
	/// Whether the pointer shows the hand cursor over the link,
	/// which only an activatable link has; <see langword="true"/> for such a link unless the options turn it off.
	/// </summary>
	public bool UsesHandCursor { get; init; } = true;
}

/// <summary>Bold, italic or strikethrough content.</summary>
/// <param name="Kind">The emphasis kind.</param>
/// <param name="Inlines">The emphasized content.</param>
public sealed record MarkdownEmphasisPlan(MarkdownEmphasisKind Kind, IReadOnlyList<MarkdownInlinePlan> Inlines) : MarkdownInlinePlan;

/// <summary>A hard line break.</summary>
public sealed record MarkdownLineBreakPlan : MarkdownInlinePlan;

/// <summary>The muted, italic placeholder shown for an image that has no alt text.</summary>
/// <param name="Text">
/// The placeholder text: the image target, or <see cref="MarkdownRenderOptions.ImagePlaceholderText"/> when the image has none.
/// </param>
public sealed record MarkdownImagePlaceholderPlan(string Text) : MarkdownInlinePlan;

/// <summary>A task-list checkbox, drawn as a text glyph in the surrounding block's style.</summary>
/// <param name="IsChecked">Whether the task is done.</param>
/// <param name="Glyph">The ballot box character for the state, which a toolkit shows as text.</param>
/// <remarks>
/// A host emitter that draws a control of its own reads <see cref="IsChecked"/>. The checkbox is display
/// only in every case.
/// </remarks>
public sealed record MarkdownTaskCheckboxPlan(bool IsChecked, string Glyph) : MarkdownInlinePlan;

/// <summary>A footnote reference, shown as superscript digits in the surrounding block's style.</summary>
/// <param name="Number">The footnote's number.</param>
/// <param name="Text">The number written in superscript digits, which a toolkit shows as text.</param>
public sealed record MarkdownFootnoteReferencePlan(int Number, string Text) : MarkdownInlinePlan;

/// <summary>A container that adds no style of its own to the inlines it groups.</summary>
/// <param name="Inlines">The grouped content.</param>
public sealed record MarkdownSpanPlan(IReadOnlyList<MarkdownInlinePlan> Inlines) : MarkdownInlinePlan;
