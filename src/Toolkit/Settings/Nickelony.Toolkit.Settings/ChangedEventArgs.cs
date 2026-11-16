namespace Nickelony.Toolkit.Settings;

/// <summary>Carries the load that replaced the current document of a <see cref="JsonDocumentStore{T}"/>.</summary>
/// <typeparam name="T">The type of the settings document.</typeparam>
public sealed class ChangedEventArgs<T> : EventArgs
	where T : class
{
	/// <summary>Creates the arguments that carry the load which replaced the document.</summary>
	/// <param name="load">The load that replaced the document.</param>
	/// <exception cref="ArgumentNullException"><paramref name="load"/> is <see langword="null"/>.</exception>
	public ChangedEventArgs(JsonDocumentLoadResult<T> load)
	{
		ArgumentNullException.ThrowIfNull(load);
		Load = load;
	}

	/// <summary>
	/// The load that replaced the document; its outcome tells a read from a missing or rejected file.
	/// </summary>
	public JsonDocumentLoadResult<T> Load { get; }
}
