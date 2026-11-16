using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;

/// <summary>Describes the host hover evaluation input and diagnostic-display state for a hovered offset.</summary>
/// <remarks>
/// A host builds this from the hovered offset and its diagnostic information. A completed request combines hover
/// content with the diagnostic and is gated by <see cref="CanShowHoverContent"/>; a request that was not made or failed
/// shows the diagnostic alone, gated by <see cref="CanShowDiagnosticFallback"/>.
/// </remarks>
public readonly record struct HoverDecision
{
	/// <summary>Whether the host requests hover content for <see cref="RequestOffset"/>.</summary>
	public bool ShouldRequestHover { get; init; }

	/// <summary>
	/// The zero-based UTF-16 offset for which hover is requested; meaningful when <see cref="ShouldRequestHover"/>
	/// is <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// When <see cref="ShouldRequestHover"/> is set, the offset must address a position within the document snapshot,
	/// because the hover request path validates it.
	/// </remarks>
	public int RequestOffset { get; init; }

	/// <summary>Whether the content of a completed hover request may be shown.</summary>
	public bool CanShowHoverContent { get; init; }

	/// <summary>
	/// Whether diagnostic information may be shown when a hover request is not made or fails;
	/// successful requests use <see cref="CanShowHoverContent"/>.
	/// </summary>
	public bool CanShowDiagnosticFallback { get; init; }

	/// <summary>The diagnostic information at the hovered offset, when available.</summary>
	public Diagnostic? Diagnostic { get; init; }

	/// <summary>
	/// Builds the decision that asks the provider for hover at <paramref name="offset"/> and falls
	/// back to <paramref name="diagnostic"/>.
	/// </summary>
	/// <param name="offset">The zero-based UTF-16 offset to request hover for, within the document snapshot.</param>
	/// <param name="diagnostic">
	/// The diagnostic at the hovered offset, or <see langword="null"/> when there is none.
	/// </param>
	/// <returns>
	/// The decision that requests hover at <paramref name="offset"/> and carries <paramref name="diagnostic"/>
	/// as the fallback.
	/// </returns>
	public static HoverDecision ForOffset(int offset, Diagnostic? diagnostic = null)
	{
		return new HoverDecision
		{
			ShouldRequestHover = true,
			RequestOffset = offset,
			CanShowHoverContent = true,
			CanShowDiagnosticFallback = true,
			Diagnostic = diagnostic,
		};
	}
}
