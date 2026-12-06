namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>Carries the error that an <see cref="ErrorTracker"/> recorded.</summary>
public sealed class ErrorReportedEventArgs : EventArgs
{
	/// <summary>Creates the arguments for an error that the tracker recorded.</summary>
	/// <param name="entry">The error as the tracker lists it after the report.</param>
	/// <param name="isListed">
	/// Whether the tracker lists the error, which is <see langword="false"/> for an error that arrived while the list
	/// was full.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	public ErrorReportedEventArgs(ErrorEntry entry, bool isListed)
	{
		ArgumentNullException.ThrowIfNull(entry);

		Entry = entry;
		IsListed = isListed;
	}

	/// <summary>The error with its count so far, which is above 1 for a repeat.</summary>
	/// <remarks>
	/// For an error past the bound of the list (<see cref="IsListed"/> is <see langword="false"/>), <see cref="ErrorEntry.Count"/>
	/// stays 1 and the repeats count in <see cref="ErrorTracker.UnlistedCount"/> only.
	/// </remarks>
	public ErrorEntry Entry { get; }

	/// <summary>
	/// Whether <see cref="ErrorTracker.Entries"/> holds the error; an error past the bound of the list is counted
	/// in <see cref="ErrorTracker.UnlistedCount"/> only.
	/// </summary>
	public bool IsListed { get; }
}
