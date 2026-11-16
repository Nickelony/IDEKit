namespace Nickelony.Toolkit.Windowing;

/// <summary>A screen as the desktop has it now.</summary>
/// <param name="WorkingArea">
/// The part of the screen that a window may use, which leaves out the taskbar and the menu bar.
/// </param>
/// <param name="IsPrimary">
/// Whether the screen is the primary one, which a window falls back to when its saved screen is gone.
/// </param>
public sealed record ScreenDescriptor(WindowBounds WorkingArea, bool IsPrimary = false);
