namespace Nickelony.Toolkit.Windowing;

/// <summary>
/// Lets a window close only after an asynchronous question and an asynchronous stop: the first close is canceled, the
/// question is awaited without a nested message pump, and when it was agreed the window closes again.
/// </summary>
/// <remarks>
/// <para>
/// A window calls <see cref="Intercept"/> from its closing handler and cancels the close when it answers
/// <see langword="false"/>. The WPF and Avalonia adapters do that for a host.
/// </para>
/// <para>
/// A stop that the application starts itself, such as a restart, calls <see cref="ConfirmAsync"/>, <see cref="StopAsync"/>
/// and then <see cref="Finish"/>, which closes the window without asking again. The gate is not thread safe: call it from
/// the UI thread.
/// </para>
/// </remarks>
public sealed class WindowCloseGate
{
	private readonly WindowCloseGateOptions _options;

	private bool _isBusy;
	private bool _isStopped;

	/// <summary>Creates a gate over the question, the stop and the close of a window.</summary>
	/// <param name="options">What the gate asks, stops and runs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public WindowCloseGate(WindowCloseGateOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
	}

	/// <summary>Whether the stop ran, so the window closes without asking again.</summary>
	public bool IsStopped => _isStopped;

	/// <summary>
	/// Whether a close is under way: its question is open, or it was agreed and the stop ran. A close that the user
	/// refused is over, so this is <see langword="false"/> again.
	/// </summary>
	/// <remarks>
	/// Work that finishes while this is <see langword="true"/> must not start anything that the stop would have to undo.
	/// </remarks>
	public bool IsClosing => _isBusy || _isStopped;

	/// <summary>Decides what a close of the window does; call it from the closing handler.</summary>
	/// <param name="reason">Why the window closes.</param>
	/// <returns>
	/// <see langword="true"/> when the window closes now; <see langword="false"/> when the close must be canceled, because
	/// the question runs and the window closes again once it was agreed.
	/// </returns>
	public bool Intercept(WindowCloseReason reason)
	{
		if (_isStopped)
			return true;

		// The system does not wait for an asynchronous stop, and a question would hold up the logoff. With nothing unsaved the
		// window closes at once.
		if (reason == WindowCloseReason.SessionEnding && _options.HasUnsavedWork is { } hasUnsavedWork && !hasUnsavedWork())
		{
			_isStopped = true;

			return true;
		}

		if (!_isBusy)
			_ = CloseAsync();

		return false;
	}

	/// <summary>Asks whether the window may close.</summary>
	/// <returns>
	/// <see langword="true"/> when it may; <see langword="false"/> when the user refused, the question failed, or another
	/// close is under way.
	/// </returns>
	public async Task<bool> ConfirmAsync()
	{
		if (_isBusy)
			return false;

		_isBusy = true;

		bool agreed = false;

		try
		{
			agreed = await _options.ConfirmAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_options.ReportFault?.Invoke(exception);
		}
		finally
		{
			if (!agreed)
				_isBusy = false;
		}

		return agreed;
	}

	/// <summary>Stops what the window hosts; call it after <see cref="ConfirmAsync"/> agreed.</summary>
	/// <returns>A task that is complete when the stop has run, also when it failed.</returns>
	public async Task StopAsync()
	{
		try
		{
			if (_options.StopAsync is { } stop)
				await stop().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_options.ReportFault?.Invoke(exception);
		}

		_isStopped = true;
	}

	/// <summary>Closes the window after <see cref="StopAsync"/> ran; the gate lets that close through.</summary>
	public void Finish() => _options.Close();

	private async Task CloseAsync()
	{
		if (!await ConfirmAsync().ConfigureAwait(true))
			return;

		await StopAsync().ConfigureAwait(true);

		// The awaits above can all complete synchronously, which leaves this code inside the first close, and a close that starts there
		// is undone by the cancellation of the first. The window closes once the first close has returned.
		_options.Post(Finish);
	}
}
