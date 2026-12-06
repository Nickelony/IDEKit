using System.ComponentModel;
using System.Windows;

namespace Nickelony.Toolkit.Windowing.Wpf;

/// <summary>Attaches a <see cref="WindowCloseGate"/> to a WPF <see cref="Window"/>.</summary>
public static class WindowCloseGateExtensions
{
	/// <summary>
	/// Makes the window close only after an asynchronous question and an asynchronous stop, by canceling its first close
	/// and closing it again once they ran.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <param name="confirmAsync">
	/// Asks whether the window may close; <see langword="false"/> keeps it open. Runs on the UI thread, and the gate never
	/// runs two questions at once.
	/// </param>
	/// <param name="stopAsync">
	/// Stops what the window hosts once the question was agreed, or <see langword="null"/> for nothing. Runs on the UI
	/// thread.
	/// </param>
	/// <param name="isDirty">
	/// Answers whether the window has unsaved changes, so that the end of the Windows session skips the question
	/// when it has none; <see langword="null"/> counts as <see langword="true"/>. Runs on the UI thread. A hook that throws
	/// counts as dirty, and the fault goes to <paramref name="reportFault"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives a failure of the question, the stop, the dirty check, or the post or the run of the final close, or
	/// <see langword="null"/> to ignore it. Runs on the UI thread.
	/// </param>
	/// <returns>The gate, for a host that closes the window itself through <see cref="WindowCloseGate.Finish"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="window"/> or <paramref name="confirmAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The gate listens to <see cref="Window.Closing"/> and to <see cref="Application.SessionEnding"/>, and
	/// posts the final close to the dispatcher of the window. WPF closes its windows at the end of the session whether or
	/// not a close is canceled, so the gate cancels the end of the session instead while it asks, and the user starts the
	/// end of the session again once the window closed. A <see cref="Window.Closing"/> that an earlier handler canceled, and
	/// a session end that an earlier handler canceled, are left alone: the gate asks nothing for them.
	/// <para>
	/// The end of the session is watched only when a WPF <see cref="Application"/> exists when the gate is attached; a window
	/// hosted without one (for example in a WinForms application) gets no session-end handling from the gate.
	/// </para>
	/// </remarks>
	public static WindowCloseGate AttachCloseGate(
		this Window window,
		Func<Task<bool>> confirmAsync,
		Func<Task>? stopAsync = null,
		Func<bool>? isDirty = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(confirmAsync);

		var gate = new WindowCloseGate(
			new WindowCloseGateHooks
			{
				ConfirmAsync = confirmAsync,
				StopAsync = stopAsync,
				IsDirty = isDirty,
				ReportFault = reportFault,
				Post = action => window.Dispatcher.BeginInvoke(action),
				Close = window.Close,
			}
		);

		window.Closing += (_, e) =>
		{
			if (e.Cancel)
				return;

			if (gate.Intercept(WindowCloseReason.Normal))
				e.Cancel = true;
		};

		if (Application.Current is { } application)
		{
			void HandleSessionEnding(object sender, SessionEndingCancelEventArgs e) => DecideSessionEnd(gate, e);

			// The application outlives the window, so the window leaves the event once it is closed.
			application.SessionEnding += HandleSessionEnding;
			window.Closed += (_, _) => application.SessionEnding -= HandleSessionEnding;
		}

		return gate;
	}

	// WPF closes its windows at the end of the session without honoring a canceled close, so the gate decides on the end of the session
	// itself: with nothing unsaved the session ends and the window closes, and otherwise the end of the session is canceled while the
	// question runs.
	internal static void DecideSessionEnd(WindowCloseGate gate, CancelEventArgs e)
	{
		if (e.Cancel)
			return;

		if (gate.Intercept(WindowCloseReason.SessionEnding))
			e.Cancel = true;
	}
}
