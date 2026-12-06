using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;

/// <summary>Groups the required and optional host hooks used by the <see cref="HoverController"/>.</summary>
/// <remarks>
/// <para>
/// The hooks carry the host's decisions only. The controller reads the document
/// offset under the pointer from its <see cref="IHoverPointerSource"/>, and it asks the provider for the content.
/// A controller without a provider shows the diagnostic that <see cref="BuildDecision"/> supplies and nothing else.
/// </para>
/// <para>
/// Display is a single decision, so the controller exposes
/// one display callback instead of separate diagnostic, hover, and combined callbacks: it calls <see cref="ShowHover"/>
/// with the hover content, the diagnostic, both, or neither, and the host renders or hides in one place.
/// </para>
/// </remarks>
public sealed class HoverControllerHooks
{
	/// <summary>
	/// The optional hook that builds the hover evaluation for a hovered offset, or <see langword="null"/> to request
	/// hover at the hovered offset and show the content.
	/// </summary>
	/// <remarks>
	/// It is invoked once per hover evaluation, plus once more when a completed result is about to be accepted
	/// and the pointer maps to a hovered offset different from the evaluated one, so it should be cheap
	/// or cache its result. The second call also decides whether the pointer still targets the request offset of the evaluation,
	/// unless <see cref="ResolveRequestOffset"/> is supplied. A host supplies it to show a diagnostic, or to decline a hover while another popup is open.
	/// </remarks>
	public Func<int, HoverDecision>? BuildDecision { get; init; }

	/// <summary>
	/// The hook that builds the provider request for a request offset; it returns <see langword="null"/> to veto
	/// the request.
	/// </summary>
	/// <remarks>
	/// The hook is required when the controller has a provider, and a controller
	/// without one never calls it. The offset is <see cref="HoverDecision.RequestOffset"/> of the evaluation state,
	/// and the host supplies the document URI and text the request carries. A <see langword="null"/> request
	/// concludes the evaluation like a state that declines the request: pending work is superseded
	/// and the diagnostic fallback is shown when the state allows it. The hook runs once per request
	/// on the controller's dispatcher thread. A hook that captures a document URI serves that one document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </remarks>
	public Func<int, HoverRequest?>? BuildRequest { get; init; }

	/// <summary>
	/// The optional hook that resolves the request offset for a hovered offset, where returning <see langword="null"/>
	/// vetoes the completed result even when the hovered offset itself did not change.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The request always uses the offset carried by <see cref="BuildDecision"/>'s returned state. Without the hook, the
	/// controller matches a completed result to the pointer by building that state again for the hovered offset the pointer maps
	/// to: the result is accepted when the new state still asks for hover at the same request offset, so a host whose
	/// <see cref="BuildDecision"/> gates or remaps the hover target (for example to only resolve complete words) needs no hook.
	/// </para>
	/// <para>
	/// The hook is only an override for a cheaper mapping: a host supplies it to answer the request offset of a hovered offset
	/// without building the state again. When it is supplied, it must agree with <see cref="BuildDecision"/>'s state, and its
	/// answer replaces that state in the acceptance check.
	/// </para>
	/// </remarks>
	public Func<int, int?>? ResolveRequestOffset { get; init; }

	/// <summary>The hook that shows or hides the host's hover popup for a hover evaluation.</summary>
	/// <remarks>
	/// <para>
	/// The controller reports the admitted display decision of each concluded hover evaluation through this callback: hover
	/// content, a diagnostic, or both. Displaying and hiding share one callback, so the newest evaluation always wins.
	/// </para>
	/// <para>
	/// When the evaluation has nothing to show, both content arguments are <see langword="null"/>, so the host hides its popup
	/// instead of leaving stale content visible. That happens when the pointer left the hover target, when the request state
	/// disallows the content, or when a failed request resolved no fallback.
	/// </para>
	/// <para>
	/// Evaluations the controller discards do not invoke the callback, and they end without a display decision:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A result or a failure fallback that a newer evaluation, a cancellation, or an invalidation superseded.
	/// </description>
	/// </item>
	/// <item>
	/// <description>A result or a failure fallback rejected by the pointer or context-version check.</description>
	/// </item>
	/// <item><description>An evaluation that concludes after disposal.</description></item>
	/// <item><description>A failure raised before a hovered offset was resolved.</description></item>
	/// </list>
	/// </para>
	/// <para>
	/// The third argument is the document offset the evaluation targets, where a popup anchors when its content carries no range:
	/// the request offset when the evaluation asked the provider, otherwise the hovered offset, and <see langword="null"/> when the
	/// evaluation found no hover target. The <c>Show</c> member of a binding's <c>HoverPresenter</c> matches the callback, so a host
	/// passes it as the hook.
	/// </para>
	/// <para>
	/// A host that also hides its popup on pointer-leave events must keep that hide path idempotent, because an evaluation with
	/// nothing to show calls the callback with both content arguments <see langword="null"/>. The callback should not throw; a
	/// failure escaping it is contained and logged.
	/// </para>
	/// </remarks>
	public required Action<HoverInformation?, Diagnostic?, int?> ShowHover { get; init; }

	/// <summary>Gets the host context version that guards asynchronous hover work.</summary>
	/// <remarks>
	/// The controller captures the version before a request starts and discards the completed result when the version
	/// changed while the request was in flight. The function must be cheap to call and return a value that changes
	/// when pending work admitted for an earlier host state must be abandoned, for example a document session or load
	/// counter.
	/// </remarks>
	public Func<int>? GetContextVersion { get; init; }

	/// <summary>
	/// Returns a copy of these hooks whose <see cref="GetContextVersion"/>
	/// is <paramref name="contextVersionProvider"/>.
	/// </summary>
	/// <param name="contextVersionProvider">
	/// The provider of the context version that guards asynchronous hover work.
	/// </param>
	/// <returns>A new hook group; this one is unchanged.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="contextVersionProvider"/> is <see langword="null"/>.
	/// </exception>
	public HoverControllerHooks WithContextVersionProvider(Func<int> contextVersionProvider)
	{
		ArgumentNullException.ThrowIfNull(contextVersionProvider);

		return new HoverControllerHooks
		{
			BuildDecision = BuildDecision,
			BuildRequest = BuildRequest,
			ResolveRequestOffset = ResolveRequestOffset,
			ShowHover = ShowHover,
			GetContextVersion = contextVersionProvider,
		};
	}
}
