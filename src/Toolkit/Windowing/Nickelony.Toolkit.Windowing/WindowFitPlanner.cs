namespace Nickelony.Toolkit.Windowing;

/// <summary>
/// Fits the bounds a window wants to the screens that exist now, so a window saved on a screen that is gone opens
/// where the user can reach it.
/// </summary>
/// <remarks>
/// <para>
/// The planner picks the screen that the wanted bounds overlap most, or the screen
/// under the point they start at, or the primary screen when they lie on none. It shrinks the window to the working
/// area of that screen, never below the minimum size, and moves it onto the area. A window larger than the area starts
/// at the top-left corner of the area, so its title bar can be reached.
/// </para>
/// <para>
/// With <see cref="WindowFitRequest.CenterOver"/> the planner centers the window over those bounds and then moves
/// it onto the working area of the screen that they overlap most. All values are pixels of the virtual desktop,
/// so the caller converts the units of its toolkit first.
/// </para>
/// </remarks>
public static class WindowFitPlanner
{
	/// <summary>Plans where a window opens.</summary>
	/// <param name="request">The wanted bounds, the screens and the optional bounds to center over.</param>
	/// <returns>The bounds to apply, and the index of the screen they are on.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its screens are <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">The request lists no screen.</exception>
	public static WindowFitPlan Plan(WindowFitRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(request.Screens);

		if (request.Screens.Count == 0)
			throw new ArgumentException("A window fits to at least one screen.", nameof(request));

		WindowBounds wanted = request.Bounds;
		int screenIndex = SelectScreen(request.Screens, request.CenterOver ?? wanted);
		WindowBounds area = request.Screens[screenIndex].WorkingArea;

		int width = Math.Max(Math.Max(request.MinimumWidth, 0), Math.Min(Math.Max(wanted.Width, 0), area.Width));
		int height = Math.Max(Math.Max(request.MinimumHeight, 0), Math.Min(Math.Max(wanted.Height, 0), area.Height));

		(int x, int y) = request.CenterOver is { } over
			? (over.X + ((over.Width - width) / 2), over.Y + ((over.Height - height) / 2))
			: (wanted.X, wanted.Y);

		var bounds = new WindowBounds(
			X: Math.Clamp(x, area.X, Math.Max(area.X, area.Right - width)),
			Y: Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - height)),
			width,
			height
		);

		return new WindowFitPlan(bounds, screenIndex, WasAdjusted: bounds != wanted);
	}

	// The screen the bounds overlap most; the screen under their top-left corner when they are empty; otherwise the primary screen, or the
	// first one where none is marked.
	private static int SelectScreen(IReadOnlyList<ScreenDescriptor> screens, WindowBounds bounds)
	{
		int best = -1;
		long bestOverlap = 0;

		for (int index = 0; index < screens.Count; index++)
		{
			long overlap = Overlap(screens[index].WorkingArea, bounds);

			if (overlap > bestOverlap)
			{
				best = index;
				bestOverlap = overlap;
			}
		}

		if (best >= 0)
			return best;

		for (int index = 0; index < screens.Count; index++)
		{
			WindowBounds area = screens[index].WorkingArea;

			if (bounds.X >= area.X && bounds.X < area.Right && bounds.Y >= area.Y && bounds.Y < area.Bottom)
				return index;
		}

		for (int index = 0; index < screens.Count; index++)
		{
			if (screens[index].IsPrimary)
				return index;
		}

		return 0;
	}

	private static long Overlap(WindowBounds area, WindowBounds bounds)
	{
		long width = Math.Min(area.Right, bounds.Right) - (long)Math.Max(area.X, bounds.X);
		long height = Math.Min(area.Bottom, bounds.Bottom) - (long)Math.Max(area.Y, bounds.Y);

		return width > 0 && height > 0 ? width * height : 0;
	}
}
