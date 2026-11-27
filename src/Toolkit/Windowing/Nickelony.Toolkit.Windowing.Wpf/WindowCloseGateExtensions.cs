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
	/// <param name="confirmAsync">Asks whether the window may close; <see langword="false"/> keeps it open.</param>
	/// <param name="stopAsync">Stops what the window hosts once the question was agreed, or <see langword="null"/> for nothing.</param>
	/// <param name="hasUnsavedWork">
	/// Tells whether closing would lose work, so that the end of the Windows session skips the question when nothing is
	/// unsaved; <see langword="null"/> counts as <see langword="true"/>.
	/// </param>
	/// <param name="reportFault">Receives a failure of the question or of the stop, or <see langword="null"/> to ignore it.</param>
	/// <returns>The gate, for a host that closes the window itself through <see cref="WindowCloseGate.Finish"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="window"/> or <paramref name="confirmAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The gate listens to <see cref="Window.Closing"/> and to <see cref="Application.SessionEnding"/>, and
	/// posts the final close to the dispatcher of the window. WPF closes its windows at the end of the session whether or
	/// not a close is canceled, so the gate cancels the end of the session instead while it asks, and the user starts the
	/// end of the session again once the window closed.
	/// </remarks>
	public static WindowCloseGate AttachCloseGate(
		this Window window,
		Func<Task<bool>> confirmAsync,
		Func<Task>? stopAsync = null,
		Func<bool>? hasUnsavedWork = null,
		Action<Exception>? reportFault = null
	)
	{
		ArgumentNullException.ThrowIfNull(window);
		ArgumentNullException.ThrowIfNull(confirmAsync);

		var gate = new WindowCloseGate(
			new WindowCloseGateOptions
			{
				ConfirmAsync = confirmAsync,
				StopAsync = stopAsync,
				HasUnsavedWork = hasUnsavedWork,
				ReportFault = reportFault,
				Post = action => window.Dispatcher.BeginInvoke(action),
				Close = window.Close,
			}
		);

		window.Closing += (_, e) =>
		{
			if (!gate.Intercept(WindowCloseReason.Normal))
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

		if (!gate.Intercept(WindowCloseReason.SessionEnding))
			e.Cancel = true;
	}
}
