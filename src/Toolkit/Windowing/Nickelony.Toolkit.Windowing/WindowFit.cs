namespace Nickelony.Toolkit.Windowing;

/// <summary>What <see cref="WindowFitPlanner"/> fits: the bounds a window wants and the screens it may use.</summary>
public sealed record WindowFitRequest
{
	/// <summary>The bounds the window wants, such as the bounds that the host saved when the window closed.</summary>
	public required WindowBounds Bounds { get; init; }

	/// <summary>The screens that exist now; at least one.</summary>
	public required IReadOnlyList<ScreenDescriptor> Screens { get; init; }

	/// <summary>
	/// The least width of the window in pixels of the virtual desktop, which the fit keeps even when the screen is narrower; the default is 0.
	/// </summary>
	public int MinWidth { get; init; }

	/// <summary>
	/// The least height of the window in pixels of the virtual desktop, which the fit keeps even when the screen is shorter; the default is 0.
	/// </summary>
	public int MinHeight { get; init; }

	/// <summary>
	/// The bounds of the window to center over, such as the owner of a dialog, or <see langword="null"/> to keep
	/// the position of <see cref="Bounds"/>.
	/// </summary>
	public WindowBounds? CenterOver { get; init; }
}

/// <summary>
/// Where a window opens: the bounds to apply, the screen they are on, and whether the fit changed
/// what the window wanted.
/// </summary>
/// <param name="Bounds">
/// The bounds to apply; the window frame lies on the working area of the screen, or starts at its top-left corner.
/// </param>
/// <param name="ScreenIndex">
/// The index in <see cref="WindowFitRequest.Screens"/> of the screen that the bounds are on.
/// </param>
/// <param name="WasAdjusted">Whether <paramref name="Bounds"/> differ from the bounds the request wanted.</param>
public sealed record WindowFitPlan(WindowBounds Bounds, int ScreenIndex, bool WasAdjusted);
