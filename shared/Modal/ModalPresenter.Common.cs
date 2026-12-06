#if AVALONIA
using Avalonia.Controls;
using FocusRoot = Avalonia.Input.InputElement;
using ModalOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.Modal.Avalonia;

#else
using System.Windows;
using FocusRoot = System.Windows.UIElement;
using ModalOwner = System.Windows.Window;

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
/// The content answers by completing its <see cref="ModalSession{TResult}"/> from any thread, and the modal closes on the
/// UI thread when the session ends. A window that the user closes before the content answers dismisses the session,
/// and so does the owner of an overlay when it closes.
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
/// A window is a modal dialog unless <see cref="ModalOptions.IsModal"/> is cleared. <c>ShowAsync</c> returns at once in
/// every presentation, with a task that completes when the session ends, and a WPF dialog opens from the dispatcher after
/// the call returns.
/// </description>
/// </item>
/// </list>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ModalGuide.md">modal guide</see> covers the
/// owner, the focus and the theme.
/// </remarks>
public static partial class ModalPresenter
{
	/// <summary>Shows content as a modal and returns the task of its answer.</summary>
	/// <typeparam name="TResult">The type of the answer of the session.</typeparam>
	/// <param name="owner">
	/// The window the modal belongs to, or <see langword="null"/> for the active window, and without one the main
	/// window when it is shown. An Avalonia owner may be any top level, and one that is no window shows the modal as an
	/// overlay in it.
	/// </param>
	/// <param name="content">The content to show.</param>
	/// <param name="session">
	/// The session that the content completes. A session that has ended shows nothing and returns its result.
	/// </param>
	/// <param name="caption">The title of the window and the caption of the overlay, or <see langword="null"/> for none.</param>
	/// <param name="options">How the modal shows, or <see langword="null"/> for <see cref="ModalOptions.Default"/>.</param>
	/// <returns>The result of <paramref name="session"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="content"/> or <paramref name="session"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A modal that fails to show, because its window or the <see cref="ModalOptions.Opened"/> hook throws, leaves nothing
	/// behind and does not end <paramref name="session"/>. The exception reaches the caller, and a WPF dialog that opens
	/// after the call returned faults the returned task with it. A session that is shown twice opens two surfaces, and its
	/// first answer closes both.
	/// </remarks>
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

		return session.IsEnded ? session.Completion : PresentAsync(owner, content, caption, session, options ?? ModalOptions.Default);
	}

	private static Task<TResult> ShowWindowAsync<TResult>(
		Window? owner,
		object content,
		string? caption,
		ModalSession<TResult> session,
		ModalOptions options,
		bool blocks
	)
	{
		var window = new ModalWindow(content, caption, options);
		Action<Action> post = CaptureUiThread();
		bool isClosed = false;
		bool isAborted = false;

		// The window closes when the content answers, on the thread of the window whichever thread answered, and a window
		// that the user closes first dismisses the session.
		EventHandler close = (_, _) =>
			post(() =>
			{
				if (!isClosed)
					window.Close();
			});

		// An owner that closes takes its dialogs with it even when the host would keep them, because nothing could answer them.
		EventHandler ownerClosed = (_, _) => _ = session.TryDismiss();

		void Detach()
		{
			session.Ended -= close;

			if (owner is not null)
				owner.Closed -= ownerClosed;
		}

		// The host may keep a window open that the user closes, but never one whose session ended.
		window.Closing += (_, e) =>
		{
			if (!isAborted && !session.IsEnded && options.CanClose is { } canClose && !canClose())
				e.Cancel = true;
		};

		window.Closed += (_, _) =>
		{
			isClosed = true;
			Detach();

			if (!isAborted)
				_ = session.TryDismiss();
		};

		session.Ended += close;

		if (owner is not null)
			owner.Closed += ownerClosed;

		// A window that fails to show leaves no trace and does not end the session, so the caller can handle the exception and
		// try again.
		void Abort()
		{
			isAborted = true;
			Detach();

			// A window that never became visible still holds its owner, so it closes too.
			if (!isClosed)
				window.Close();
		}

		var failure = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		try
		{
			window.ShowWindow(
				owner,
				blocks,
				reportFault: exception =>
				{
					Abort();
					_ = failure.TrySetException(exception);
				}
			);
		}
		catch
		{
			Abort();
			throw;
		}

		return window.OpensLater(blocks) ? FollowAsync(session.Completion, failure) : session.Completion;
	}

	// The dialog opens after the call returned, so a failure of the window reaches the caller through the task it holds.
	private static Task<TResult> FollowAsync<TResult>(Task<TResult> completion, TaskCompletionSource<TResult> failure)
	{
		_ = completion.ContinueWith(task => failure.TrySetResult(task.Result), TaskScheduler.Default);

		return failure.Task;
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
	/// or to the modal itself.
	/// </summary>
	/// <remarks>
	/// A modal with no default button leaves every button unfocused, because a focused button answers Enter, so
	/// the focus rests on the root of the modal and Enter clicks nothing.
	/// </remarks>
	internal static void FocusInitial(FocusRoot root, object? content)
	{
		if (content is IModalContent modal && modal.TryFocusInitial())
			return;

		_ = (ModalButtonBehavior.FindButton(root, ModalButtonRoles.Default) ?? root).Focus();
	}
}
