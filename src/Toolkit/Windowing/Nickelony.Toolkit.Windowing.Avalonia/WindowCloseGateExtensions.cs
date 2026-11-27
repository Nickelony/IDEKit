using Avalonia.Controls;
using Avalonia.Threading;
using AvaloniaCloseReason = Avalonia.Controls.WindowCloseReason;

namespace Nickelony.Toolkit.Windowing.Avalonia;

/// <summary>Attaches a <see cref="WindowCloseGate"/> to an Avalonia <see cref="Window"/>.</summary>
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
	/// Tells whether closing would lose work, so that the end of the operating system session skips the question when nothing
	/// is unsaved; <see langword="null"/> counts as <see langword="true"/>.
	/// </param>
	/// <param name="reportFault">Receives a failure of the question or of the stop, or <see langword="null"/> to ignore it.</param>
	/// <returns>The gate, for a host that closes the window itself through <see cref="WindowCloseGate.Finish"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="window"/> or <paramref name="confirmAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The gate listens to <see cref="Window.Closing"/>, whose <see cref="WindowClosingEventArgs.CloseReason"/> tells a
	/// shutdown of the operating system from a close of the user, and posts the final close to the UI thread.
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
				Post = action => Dispatcher.UIThread.Post(action),
				Close = window.Close,
			}
		);

		window.Closing += (_, e) =>
		{
			WindowCloseReason reason = e.CloseReason is AvaloniaCloseReason.OSShutdown ? WindowCloseReason.SessionEnding : WindowCloseReason.Normal;

			if (!gate.Intercept(reason))
				e.Cancel = true;
		};

		return gate;
	}
}
