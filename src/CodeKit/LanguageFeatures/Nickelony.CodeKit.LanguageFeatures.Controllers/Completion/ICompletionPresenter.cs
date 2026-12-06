namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>
/// Shows the directives of a <see cref="CompletionController"/> in an editor's completion popup and reports
/// what the popup shows.
/// </summary>
/// <remarks>
/// <para>
/// A binding implements the contract
/// over its completion popup, and a host with another editor implements it over its own popup. The controller calls
/// <see cref="ApplyDirective"/> and <see cref="Dismiss"/> on its dispatcher's thread, and it reads the state members
/// when it publishes <see cref="CompletionController.CurrentPresentation"/>, so the presenter keeps them current
/// when its popup or tooltip changes.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The presenter owns the popup lifecycle, its sizing and its tooltip. The caller owns the presenter:
/// the controller never disposes it, so the caller dismisses and disposes it after the controller.
/// </description>
/// </item>
/// <item>
/// <description>
/// A popup that closes by itself, because the user pressed Escape, committed an item, moved the focus or scrolled
/// the line away, calls <see cref="CompletionController.InvalidateRequests"/>, so neither a scheduled request
/// nor the answer of one in flight reopens a popup that is gone.
/// </description>
/// </item>
/// <item>
/// <description>
/// A close that the presenter performs while it applies a directive, such as the replacement of a popup
/// by a newer answer, does not call it, because that directive is the newest state of the session. For the same reason,
/// that close does not cancel a request that newer typing scheduled; only a close by the user or the host does.
/// </description>
/// </item>
/// <item>
/// <description>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </description>
/// </item>
/// </list>
/// </remarks>
public interface ICompletionPresenter
{
	/// <summary>Whether a completion list is shown and tracked.</summary>
	bool IsListVisible { get; }

	/// <summary>Whether the completion tooltip is visible.</summary>
	bool IsTooltipVisible { get; }

	/// <summary>The content of the completion tooltip, or <see langword="null"/> when it shows nothing.</summary>
	CompletionTooltipContent? TooltipContent { get; }

	/// <summary>
	/// Shows a directive that the controller accepted: a requested close is performed first, and a directive with items
	/// opens or refreshes the list.
	/// </summary>
	/// <param name="directive">The directive to show.</param>
	/// <returns>
	/// <see langword="true"/> when a list was opened or refreshed; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The controller calls it for the directive of the newest request after it moved the directive
	/// onto the word at the caret, and it does not call it for a directive that a newer request, a cancellation,
	/// an invalidation or a host context change made stale. A failure the presenter throws is contained and logged
	/// by the controller's request pipeline.
	/// </remarks>
	bool ApplyDirective(CompletionSessionDirective directive);

	/// <summary>Closes the list and hides the tooltip, whether or not a list is shown.</summary>
	/// <remarks>
	/// The controller calls it once, when the editor replaces its document, so the presenter
	/// leaves no list of the earlier document behind. The call does nothing visible when nothing is shown.
	/// The controller closes a list that an empty answer leaves behind with <see cref="ApplyDirective"/>
	/// and <see cref="CompletionSessionDirective.Close"/>.
	/// </remarks>
	void Dismiss();
}
