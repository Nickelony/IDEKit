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
	/// The hook invoked between a merge's read of the file and its publish, with the attempt number from one, so a test
	/// can change the file; or <see langword="null"/>.
	/// </summary>
	internal Func<int, Task>? AfterMergeRead { get; init; }
}
