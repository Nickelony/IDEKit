namespace Nickelony.Toolkit.Settings;

/// <summary>
/// Holds the hook that exposes the interleaving point between the read and the publish of a merge
/// in <see cref="JsonDocumentStore{T}"/>.
/// </summary>
/// <remarks>
/// The type is internal and the hook defaults to <see langword="null"/>, so the default configuration installs no hook.
/// </remarks>
internal sealed class JsonDocumentStoreTestHooks
{
	/// <summary>The shared hooks instance that installs no hook.</summary>
	internal static JsonDocumentStoreTestHooks None { get; } = new();

	/// <summary>
	/// The hook invoked after a merge read the file and before it publishes, with the number of the attempt
	/// that starts at one, so a test can change the file inside that window; or <see langword="null"/>.
	/// </summary>
	internal Func<int, Task>? AfterMergeRead { get; init; }
}
