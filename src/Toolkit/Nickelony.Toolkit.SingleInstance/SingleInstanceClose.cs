namespace Nickelony.Toolkit.SingleInstance;

/// <summary>
/// What <see cref="SingleInstanceCloser"/> asks: the applications to close, and how long each may take to answer
/// and to exit.
/// </summary>
public sealed record SingleInstanceCloseRequest
{
	private readonly TimeSpan _answerTimeout = TimeSpan.FromMinutes(2);
	private readonly TimeSpan _exitTimeout = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The names of the applications, as each gave them to <see cref="SingleInstanceGate.Acquire"/>; at least one.
	/// </summary>
	public required IReadOnlyList<string> AppNames { get; init; }

	/// <summary>
	/// Why the request is made, such as the update to install; each application passes it to its handler,
	/// which may show it to the user.
	/// </summary>
	/// <remarks>
	/// The text is cut to 4,096 bytes of UTF-8.
	/// </remarks>
	public string? Reason { get; init; }

	/// <summary>
	/// The longest an application may take to answer, which includes the time its user takes to save or decide;
	/// defaults to two minutes.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not positive or is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	public TimeSpan AnswerTimeout
	{
		get => _answerTimeout;
		init => _answerTimeout = Validate(value, nameof(AnswerTimeout));
	}

	/// <summary>
	/// The longest an application that agreed may take to end its process; defaults to thirty seconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not positive or is longer than <see cref="int.MaxValue"/> milliseconds.
	/// </exception>
	public TimeSpan ExitTimeout
	{
		get => _exitTimeout;
		init => _exitTimeout = Validate(value, nameof(ExitTimeout));
	}

	private static TimeSpan Validate(TimeSpan value, string name)
	{
		return value <= TimeSpan.Zero || value.TotalMilliseconds > int.MaxValue
			? throw new ArgumentOutOfRangeException(name, value, "The timeout must be positive and at most int.MaxValue milliseconds.")
			: value;
	}
}

/// <summary>How the request to close one application ended.</summary>
/// <remarks>
/// The enum can grow, so a host that switches over it keeps a default branch. The host treats every member
/// but <see cref="NotRunning"/> and <see cref="Closed"/> as an application that is still open.
/// </remarks>
public enum SingleInstanceCloseOutcome
{
	/// <summary>No operation returns this value; an answer built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>No process owns the name, so there was nothing to close.</summary>
	NotRunning = 1,

	/// <summary>The application agreed and its process ended.</summary>
	Closed = 2,

	/// <summary>
	/// The application refused, such as to keep work that it did not save;
	/// <see cref="SingleInstanceCloseAnswer.Reason"/> holds its reason when it gave one.
	/// </summary>
	Refused = 3,

	/// <summary>
	/// The application agreed, and its process was still running
	/// when <see cref="SingleInstanceCloseRequest.ExitTimeout"/> ended.
	/// </summary>
	StillRunning = 4,

	/// <summary>
	/// A process owns the name and did not answer within <see cref="SingleInstanceCloseRequest.AnswerTimeout"/>.
	/// </summary>
	Unanswered = 5,

	/// <summary>
	/// A process owns the name and does not listen for requests to close, such as a build that passes no handler.
	/// </summary>
	Unreachable = 6,

	/// <summary>
	/// The connection broke, the application sent an answer that breaks the protocol, or the lock of the name could not be
	/// probed, such as when its file belongs to another user.
	/// </summary>
	Failed = 7,

	/// <summary>The token canceled the request.</summary>
	Canceled = 8,
}

/// <summary>The answer of one application to a request to close.</summary>
/// <param name="AppName">The name of the application.</param>
/// <param name="Outcome">How the request ended for it.</param>
/// <param name="Reason">The reason that the application gave for a refusal; otherwise, <see langword="null"/>.</param>
/// <param name="Exception">
/// The exception behind a <see cref="SingleInstanceCloseOutcome.Failed"/> answer; otherwise, <see langword="null"/>.
/// </param>
public sealed record SingleInstanceCloseAnswer(
	string AppName,
	SingleInstanceCloseOutcome Outcome,
	string? Reason = null,
	Exception? Exception = null
);

/// <summary>The answers of every application that a request to close asked.</summary>
/// <param name="Answers">One answer for each application, in the order of the request.</param>
public sealed record SingleInstanceCloseResult(IReadOnlyList<SingleInstanceCloseAnswer> Answers)
{
	/// <summary>
	/// Whether every application is closed or was not running, so a host may replace the files they run from.
	/// </summary>
	public bool CanProceed => Answers.All(answer => answer.Outcome is SingleInstanceCloseOutcome.NotRunning or SingleInstanceCloseOutcome.Closed);

	/// <summary>The applications that refused, with their reasons.</summary>
	public IReadOnlyList<SingleInstanceCloseAnswer> Refusals => [.. Answers.Where(answer => answer.Outcome is SingleInstanceCloseOutcome.Refused)];

	/// <summary>The applications that are still open for any reason, which includes every refusal.</summary>
	public IReadOnlyList<SingleInstanceCloseAnswer> StillOpen =>
		[.. Answers.Where(answer => answer.Outcome is not (SingleInstanceCloseOutcome.NotRunning or SingleInstanceCloseOutcome.Closed))];
}
