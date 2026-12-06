namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// One error that an <see cref="ErrorTracker"/> lists: its first report, and how often it came since.
/// </summary>
/// <param name="FirstReportedAt">When the error was first reported.</param>
/// <param name="LastReportedAt">
/// When the error was last reported; equal to <paramref name="FirstReportedAt"/> for an error that came once.
/// </param>
/// <param name="ExceptionType">The name of the type of the exception.</param>
/// <param name="Message">The message of the exception.</param>
/// <param name="Details">
/// The whole text of the exception, with its stack trace and its inner exceptions, which identifies the error.
/// </param>
/// <param name="Count">
/// How many times the error was reported, which is 1 for an error that came once. An error past the bound of the list is
/// never listed, so its repeats count in <see cref="ErrorTracker.UnlistedCount"/> and not here.
/// </param>
public sealed record ErrorEntry(
	DateTimeOffset FirstReportedAt,
	DateTimeOffset LastReportedAt,
	string ExceptionType,
	string Message,
	string Details,
	int Count
);
