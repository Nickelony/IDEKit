using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.AsyncCoordination.Requests;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// The collaborators of a store over a scripted file system, wired the way the store wires them, for the tests
/// that drive one of them directly.
/// </summary>
internal class StoreCollaboratorsTestHost : StoreTestHost
{
	internal StoreCollaboratorsTestHost(DocumentIdentityPolicy? identityPolicy = null)
		: base(identityPolicy ?? new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive })
	{
		Lifetime = new StoreLifetime();
		Hooks = new DocumentStoreTestHooks();
		Io = new StampedFileWorker(FileSystem, Lifetime);
		Runner = new AdmittedOperationRunner(OperationGate, Lifetime);
		Opener = new DocumentOpener(SyncRoot, Tracker, OperationGate, FileSystem, Lifetime, testHooks: Hooks);
		Untitled = new UntitledDocumentCreator(SyncRoot, Tracker, OperationGate);
		Persister = new DocumentPersister(SyncRoot, Runner, Io);
		Reloader = new DocumentReloader(SyncRoot, OperationGate, Runner, FileSystem, Io, Lifetime);
		Relocator = new DocumentRelocator(SyncRoot, Tracker, OperationGate, Runner, FileSystem, identityPolicy: Options.IdentityPolicy, Io);
		Deleter = new DocumentDeleter(SyncRoot, Tracker, OperationGate, Runner, FileSystem);
		Replacer = new LogicalContentReplacer(SyncRoot, Tracker, OperationGate);
		Closer = new DocumentCloser(SyncRoot, Tracker, OperationGate);
		Reader = new DocumentSnapshotReader(SyncRoot, Tracker, OperationGate, Options);
		Teardown = new StoreTeardown(SyncRoot, Tracker, stopGate: Gate, Lifetime);
	}

	internal ScriptedDocumentFileSystem FileSystem { get; } = new();

	internal StoreLifetime Lifetime { get; }

	internal DocumentStoreTestHooks Hooks { get; }

	internal StampedFileWorker Io { get; }

	internal AdmittedOperationRunner Runner { get; }

	internal DocumentOpener Opener { get; }

	internal UntitledDocumentCreator Untitled { get; }

	internal DocumentPersister Persister { get; }

	internal DocumentReloader Reloader { get; }

	internal DocumentRelocator Relocator { get; }

	internal DocumentDeleter Deleter { get; }

	internal LogicalContentReplacer Replacer { get; }

	internal DocumentCloser Closer { get; }

	internal DocumentSnapshotReader Reader { get; }

	internal StoreTeardown Teardown { get; }

	/// <summary>The identity a request against the document's current instance and version carries.</summary>
	internal static DocumentRequestIdentity IdentityOf(LogicalDocument document) => new(document.DocumentKey, document.DocumentUri, document.Version);

	/// <summary>A stamp for a file that exists, distinguished by its hash.</summary>
	internal static FileStamp StampOf(string hash) => new(Exists: true, Length: 1, LastWriteTimeUtc: DateTime.UnixEpoch, ContentHash: hash);
}
