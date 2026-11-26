#if AVALONIA
using System.Runtime.CompilerServices;
using Behind = Avalonia.Input.InputElement;
using ModalOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Runtime.CompilerServices;
using Behind = System.Windows.UIElement;
using ModalOwner = System.Windows.Window;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>
/// The overlays that one owner shows, from the first to the top one: only the top overlay takes input, and the content
/// of the owner comes back when the last one closes.
/// </summary>
/// <remarks>
/// <para>
/// The overlay swallows the pointer and the keys, but automation reaches the content behind it, so each overlay disables
/// what it covers: the content of the owner for the first, and the overlay below for the others. A change of the current
/// value leaves the binding or style of the host in place, and a host that had the content disabled keeps it disabled.
/// </para>
/// <para>
/// Each overlay remembers the element that had the focus when it opened, and gives the focus back when it closes. An
/// overlay that closes below the top hands what it remembered to the overlay above it, so the focus still ends where the
/// user had it before the first modal.
/// </para>
/// </remarks>
internal sealed class OverlayScope
{
	private static readonly ConditionalWeakTable<ModalOwner, OverlayScope> s_scopes = [];

	private readonly List<Entry> _overlays = [];

	private Behind? _behind;
	private bool _disabledBehind;

	/// <summary>Returns the overlays of the owner, which are none until one opens.</summary>
	internal static OverlayScope Of(ModalOwner owner) => s_scopes.GetValue(owner, static _ => new OverlayScope());

	/// <summary>Puts an overlay on top of the others, takes the input from what it covers, and notes where the focus was.</summary>
	/// <param name="owner">The window or top level that shows the overlay.</param>
	/// <param name="behind">The content of the owner, which the first overlay covers, or <see langword="null"/> for none.</param>
	/// <param name="overlay">The overlay that opens.</param>
	/// <returns>The entry that <see cref="Leave"/> takes when the overlay closes.</returns>
	internal Entry Enter(ModalOwner owner, Behind? behind, ModalOverlay overlay)
	{
		var entry = new Entry(overlay, ModalPresenter.CaptureFocus(owner));

		if (_overlays.Count > 0)
		{
			_overlays[^1].Overlay.SetCurrentValue(Behind.IsEnabledProperty, false);
		}
		else if (behind is { IsEnabled: true })
		{
			behind.SetCurrentValue(Behind.IsEnabledProperty, false);

			_behind = behind;
			_disabledBehind = true;
		}

		_overlays.Add(entry);

		return entry;
	}

	/// <summary>
	/// Takes an overlay out, and when it was the top one, gives the input to what it covered and the focus to the element
	/// that had it before.
	/// </summary>
	/// <param name="owner">The window or top level that showed the overlay.</param>
	/// <param name="entry">The entry that <see cref="Enter"/> returned.</param>
	internal void Leave(ModalOwner owner, Entry entry)
	{
		int index = _overlays.IndexOf(entry);

		if (index < 0)
			return;

		_overlays.RemoveAt(index);

		// The overlay above one that closes out of order opened over it, so the element it remembers is gone with it.
		if (index < _overlays.Count)
		{
			_overlays[index].Restore = entry.Restore;
			return;
		}

		if (_overlays.Count > 0)
		{
			ModalOverlay top = _overlays[^1].Overlay;

			top.SetCurrentValue(Behind.IsEnabledProperty, true);

			if (!ModalPresenter.TryRestoreFocus(top, entry.Restore))
				top.FocusContent();

			return;
		}

		Behind? behind = _behind;

		if (_disabledBehind)
			behind?.SetCurrentValue(Behind.IsEnabledProperty, true);

		_behind = null;
		_disabledBehind = false;

		if (entry.Restore is not null && !ModalPresenter.TryRestoreFocus(owner, entry.Restore))
			ModalPresenter.FocusBehind(owner, behind);
	}

	/// <summary>An overlay of the owner, with the element that had the focus before it opened.</summary>
	internal sealed class Entry(ModalOverlay overlay, object? restore)
	{
		internal ModalOverlay Overlay { get; } = overlay;

		internal object? Restore { get; set; } = restore;
	}
}
