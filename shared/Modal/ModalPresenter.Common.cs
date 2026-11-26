#if AVALONIA
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using ModalOwner = Avalonia.Controls.TopLevel;
using VisualRoot = Avalonia.Visual;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Runtime.CompilerServices;
using System.Windows;
using ModalOwner = System.Windows.Window;
using VisualRoot = System.Windows.DependencyObject;

namespace Nickelony.Toolkit.Modal.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows any content as a modal, in a window of its own or as an overlay in the window of its owner, and answers
/// through the session that the content completes.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The content is any object. A control is shown as it is, and another object takes the look that a data template of the
/// host gives it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The content answers by completing its <see cref="ModalSession{TResult}"/>, and the modal closes when the session
/// ends. A window that the user closes before the content answers dismisses the session.
/// </description>
/// </item>
/// <item>
/// <description>
/// Enter and Escape answer by the <see cref="ModalButtonRoles"/> that the buttons of the content carry, set through
/// <see cref="ModalButtonBehavior"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A window is a modal dialog unless <see cref="ModalOptions.IsModal"/> is cleared, and a WPF window that is modal blocks
/// the caller until it closes, so the task is complete when the call returns. An overlay returns at once with a task
/// that completes when the session ends.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ModalGuide.md">modal guide</see> covers the
/// owner, the focus and the theme.
/// </remarks>
public static partial class ModalPresenter
{
	private static readonly ConditionalWeakTable<object, OverlayScope> s_scopes = [];

	/// <summary>Shows content as a modal and returns the task of its answer.</summary>
	/// <typeparam name="TResult">The type of the answer of the session.</typeparam>
	/// <param name="owner">
	/// The window the modal belongs to, or <see langword="null"/> for the active window, and without one the main window.
	/// An Avalonia owner may be any top level, and one that is no window shows the modal as an overlay in it.
	/// </param>
	/// <param name="content">The content to show.</param>
	/// <param name="session">
	/// The session that the content completes. A session that has ended shows nothing and returns its result.
	/// </param>
	/// <param name="caption">The title of the window and the caption of the overlay, or <see langword="null"/> for none.</param>
	/// <param name="options">How the modal shows, or <see langword="null"/> for <see cref="ModalOptions.Default"/>.</param>
	/// <returns>The result of <paramref name="session"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="session"/> is <see langword="null"/>.</exception>
	public static Task<TResult> ShowAsync<TResult>(
		ModalOwner? owner,
		object content,
		ModalSession<TResult> session,
		string? caption = null,
		ModalOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(content);
		ArgumentNullException.ThrowIfNull(session);

		if (!session.IsEnded)
			Show(owner, content, caption, session, options ?? ModalOptions.Default);

		return session.Result;
	}

	/// <summary>
	/// Picks the active window, or else the main window when it is shown, because a window that is not shown
	/// cannot own a dialog.
	/// </summary>
	internal static Window? ChooseOwner(IEnumerable<Window> windows, Window? mainWindow)
	{
		Window? active = windows.FirstOrDefault(window => window.IsActive);
		return active ?? (mainWindow is not null && IsShown(mainWindow) ? mainWindow : null);
	}

	/// <summary>
	/// Moves the keyboard focus to where the content starts it, or else to the first button with the default role,
	/// or to the first control below the root that takes the focus.
	/// </summary>
	internal static void FocusInitial(VisualRoot root, object? content)
	{
		if (content is IModalContent modal && modal.TryFocusInitial())
			return;

		(ModalButtonBehavior.FindButton(root, ModalButtonRoles.Default) ?? FindFocusable(root))?.Focus();
	}

	/// <summary>Counts the overlays of one owner, so the content behind them comes back only when the last one closes.</summary>
	private static OverlayScope ScopeOf(object behind) => s_scopes.GetValue(behind, static _ => new OverlayScope());

	// The first overlay disables the content of the owner unless the host had disabled it, and the last overlay gives the content back.
	private sealed class OverlayScope
	{
		internal int Count { get; set; }

		internal bool DisabledBehind { get; set; }
	}
}
