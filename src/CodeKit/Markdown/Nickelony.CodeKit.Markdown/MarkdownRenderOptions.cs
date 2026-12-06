using System.Collections.Frozen;
using Microsoft.Extensions.Logging;

namespace Nickelony.CodeKit.Markdown;

/// <summary>Configures how Markdown content is rendered and how its links and code blocks are handled.</summary>
/// <remarks>
/// Options instances are immutable. Assigned collections are copied and frozen on assignment,
/// so later changes to an assigned collection are not observed; record equality still compares the copied
/// collection instances by reference, not their contents, so two options with equal collection contents are not equal.
/// Interaction and scrolling behavior is captured when an element is created, so changing an option later
/// does not affect existing elements.
/// </remarks>
public sealed record MarkdownRenderOptions
{
	// The defaults are shared by every instance; an assigned collection replaces its field with a
	// frozen copy under the same case-insensitive semantics. The static fields precede Default because
	// static initializers run in textual order and Default captures them in its field initializers.
	private static readonly FrozenSet<string> s_defaultSupportedLinkSchemes = FrozenSet.ToFrozenSet<string>(
		[Uri.UriSchemeHttp, Uri.UriSchemeHttps],
		StringComparer.OrdinalIgnoreCase
	);

	private static readonly FrozenDictionary<string, string> s_defaultHighlightingAliases = FrozenDictionary.ToFrozenDictionary<string, string>(
		[],
		StringComparer.OrdinalIgnoreCase
	);

	/// <summary>The options with every member at its default value.</summary>
	public static MarkdownRenderOptions Default { get; } = new();

	private readonly IReadOnlySet<string> _supportedLinkSchemes = s_defaultSupportedLinkSchemes;
	private readonly IReadOnlyDictionary<string, string> _highlightingAliases = s_defaultHighlightingAliases;
	private readonly string _imagePlaceholderText = "image";

	/// <summary>Whether content that exceeds the theme limits may scroll; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// When <see langword="false"/>,
	/// rendered content cannot scroll through any input, and vertical overflow is clipped at the theme limit. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md#theme-and-options">Markdown guide</see>
	/// describes the scrolling policy, including standalone code-block editors.
	/// </remarks>
	public bool AllowScrolling { get; init; } = true;

	/// <summary>
	/// What rendered content does when a table needs more width than <see cref="MarkdownRenderTheme.MaxWidth"/>;
	/// defaults to <see cref="MarkdownWideContentMode.Clip"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A table wraps its cells down to a narrow
	/// column before it needs more room, so a table with many columns reaches the limit. The width it needs
	/// counts a fixed minimum for each column and does not measure the text, so a cell that holds a token
	/// that cannot wrap, such as a long URL, can need more, and the part beyond the counted width is clipped. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md#wide-content">Markdown guide</see>
	/// owns the strategies and the width a table needs.
	/// </para>
	/// <para>
	/// <see cref="MarkdownWideContentMode.ScrollHorizontally"/> has an effect only while <see cref="AllowScrolling"/>
	/// is <see langword="true"/> and the theme has a finite maximum width. The enum can grow, so a consumer
	/// that switches over it keeps a default branch.
	/// </para>
	/// </remarks>
	public MarkdownWideContentMode WideContent { get; init; }

	/// <summary>Whether the created elements route mouse-wheel input; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// When <see langword="true"/>, a wheel over a scrollable code block moves the block before the viewer,
	/// and a wheel the viewer cannot consume is handed to an enclosing host scroller. When <see langword="false"/>,
	/// no wheel handler is attached: the viewer keeps the toolkit's default behavior, which consumes a wheel event
	/// at the viewer even when the viewer cannot scroll it.
	/// </remarks>
	public bool AllowWheelChaining { get; init; } = true;

	/// <summary>
	/// Whether rendered content allows interaction: text selection in the rendered viewer and keyboard focus
	/// on activatable links; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// When <see langword="false"/>, the rendered content is passive, matching tooltip semantics: the viewer does not
	/// allow text selection, links are not keyboard-reachable unless <see cref="AllowLinkFocus"/> is
	/// <see langword="true"/>, and inline code is a bordered chip. When <see langword="true"/>, hosts presenting
	/// content in a document-style surface can let users select text and reach activatable links with the keyboard,
	/// unless <see cref="AllowLinkFocus"/> is <see langword="false"/>, and inline code is text of its paragraph
	/// in the code font on the code background, so select-all and copy include it. Rendered content is never editable,
	/// and code-block interaction stays governed by <see cref="AllowCodeBlockSelection"/>. A link that is not
	/// activatable stays unfocusable, so interaction-enabled content adds no dead keyboard stops.
	/// </remarks>
	public bool AllowContentInteraction { get; init; }

	/// <summary>
	/// Whether a code block allows mouse text selection and text drag-and-drop; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// Code blocks take no keyboard focus unless <see cref="CodeBlockFocus"/> says so; this controls mouse
	/// selection and drag-and-drop only. When <see langword="false"/>,
	/// code blocks are passive. When <see langword="true"/>, hosts presenting content outside a tooltip
	/// can let users select code with the mouse, drag it out, or copy it programmatically through the editor.
	/// A host that needs keyboard copy sets <see cref="CodeBlockFocus"/>, or presents its own editor
	/// from <c>MarkdownRenderer.CreateCodeBlockEditor</c> and makes it focusable itself, because the returned editor
	/// is host-owned.
	/// </remarks>
	public bool AllowCodeBlockSelection { get; init; }

	/// <summary>
	/// Whether a link is underlined, whether or not its target can be opened; defaults to <see langword="true"/>.
	/// </summary>
	public bool UnderlineLinks { get; init; } = true;

	/// <summary>
	/// Whether the pointer shows the hand cursor over an activatable link; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// When <see langword="false"/>, an activatable link shows the arrow, as a link that is not activatable always does.
	/// </remarks>
	public bool UseHandCursorOverLinks { get; init; } = true;

	/// <summary>
	/// Whether an activatable link is a keyboard stop, or <see langword="null"/> (the default)
	/// to follow <see cref="AllowContentInteraction"/>.
	/// </summary>
	/// <remarks>
	/// A link that is not activatable, because its target cannot be opened or no opener is set, is never a keyboard
	/// stop, so a value of <see langword="true"/> adds no dead stop either.
	/// </remarks>
	public bool? AllowLinkFocus { get; init; }

	/// <summary>
	/// Whether a code block, embedded or from <c>MarkdownRenderer.CreateCodeBlockEditor</c>, takes keyboard focus
	/// and a Tab stop; defaults to <see cref="MarkdownCodeBlockFocusMode.None"/>.
	/// </summary>
	/// <remarks>
	/// A host that needs keyboard copy of a code block, or a code block in the reading order of a keyboard user,
	/// sets <see cref="MarkdownCodeBlockFocusMode.Focusable"/> or <see cref="MarkdownCodeBlockFocusMode.TabStop"/>.
	/// A standalone editor from <c>MarkdownRenderer.CreateCodeBlockEditor</c> follows it too and belongs to the host,
	/// which can change its focus afterwards.
	/// </remarks>
	public MarkdownCodeBlockFocusMode CodeBlockFocus { get; init; }

	/// <summary>The text that stands for an image that has no URL; defaults to <c>image</c>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned value is empty or white space.</exception>
	/// <remarks>
	/// A host localizes or restyles the word here. An image that has a URL shows the URL.
	/// </remarks>
	public string ImagePlaceholderText
	{
		get => _imagePlaceholderText;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_imagePlaceholderText = value;
		}
	}

	/// <summary>The URI schemes that may be opened from links; defaults to HTTP and HTTPS.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The assigned set is copied and frozen on assignment and always compared case-insensitively,
	/// so later changes to the assigned collection are not observed and scheme casing never matters.
	/// Email autolinks (for example <c>&lt;user@example.com&gt;</c>) target <c>mailto:</c> and stay unopenable
	/// until the set allows the <c>mailto</c> scheme. A link is activatable only while <see cref="TryOpenLink"/> or
	/// <see cref="TryOpenLinkFallback"/> is set.
	/// </remarks>
	public IReadOnlySet<string> SupportedLinkSchemes
	{
		get => _supportedLinkSchemes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_supportedLinkSchemes = FrozenSet.ToFrozenSet(value, StringComparer.OrdinalIgnoreCase);
		}
	}

	/// <summary>
	/// Additional highlighting aliases for the code-block language of a fence; defaults to an empty map.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// Keys are language identifiers taken from a fence's info string,
	/// and values are highlighting definition names or file extensions that the editor recognizes.
	/// The assigned map is copied and frozen on assignment and always compared case-insensitively, so later changes
	/// to the assigned collection are not observed and key casing never matters. Aliases are consulted last,
	/// only when the language resolves neither as a highlighting definition name nor as a file extension. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/MarkdownGuide.md#code-blocks">Markdown guide</see>
	/// owns the resolution order and the host-owned definitions.
	/// </remarks>
	public IReadOnlyDictionary<string, string> HighlightingAliases
	{
		get => _highlightingAliases;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_highlightingAliases = FrozenDictionary.ToFrozenDictionary(value, StringComparer.OrdinalIgnoreCase);
		}
	}

	/// <summary>The callback that opens a supported link; defaults to <see langword="null"/>.</summary>
	/// <remarks>
	/// <para>
	/// A host with one opener sets <see cref="TryOpenLink"/>. The callback runs on the UI
	/// thread when a link whose scheme is listed in <see cref="SupportedLinkSchemes"/> is activated.
	/// Return <see langword="true"/> when the link was handled. A <see langword="false"/> result or an exception
	/// counts as not handled and falls through to <see cref="TryOpenLinkFallback"/>, except an out-of-memory
	/// or cancellation exception, which propagates. When neither callback handles the activation, the click is ignored.
	/// An exception that falls through is reported as a warning through <see cref="Logger"/> when one is set.
	/// </para>
	/// <para>
	/// A link is activatable only while <see cref="TryOpenLink"/> or <see cref="TryOpenLinkFallback"/> is set. Without
	/// either, a link keeps its color and underline, shows the arrow and stays out of the keyboard tab order.
	/// </para>
	/// </remarks>
	public Func<Uri, bool>? TryOpenLink { get; init; }

	/// <summary>
	/// The callback that opens a supported link which <see cref="TryOpenLink"/> declined, threw on, or is not set for,
	/// whatever the scheme of the link; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// This callback is the last step of the activation chain; see <see cref="TryOpenLink"/> for the chain contract,
	/// which governs the result and exceptions of both callbacks.
	/// </remarks>
	public Func<Uri, bool>? TryOpenLinkFallback { get; init; }

	/// <summary>
	/// An optional logger for rendering diagnostics; defaults to <see langword="null"/>, which does not log.
	/// </summary>
	/// <remarks>
	/// When set, rendering failures, link-open failures, and a code-block language that is left to built-in
	/// resolution and finds no highlighting are reported through it; the binding that reports an event declares its id
	/// on a <c>LoggerMessage</c> attribute. Without a logger, failures are not reported.
	/// </remarks>
	public ILogger? Logger { get; init; }
}
