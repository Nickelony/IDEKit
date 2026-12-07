using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>One entry of a menu or a toolbar: a command, a separator or a submenu.</summary>
/// <remarks>
/// <para>
/// The hierarchy is closed to <see cref="SurfaceCommand"/>,
/// <see cref="SurfaceSeparator"/> and <see cref="SurfaceMenu"/>, so an emitter needs no default branch.
/// </para>
/// <para>
/// Every entry says whether it shows through <see cref="IsVisible"/>, and an emitter writes a control for every entry
/// and shows or hides it from that answer, so one that appears or disappears later needs no rebuild.
/// </para>
/// </remarks>
public abstract class SurfaceEntry
{
	internal SurfaceEntry() { }

	/// <summary>Raised after <see cref="IsVisible"/> changed.</summary>
	/// <remarks>
	/// It is raised once for each refresh that changed it, on the thread that refreshed,
	/// as <see cref="SurfaceCommand.Changed"/> is. A handler that throws is contained and reported
	/// to <c>reportFault</c> of the surface, so it reaches neither the code that refreshed nor the handlers after it.
	/// </remarks>
	public event EventHandler? VisibilityChanged;

	/// <summary>Whether a menu, a toolbar or a context menu shows the entry.</summary>
	/// <remarks>
	/// <para>
	/// A command shows unless its context does not support it (<see cref="SurfaceCommand.IsSupported"/>),
	/// where a command that is only unavailable for now stays visible and dimmed. A submenu shows
	/// when one of its entries does, and a separator shows only between two visible entries that are not separators,
	/// so hiding commands never leaves a separator at the start or the end of a group or two in a row.
	/// </para>
	/// <para>
	/// The surface decides it after each refresh, together with the state of its commands, so the answer
	/// is always the result of the whole menu and not of one entry. It is <see langword="true"/> until the surface
	/// first decides it.
	/// </para>
	/// <para>
	/// <see cref="SurfaceCommand.Changed"/> of the same refresh is raised first, before the answer is decided, so read
	/// <see cref="IsVisible"/> in <see cref="VisibilityChanged"/> and not in that handler.
	/// </para>
	/// </remarks>
	public bool IsVisible { get; private set; } = true;

	// Each subscriber is contained on its own, so one that throws neither reaches the code that refreshed, after the state changed, nor hides the
	// change from the next subscriber.
	internal static void Raise(object sender, EventHandler? subscribers, Action<Exception> reportFault)
	{
		if (subscribers is null)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler)subscriber;
			_ = CallbackContainment.TryRun(() => handler(sender, EventArgs.Empty), reportFault);
		}
	}

	internal bool SetVisible(bool isVisible)
	{
		if (isVisible == IsVisible)
			return false;

		IsVisible = isVisible;

		return true;
	}

	internal void RaiseVisibilityChanged(Action<Exception> reportFault) => Raise(this, VisibilityChanged, reportFault);
}
