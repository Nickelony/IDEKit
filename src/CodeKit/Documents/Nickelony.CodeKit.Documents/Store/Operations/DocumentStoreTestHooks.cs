namespace Nickelony.CodeKit.Documents;

/// <summary>
/// Groups the test-only hooks through which the <see cref="DocumentStore"/> suite holds points in the operation
/// machinery that are otherwise nondeterministic.
/// </summary>
/// <remarks>
/// The hooks are reached through <see cref="DocumentStore.TestHooks"/>, or built directly to test a collaborator
/// on its own. The type is <see langword="internal"/> and reachable only through <c>InternalsVisibleTo</c>;
/// every hook defaults to <see langword="null"/>, so production callers skip each hook branch. The properties stay
/// mutable because a hook closure captures the store instance under test.
/// </remarks>
internal sealed class DocumentStoreTestHooks
{
	/// <summary>
	/// The hook invoked after a folder operation takes its disk gates and before its post-gate setup runs;
	/// <see langword="null"/> in production.
	/// </summary>
	/// <remarks>
	/// A test sets it to throw, so that the runner's gate-release path runs, or to observe the gates held
	/// before the setup publishes any reservation.
	/// </remarks>
	internal Action? FolderOperationPostGateSetup { get; set; }

	/// <summary>
	/// The hook invoked after a folder operation publishes its reservation and before it links to the lifetime token;
	/// <see langword="null"/> in production.
	/// </summary>
	/// <remarks>
	/// A test sets it to dispose the store, cancel the call or observe the published reservation in that window.
	/// </remarks>
	internal Action? FolderOperationBeforeLifetimeLink { get; set; }

	/// <summary>
	/// The hook invoked when an open that waited for another open's load resumes with the document that load opened,
	/// before it re-checks the document under the state lock; <see langword="null"/> in production.
	/// </summary>
	/// <remarks>
	/// A test sets it to start a delete in that window.
	/// </remarks>
	internal Action? OpenWaiterBeforeRecheck { get; set; }
}
