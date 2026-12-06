#if AVALONIA
using Avalonia;
using Avalonia.Controls.Primitives;
using PlacementTarget = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;
using System.Windows.Controls.Primitives;
using PlacementTarget = System.Windows.UIElement;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows a <see cref="ColorPicker"/> in a popup that is anchored to an element, or to a rectangle of the element
/// that the host names.
/// </summary>
/// <remarks>
/// <para>
/// The popup commits the live color of the picker when it closes without an answer, as a click outside the popup
/// or a loss of the focus of the window does, so the host reads <see cref="ColorPicker.ColorCommitted"/> for every end
/// except Escape and the Cancel button, which raise <see cref="ColorPicker.ColorCanceled"/>. The popup takes
/// the keyboard focus into the picker when it opens, and gives it back to the element that held it when it closes.
/// </para>
/// <para>
/// The popup resolves the theme through its placement target, so a theme and the keys of the host reach the picker
/// while it is open. It must be created and used on the thread of the target.
/// </para>
/// </remarks>
public sealed class ColorPickerPopup : IDisposable
{
	// The click that dismisses the popup of an anchor reaches the anchor too, and it would open the popup again at once.
	private static readonly TimeSpan s_reopenGuard = TimeSpan.FromMilliseconds(250);

	private readonly PlacementTarget _placementTarget;
	private object? _focusBeforeOpen;
	private long? _dismissedAt;

	private bool _isEnding;
	private bool _isDisposed;

	/// <summary>Creates a popup that shows a picker below an element, and keeps it closed until <see cref="Open"/>.</summary>
	/// <param name="placementTarget">The element that the popup is placed against.</param>
	/// <param name="picker">
	/// The picker that the popup shows, or <see langword="null"/> for a new one with its defaults. The picker must
	/// not be shown elsewhere: the popup becomes its parent and sets its tab navigation to cycle.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="placementTarget"/> is <see langword="null"/>.
	/// </exception>
	public ColorPickerPopup(PlacementTarget placementTarget, ColorPicker? picker = null)
	{
		ArgumentNullException.ThrowIfNull(placementTarget);

		_placementTarget = placementTarget;

		Picker = picker ?? new ColorPicker();
		Popup = ColorPickerSeam.CreatePopup(placementTarget, Picker);

		Picker.ColorCommitted += HandlePickerEnded;
		Picker.ColorCanceled += HandlePickerEnded;
		Popup.Closed += HandlePopupClosed;
	}

	/// <summary>Raised after the popup closed, whichever way it ended.</summary>
	public event EventHandler? Closed;

	/// <summary>
	/// The picker that the popup shows, which a host configures with its palettes, its intensity and its labels
	/// before it opens the popup.
	/// </summary>
	public ColorPicker Picker { get; }

	/// <summary>Whether the popup is open.</summary>
	public bool IsOpen => Popup.IsOpen;

	/// <summary>The popup, which a test reads for its placement and its content.</summary>
	internal Popup Popup { get; }

	/// <summary>The clock that measures the guard against a reopen, which a test replaces.</summary>
	internal TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Opens the popup below an area of the placement target.</summary>
	/// <param name="anchor">
	/// The area in the coordinates of the target that the popup keeps clear
	/// and sits below, or <see langword="null"/> for the whole target.
	/// </param>
	/// <exception cref="ObjectDisposedException">The popup was disposed.</exception>
	/// <remarks>
	/// The call does nothing while the popup is open, and for 250 milliseconds after the user dismissed it, with a click
	/// outside it or a loss of the focus of the window, because the click that dismissed it can reach the element that
	/// opens it and ask for it again. A call after <see cref="Close"/> or after an answer of the picker is not
	/// affected, so a host that opens the popup from its own button needs no guard of its own.
	/// </remarks>
	public void Open(Rect? anchor = null)
	{
		ObjectDisposedException.ThrowIf(_isDisposed, this);

		if (Popup.IsOpen)
			return;

		if (_dismissedAt is { } dismissedAt && TimeProvider.GetElapsedTime(dismissedAt) < s_reopenGuard)
			return;

		_isEnding = false;
		_focusBeforeOpen = ColorPickerSeam.GetFocusedElement(_placementTarget);

		Picker.IsInPopup = true;

		ColorPickerSeam.Place(Popup, anchor);
		Popup.IsOpen = true;
		ColorPickerSeam.FocusLater(Picker);
	}

	/// <summary>Commits the live color and closes the popup, the way a click outside it does.</summary>
	/// <remarks>
	/// The call does nothing while the popup is closed. A host that wants to restore the opening color calls
	/// <see cref="ColorPicker.Cancel"/> instead.
	/// </remarks>
	public void Close()
	{
		if (!Popup.IsOpen)
			return;

		End(commit: true);
	}

	/// <summary>Closes the popup and lets go of the picker, which the popup never disposes.</summary>
	/// <remarks>
	/// An open popup ends as a cancel, so <see cref="ColorPicker.ColorCanceled"/> and <see cref="Closed"/> are raised
	/// once and the picker restores the opening color. The picker can be shown again.
	/// </remarks>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		// The cancel runs while the handlers are attached, and the close is finished at once because WPF raises the event of a close later.
		if (Popup.IsOpen)
		{
			Picker.Cancel();
			HandlePopupClosed(this, EventArgs.Empty);
		}

		Picker.ColorCommitted -= HandlePickerEnded;
		Picker.ColorCanceled -= HandlePickerEnded;
		Popup.Closed -= HandlePopupClosed;

		ColorPickerSeam.ReleasePopup(Popup);
	}

	private void End(bool commit)
	{
		if (!_isEnding)
		{
			_isEnding = true;

			if (commit)
				Picker.Commit();
		}

		Popup.IsOpen = false;
	}

	private void HandlePickerEnded(object? sender, EventArgs e)
	{
		_isEnding = true;
		Popup.IsOpen = false;
	}

	private void HandlePopupClosed(object? sender, EventArgs e)
	{
		// The event of a close can come after the popup opened again, and it belongs to the close that came before.
		// A close that already ran has nothing left to do either.
		if (Popup.IsOpen || !Picker.IsInPopup)
			return;

		Picker.IsInPopup = false;

		// A popup that closes with no answer was dismissed by a click outside or a loss of the window focus, which commits.
		if (!_isEnding)
		{
			_isEnding = true;
			_dismissedAt = TimeProvider.GetTimestamp();
			Picker.Commit();
		}

		ColorPickerSeam.RestoreFocus(_focusBeforeOpen, _placementTarget);
		_focusBeforeOpen = null;

		Closed?.Invoke(this, EventArgs.Empty);
	}
}
