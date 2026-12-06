namespace Nickelony.Toolkit.Windowing;

/// <summary>
/// Lets a window close only after an asynchronous question and an asynchronous stop: the first close is canceled, the
/// question is awaited without a nested message pump, and when it was agreed the window closes again.
/// </summary>
/// <remarks>
/// <para>
/// A window calls <see cref="Intercept"/> from its closing handler and cancels the close when it answers
/// <see langword="true"/>, because the gate intercepted it. The WPF and Avalonia adapters do that for a host.
/// </para>
/// <para>
/// A stop that the application starts itself, such as a restart, calls <see cref="ConfirmAsync"/>, <see cref="StopAsync"/>
/// and then <see cref="Finish"/>, which closes the window without asking again. The gate is not thread safe: call it from
/// the UI thread.
/// </para>
/// </remarks>
public sealed class WindowCloseGate
{
	private readonly WindowCloseGateHooks _hooks;

	private bool _isBusy;
	private bool _isStopped;
	private bool _isSessionEndCleared;

	/// <summary>Creates a gate over the question, the stop and the close of a window.</summary>
	/// <param name="hooks">What the gate asks, stops and runs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hooks"/> is <see langword="null"/>.</exception>
	public WindowCloseGate(WindowCloseGateHooks hooks)
	{
		ArgumentNullException.ThrowIfNull(hooks);
		_hooks = hooks;
	}

	/// <summary>Whether the stop ran, so the window closes without asking again.</summary>
	/// <remarks>
	/// A session end that skipped the question because nothing was unsaved does not set this, so the gate asks again when
	/// the window turns dirty before it closes.
	/// </remarks>
	public bool IsStopped => _isStopped;

	/// <summary>
	/// Whether a close is under way: its question is open, it was agreed and the stop did not run yet, or the stop ran. A
	/// close that the user refused is over, so this is <see langword="false"/> again.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Work that finishes while this is <see langword="true"/> must not start anything that the stop would have to undo.
	/// </para>
	/// <para>
	/// A session end that skipped the question because nothing was unsaved does not make this <see langword="true"/> and
	/// does not latch the gate: a later close asks the question when the window is dirty by then.
	/// </para>
	/// </remarks>
	public bool IsClosing => _isBusy || _isStopped;

	/// <summary>Decides what a close of the window does; call it from the closing handler.</summary>
	/// <param name="reason">Why the window closes.</param>
	/// <returns>
	/// <see langword="true"/> when the gate intercepted the close, so the closing handler cancels it: the question runs, or
	/// is open already, and the window closes again once it was agreed. <see langword="false"/> when the window closes
	/// now.
	/// </returns>
	/// <remarks>
	/// <para>
	/// The end of the session of the system does not wait for an asynchronous stop, and a question would hold up the
	/// logoff, so with nothing unsaved the gate lets the window close at once and remembers that it did. That does not stop
	/// the gate: the closes that the real end of the session raises pass while the window is still clean, and a later close
	/// of a window that turned dirty asks the question. Another handler can cancel the end of the session after the gate
	/// agreed to it.
	/// </para>
	/// <para>
	/// The <see cref="WindowCloseGateHooks.IsDirty"/> hook is contained: one that throws counts as dirty, and the fault goes
	/// to <see cref="WindowCloseGateHooks.ReportFault"/>.
	/// </para>
	/// </remarks>
	public bool Intercept(WindowCloseReason reason)
	{
		if (_isStopped)
			return false;

		if (reason == WindowCloseReason.SessionEnding || _isSessionEndCleared)
		{
			_isSessionEndCleared = !IsDirty();

			if (_isSessionEndCleared)
				return false;
		}

		if (!_isBusy)
			_ = CloseAsync();

		return true;
	}

	/// <summary>Asks whether the window may close.</summary>
	/// <returns>
	/// <see langword="true"/> when it may; <see langword="false"/> when the user refused, the question failed, or another
	/// close is under way.
	/// </returns>
	/// <remarks>
	/// After <see langword="true"/> the gate stays busy, so <see cref="IsClosing"/> stays <see langword="true"/> and
	/// <see cref="Intercept"/> cancels every later close until <see cref="StopAsync"/> ran; only the end of the session with
	/// nothing unsaved still closes the window at once. A host that agrees and then abandons the close has no way back.
	/// </remarks>
	public async Task<bool> ConfirmAsync()
	{
		if (_isBusy)
			return false;

		_isBusy = true;
		_isSessionEndCleared = false;

		bool agreed = false;

		try
		{
			agreed = await _hooks.ConfirmAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_hooks.ReportFault?.Invoke(exception);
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
			if (_hooks.StopAsync is { } stopAsync)
				await stopAsync().ConfigureAwait(true);
		}
		catch (Exception exception)
		{
			_hooks.ReportFault?.Invoke(exception);
		}

		_isStopped = true;
	}

	/// <summary>Closes the window after <see cref="StopAsync"/> ran; the gate lets that close through.</summary>
	public void Finish() => _hooks.Close();

	private async Task CloseAsync()
	{
		if (!await ConfirmAsync().ConfigureAwait(true))
			return;

		await StopAsync().ConfigureAwait(true);

		// The awaits above can all complete synchronously, which leaves this code inside the first close, and a close that starts there
		// is undone by the cancellation of the first. The window closes once the first close has returned.
		try
		{
			_hooks.Post(FinishContained);
		}
		catch (Exception exception)
		{
			_hooks.ReportFault?.Invoke(exception);
		}
	}

	// The close that the gate posts itself has no caller to receive a failure of the Close hook, so it goes to ReportFault.
	private void FinishContained()
	{
		try
		{
			Finish();
		}
		catch (Exception exception)
		{
			_hooks.ReportFault?.Invoke(exception);
		}
	}

	// Asks the hook whether the window has unsaved changes: no hook and a hook that throws both count as dirty.
	private bool IsDirty()
	{
		if (_hooks.IsDirty is not { } isDirty)
			return true;

		try
		{
			return isDirty();
		}
		catch (Exception exception)
		{
			_hooks.ReportFault?.Invoke(exception);

			return true;
		}
	}
}
