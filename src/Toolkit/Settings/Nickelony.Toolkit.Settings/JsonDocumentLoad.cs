namespace Nickelony.Toolkit.Settings;

/// <summary>How the load of a settings file ended.</summary>
public enum JsonDocumentLoadOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The file was read, so the value comes from it.</summary>
	Read = 1,

	/// <summary>The file does not exist, so the value is the defaults and a save creates the file.</summary>
	Missing = 2,

	/// <summary>
	/// The file exists but could not be read as the document, so the value is the defaults and the file stays untouched
	/// until a load reads it or finds it missing.
	/// </summary>
	Rejected = 3,

	/// <summary>The token canceled the load, so the store keeps the value it had.</summary>
	Canceled = 4,
}

/// <summary>The value that a load produced and how it ended.</summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
/// <param name="Outcome">How the load ended.</param>
/// <param name="Value">
/// The normalized document: read from the file, or the normalized defaults when the file is missing or rejected,
/// or the value the store held when the load was canceled.
/// </param>
/// <param name="RejectionReason">Why the file was rejected, or <see langword="null"/> for any other outcome.</param>
/// <param name="Exception">
/// The exception that caused the rejection, or <see langword="null"/> when there was none.
/// </param>
public sealed record JsonDocumentLoadResult<T>(JsonDocumentLoadOutcome Outcome, T Value, string? RejectionReason = null, Exception? Exception = null)
	where T : class
{
	/// <summary>
	/// The properties that took their default because their value had a kind their member cannot take,
	/// which only <see cref="JsonDocumentMismatchPolicy.UseDefault"/> allows; otherwise, empty.
	/// </summary>
	public IReadOnlyList<JsonDocumentPropertyIssue> PropertyIssues { get; init; } = [];
}
