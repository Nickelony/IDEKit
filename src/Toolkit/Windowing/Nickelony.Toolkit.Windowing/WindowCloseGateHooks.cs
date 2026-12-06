namespace Nickelony.Toolkit.Windowing;

/// <summary>Sets what a <see cref="WindowCloseGate"/> asks, stops and runs.</summary>
public sealed record WindowCloseGateHooks
{
	/// <summary>
	/// Asks whether the window may close, and returns <see langword="false"/> to keep it open; it may show prompts and
	/// await them.
	/// </summary>
	/// <remarks>
	/// Runs on the UI thread, and the gate never runs two questions at once: a close that comes while a question is open is
	/// canceled, and the open question decides. A question that throws counts as a refusal, so nothing is lost to an error, and the
	/// fault goes to <see cref="ReportFault"/>.
	/// </remarks>
	public required Func<Task<bool>> ConfirmAsync { get; init; }

	/// <summary>Closes the window; the gate then lets that close through. Runs on the UI thread.</summary>
	public required Action Close { get; init; }

	/// <summary>
	/// Runs an action on the UI thread after the current message, so that a close that is under way has returned first.
	/// </summary>
	public required Action<Action> Post { get; init; }

	/// <summary>
	/// Stops what the window hosts once the question was agreed, or <see langword="null"/> when there is nothing to stop.
	/// </summary>
	/// <remarks>
	/// Runs on the UI thread. A stop that throws is reported to <see cref="ReportFault"/> and counts as done, because the window closes anyway.
	/// </remarks>
	public Func<Task>? StopAsync { get; init; }

	/// <summary>
	/// Answers whether the window has unsaved changes, which decides whether the end of the session of the system
	/// may skip the question; <see langword="null"/> counts as <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// Runs on the UI thread. A hook that throws counts as dirty, so the question is asked, or the WPF session end is
	/// canceled while it asks, and the fault goes to <see cref="ReportFault"/>.
	/// </remarks>
	public Func<bool>? IsDirty { get; init; }

	/// <summary>
	/// Receives a failure of the question, the stop, the dirty check, or the post or the run of the final close, or
	/// <see langword="null"/> to ignore it.
	/// </summary>
	/// <remarks>Runs on the UI thread.</remarks>
	public Action<Exception>? ReportFault { get; init; }
}
