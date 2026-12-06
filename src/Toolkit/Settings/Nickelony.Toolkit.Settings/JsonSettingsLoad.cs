namespace Nickelony.Toolkit.Settings;

/// <summary>How the load of a settings file ended.</summary>
/// <remarks>
/// The enum can grow as the store learns another way to end a load, so a host that switches over it keeps a default branch.
/// </remarks>
public enum JsonSettingsLoadOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The file was read, so the value comes from it.</summary>
	Read = 1,

	/// <summary>The file does not exist, so the value is the defaults and a save creates the file.</summary>
	Missing = 2,

	/// <summary>
	/// The file exists but its content cannot be read as the document, so the value is the defaults and the file stays
	/// untouched until a load reads it or finds it missing.
	/// </summary>
	/// <remarks>
	/// The user fixes or removes the file, and <see cref="JsonSettingsStore{T}.Reload"/> clears the rejection. A file that
	/// cannot be opened or read ends as <see cref="Failed"/>.
	/// </remarks>
	Rejected = 3,

	/// <summary>The token canceled the load, so the store keeps the value it had.</summary>
	Canceled = 4,

	/// <summary>
	/// The file exists but cannot be opened or read now, because another program holds it or the user lacks the access,
	/// so the value is the defaults and the file stays untouched.
	/// </summary>
	/// <remarks>
	/// <see cref="JsonSettingsLoadResult{T}.Exception"/> is the <see cref="IOException"/> or the
	/// <see cref="UnauthorizedAccessException"/> that the read raised. The store refuses saves as it does after
	/// <see cref="Rejected"/> until a later <see cref="JsonSettingsStore{T}.Load"/> or
	/// <see cref="JsonSettingsStore{T}.Reload"/> reads the file, so the host calls it again once the file is free.
	/// </remarks>
	Failed = 5,
}

/// <summary>The value that a load produced and how it ended.</summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
/// <param name="Outcome">How the load ended.</param>
/// <param name="Value">
/// The normalized document: read from the file, or the normalized defaults when the file is missing, rejected or
/// failed, or the value the store held when the load was canceled. The caller of a load owns the document, because
/// the store keeps a copy of its own; the value of a canceled load is that copy, and the value in the arguments of
/// <see cref="JsonSettingsStore{T}.Changed"/> is shared with <see cref="JsonSettingsStore{T}.Current"/> and every handler,
/// so a handler must not change it.
/// </param>
/// <param name="RejectionReason">
/// Why the store refuses saves of the file, for <see cref="JsonSettingsLoadOutcome.Rejected"/> and
/// <see cref="JsonSettingsLoadOutcome.Failed"/>; <see langword="null"/> for any other outcome.
/// </param>
/// <param name="Exception">
/// The exception that caused the rejection or the failure, or <see langword="null"/> when there was none.
/// </param>
public sealed record JsonSettingsLoadResult<T>(JsonSettingsLoadOutcome Outcome, T Value, string? RejectionReason = null, Exception? Exception = null)
	where T : class
{
	/// <summary>
	/// The properties that took their default because their value had a kind their member cannot take,
	/// which only <see cref="JsonSettingsMismatchPolicy.UseDefault"/> allows; otherwise, empty.
	/// </summary>
	public IReadOnlyList<JsonSettingsPropertyIssue> PropertyIssues { get; init; } = [];
}
