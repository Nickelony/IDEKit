namespace Nickelony.Toolkit.Settings;

/// <summary>Carries the load that replaced the current document of a <see cref="JsonSettingsStore{T}"/>.</summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
public sealed class ChangedEventArgs<T> : EventArgs
	where T : class
{
	/// <summary>Creates the arguments that carry the load which replaced the document.</summary>
	/// <param name="load">The load that replaced the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="load"/> is <see langword="null"/>.</exception>
	public ChangedEventArgs(JsonSettingsLoadResult<T> load)
	{
		ArgumentNullException.ThrowIfNull(load);
		Load = load;
	}

	/// <summary>
	/// The load that replaced the document; its outcome tells a read from a missing, rejected or failed file.
	/// </summary>
	/// <remarks>
	/// <para>
	/// <see cref="JsonSettingsLoadResult{T}.Value"/> is the store's own copy, the instance that
	/// <see cref="JsonSettingsStore{T}.Current"/> returned when the event was raised, and it is shared with every handler, so a
	/// handler must not change it; a caller that changes settings uses <see cref="JsonSettingsStore{T}.UpdateAsync"/>.
	/// </para>
	/// <para>
	/// A save that ended as <see cref="JsonSettingsSaveOutcome.Merged"/> reports the outcome
	/// <see cref="JsonSettingsLoadOutcome.Read"/> and the merged document as the value, so the outcome does not tell
	/// a read of the file from a merged save. A save that ended as <see cref="JsonSettingsSaveOutcome.Conflict"/> reports
	/// the outcome of the reload that followed it. A reload that its token canceled raises nothing, and
	/// <see cref="JsonSettingsStore{T}.Current"/> stays as it was.
	/// </para>
	/// </remarks>
	public JsonSettingsLoadResult<T> Load { get; }
}
