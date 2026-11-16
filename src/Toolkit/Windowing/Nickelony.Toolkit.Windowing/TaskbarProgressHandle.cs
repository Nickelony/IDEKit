namespace Nickelony.Toolkit.Windowing;

/// <summary>The progress that the taskbar button of a window shows, which stays until the handle is disposed.</summary>
/// <remarks>
/// <para>
/// Windows shows the progress on the taskbar button of the window. macOS and the desktops of Linux
/// show nothing yet, so <see cref="IsShown"/> is <see langword="false"/> there, and so for a handle of an unknown kind
/// and for a window whose taskbar the shell does not offer.
/// </para>
/// <para>
/// Create the handle after the window is shown, because the shell ignores a call made before the taskbar button exists,
/// and use it on the thread of the user interface, because the taskbar list of the shell is a single-threaded object.
/// Disposing the handle clears the progress.
/// </para>
/// </remarks>
public sealed class TaskbarProgressHandle : IDisposable
{
	private readonly Action<TaskbarProgressState, double>? _show;

	private int _isDisposed;

	private TaskbarProgressHandle(Action<TaskbarProgressState, double>? show) => _show = show;

	/// <summary>
	/// Whether the desktop shows the progress of this handle, which is <see langword="false"/>
	/// where there is nothing to show it on.
	/// </summary>
	public bool IsShown => _show is not null && Volatile.Read(ref _isDisposed) == 0;

	/// <summary>Creates the progress of the taskbar button of a window, which starts with no progress.</summary>
	/// <param name="window">The native handle of the window.</param>
	/// <returns>The handle, which the caller disposes when the window stops showing the progress.</returns>
	public static TaskbarProgressHandle Create(NativeWindow window) => Create(window, TaskbarProgressPrimitives.Default);

	internal static TaskbarProgressHandle Create(NativeWindow window, TaskbarProgressPrimitives primitives)
	{
		Func<nint, Action<TaskbarProgressState, double>?>? create = window.Kind switch
		{
			NativeWindowKind.Win32 => primitives.Win32,
			_ => null,
		};

		return new TaskbarProgressHandle(create?.Invoke(window.Handle));
	}

	/// <summary>Sets what the taskbar button shows.</summary>
	/// <param name="state">What the button shows.</param>
	/// <param name="fraction">
	/// The fraction done, clamped to the range from 0 to 1, for the states
	/// that show one; <see cref="TaskbarProgressState.None"/> and <see cref="TaskbarProgressState.Indeterminate"/>
	/// ignore it. A value that is not a number counts as 0.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="state"/> is not a member of <see cref="TaskbarProgressState"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The handle is disposed.</exception>
	public void Set(TaskbarProgressState state, double fraction = 0)
	{
		if (!Enum.IsDefined(state))
			throw new ArgumentOutOfRangeException(nameof(state), state, "The state is not a member of TaskbarProgressState.");

		ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) != 0, this);

		_show?.Invoke(state, double.IsNaN(fraction) ? 0 : Math.Clamp(fraction, 0, 1));
	}

	/// <summary>Clears the progress; calling it again does nothing.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _isDisposed, 1) == 0)
			_show?.Invoke(TaskbarProgressState.None, 0);
	}
}
