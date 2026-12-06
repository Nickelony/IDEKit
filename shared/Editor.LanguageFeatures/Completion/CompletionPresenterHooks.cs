using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using Avalonia.Controls;
using AvaloniaEdit.CodeCompletion;
using TooltipContent = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using ICSharpCode.AvalonEdit.CodeCompletion;
using System.Windows;
using System.Windows.Controls;
using TooltipContent = System.Windows.UIElement;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>Groups the optional host hooks used by the <see cref="CompletionPresenter"/>.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Every hook is optional. Without hooks, the presenter still opens popups, tracks presentation state,
/// maps directive items through the default completion data adapter, and shows the descriptions
/// that the editor provides. The popup and tooltip stay unconfigured, and the tooltip renders no Markdown.
/// </description>
/// </item>
/// <item>
/// <description>
/// The hooks that guide the requests, the scope at the caret and the host context version,
/// belong to the engine-free <see cref="CompletionControllerHooks"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The presenter calls every hook on the text area's thread, and a task that a hook returns can complete on another
/// thread.
/// </description>
/// </item>
/// <item>
/// <description>
/// Host hooks should not throw. The standard request pipeline contains and logs a failure of a callback
/// or hook that it calls while a request runs or its directive is committed, so the failure cannot escape a timer
/// or dispatcher callback.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failure that escapes from another entry point, such as a direct popup open or refresh call,
/// propagates to its caller. When it happens while a popup is created or refreshed, the popup is closed and the tracked
/// state is reset.
/// </description>
/// </item>
/// <item>
/// <description>
/// The flat bag is deliberate: nested sizing and tooltip records would not reduce the number of members a host sets,
/// and one optional hook object keeps the wiring declarative. The popup and tooltip look is not a hook but a set
/// of theme keys.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class CompletionPresenterHooks
{
	/// <summary>
	/// The hook that configures a completion popup before it is shown, or reconfigures an open popup when a refresh
	/// replaces its items.
	/// </summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The hook is invoked after the presenter applied the replacement offsets and the items, and before the presenter
	/// sizes the popup and shows it, so any value the hook sets wins except the popup width.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The hook runs again when an open popup is refreshed in place, after the new items were applied.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host that installs an item template or changes the font in this hook
	/// gets a popup that fits them, because the presenter measures the popup width after the hook ran, from the items
	/// under the template, the font and the chrome that the popup has then.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The measured width is clamped
	/// to <see cref="CompletionPopupOptions.MinWidth"/> and <see cref="CompletionPopupOptions.MaxWidth"/>, so a host
	/// that needs an exact width sets both to it.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Action<CompletionPopup>? ConfigurePopup { get; init; }

	/// <summary>The hook that configures the completion tooltip after the presenter styles and places it.</summary>
	/// <remarks>
	/// The presenter
	/// applies the keyed tooltip style and the <see cref="CompletionPresentationOptions.TooltipPlacement"/>
	/// and <see cref="CompletionPresentationOptions.TooltipHorizontalOffset"/> options before invoking this hook,
	/// so a host can override any of those values. The hook runs only when a popup is opened, not when an open
	/// popup is refreshed. An exception it throws is handled as the remarks of the class describe for a host hook:
	/// the popup being opened is closed and the exception propagates to the caller of the open, unless the request
	/// pipeline contains and logs it.
	/// </remarks>
	public Action<ToolTip>? ConfigureTooltip { get; init; }

	/// <summary>
	/// The factory that maps provider items to completion data, or <see langword="null"/> for the package's
	/// default <see cref="CompletionItemAdapter"/>.
	/// </summary>
	/// <remarks>
	/// The factory is the single mapping point for directive items: it applies wherever the presenter
	/// maps shared items to completion data, in <see cref="CompletionPresenter.ApplyDirective"/>,
	/// which also shows the directive of <see cref="CompletionController.RequestAsync"/>. A factory that returns
	/// <see langword="null"/> for an item makes the mapping fail with <see cref="System.InvalidOperationException"/>
	/// instead of dropping the item, so a host should only map shapes it can actually present.
	/// </remarks>
	public Func<CompletionItem, ICompletionData>? CompletionDataFactory { get; init; }

	/// <summary>
	/// The hooks the presenter passes to each default <see cref="CompletionItemAdapter"/>,
	/// or <see langword="null"/> for adapters without hooks.
	/// </summary>
	/// <remarks>
	/// The hooks apply only while <see cref="CompletionDataFactory"/> is unset; a host factory that wraps its items
	/// in the adapter passes them to the adapter's constructor itself.
	/// </remarks>
	public CompletionItemAdapterHooks? ItemAdapterHooks { get; init; }

	/// <summary>The hook that resolves the selected item's description asynchronously.</summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The hook is invoked for every selected item after the item's synchronous
	/// <see cref="ICompletionData.Description"/> was applied.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The returned content replaces the currently shown tooltip content. Returning <see langword="null"/> content
	/// hides the tooltip instead.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A returned <see cref="Nickelony.CodeKit.LanguageFeatures.Markup.MarkupContent"/> shows by its kind:
	/// Markdown through <see cref="BuildMarkdownContent"/>, any other text as plain text.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Hosts whose items only have a synchronous description do not set this hook, or return the item's current
	/// description to keep it visible.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The token is canceled when a newer tooltip update starts, when the completion popup is closed,
	/// and when the presenter is disposed. Implementations should observe it and cancel pending work.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A newer selection starts a new call after canceling the token of the earlier one, so calls overlap when the hook
	/// does not honor its token, and a host that keeps state in the hook guards it against the overlap.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Without the hook, the tooltip resolves the selected item of the default <see cref="CompletionItemAdapter"/>
	/// through the item's own resolve callback, after the same debounce, and shows the resolved documentation
	/// by its kind.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An item without a resolve callback and an item of a host's own completion data resolve nothing. A failed resolve
	/// keeps the description already shown and is logged.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Func<ICompletionData, CancellationToken, Task<object?>>? ResolveDescriptionAsync { get; init; }

	/// <summary>
	/// The hook that builds the tooltip content of a Markdown documentation, such as a rendered Markdown document.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The hook
	/// receives the Markdown text of the documentation that the default <see cref="CompletionItemAdapter"/> carries,
	/// and the text of a Markdown <see cref="Nickelony.CodeKit.LanguageFeatures.Markup.MarkupContent"/>
	/// that a host's <see cref="ResolveDescriptionAsync"/> returns for any item. A documentation of the plain-text
	/// kind never reaches it, and a host item's own <see cref="ICompletionData.Description"/> shows
	/// as it is. The tooltip shows the returned element in place of the text, and a <see langword="null"/> return,
	/// or a failure the hook throws, leaves the Markdown as plain text.
	/// </para>
	/// <para>
	/// Without the hook the tooltip shows the Markdown as plain text.
	/// The item's <see cref="ICompletionData.Description"/> returns the same text either way.
	/// </para>
	/// </remarks>
	public Func<string, TooltipContent?>? BuildMarkdownContent { get; init; }

	/// <summary>The hook that supplies the display text and detail that decide which items size the popup.</summary>
	/// <remarks>
	/// The presenter measures only the items with the longest display text,
	/// which is the length of the returned <c>Text</c> plus the length of the optional <c>Detail</c>,
	/// or <see langword="null"/> when the item has none. Without the hook, the display text of an item
	/// is its displayed content, so a host whose item template shows more than that, such as a detail beside the label,
	/// supplies the hook to keep the widest item among the measured ones. The popup width itself comes
	/// from the item template, not from these strings.
	/// </remarks>
	public Func<ICompletionData, (string Text, string? Detail)>? GetDisplayInfo { get; init; }
}
