using System.Diagnostics;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Runs several tasks at once against one store over a real local directory, each on documents
/// of its own and all of them on a few shared paths, and checks what the contracts promise once they finish.
/// </summary>
/// <remarks>
/// The seeded harness awaits every step, so it fuzzes the order of operations.
/// The soak overlaps them on the shared paths, with stale identities among them. A task on its own documents
/// expects every operation to succeed, because no other task touches them, so the soak also proves that the load
/// on the shared paths does not reach an unrelated document. The seed is logged and the environment variable
/// <see cref="TestSoak.SeedVariable"/> replays it; the replay repeats each task's operations, not the interleaving.
/// </remarks>
[TestClass]
public sealed class DocumentStoreSoakTests
{
	private const int TaskCount = 6;
	private const int SharedPathCount = 4;
	private const int DirectoryCount = 5;
	private const int StepsPerTask = 5000;

	private static readonly TimeSpan s_stepBudget = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan s_hangBound = TimeSpan.FromSeconds(30);

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Soak_ConcurrentOperationsOnOwnAndSharedDocuments_UpholdTheStoreInvariants()
	{
		int seed = TestSoak.ReadSeed(TestContext);

		using var temp = new TemporaryDirectory("store-soak-");
		string[] shared = [.. Enumerable.Range(0, SharedPathCount).Select(index => Path.Combine(temp.Path, $"shared{index}.txt"))];

		var log = new RecordingSoakLog();
		var owned = new OwnDocument[TaskCount];
		var clock = Stopwatch.StartNew();

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		await TestSoak.RunAsync(
			TaskCount,

			body: async index =>
			{
				var random = new Random(HashCode.Combine(seed, index));
				var own = new OwnDocument(Path.Combine(temp.Path, $"own{index}-a.txt"), Path.Combine(temp.Path, $"own{index}-b.txt"));

				owned[index] = own;

				Dictionary<string, DocumentSnapshot> remembered = new(StringComparer.Ordinal);

				for (int step = 0; step < StepsPerTask && clock.Elapsed < s_stepBudget; step++)
				{
					if (random.Next(3) == 0)
						await RunOwnStepAsync(store, log, own, random, token: $"own{index}-{step}");
					else
						await RunSharedStepAsync(store, log, shared, remembered, random, token: $"shared{index}-{step}");
				}
			},

			seed,
			hangBound: s_hangBound
		);

		TestContext.WriteLine($"Soak outcomes: {log.Summary}");

		foreach (OwnDocument own in owned)
			VerifyOwnDocument(store, log, own);

		log.CheckTrackedDocuments(store, temp.Path);
		log.AssertNoViolations(seed);

		await store.DisposeAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => store.OpenAsync(shared[0], s_openOptions));
	}

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public Task Soak_DirectoryOperationsOverTrackedFiles_LeaveEveryTrackedDocumentAgreeingWithItsFile() =>
		RunDirectorySoakAsync(favorFreeDestinations: false);

	[TestMethod]
	[Timeout(90000, CooperativeCancellation = true)]
	public async Task Soak_DirectoryRenamesOntoFreeNames_LeaveEveryTrackedDocumentAgreeingWithItsFile()
	{
		int renamed = await RunDirectorySoakAsync(favorFreeDestinations: true);

		// The shape moves existing folders onto absent names, so the renames that succeed are the common case instead of a handful.
		Assert.IsGreaterThan(100, renamed, "The soak must exercise successful directory renames.");
	}

	// Returns the number of directory renames that succeeded. A soak that favors free destinations renames an existing directory onto a name that
	// does not exist, which most renames of the plain soak are not, because most names exist or hold a tracked document.
	private async Task<int> RunDirectorySoakAsync(bool favorFreeDestinations)
	{
		int seed = TestSoak.ReadSeed(TestContext);

		using var temp = new TemporaryDirectory("store-directory-soak-");

		string[] directories = [.. Enumerable.Range(0, DirectoryCount).Select(index => Path.Combine(temp.Path, $"d{index}"))];
		string[] names = ["a.txt", "b.txt", "c.txt"];

		foreach (string directory in directories.Take(DirectoryCount - 2))
		{
			Directory.CreateDirectory(directory);

			foreach (string name in names)
				File.WriteAllText(Path.Combine(directory, name), name);
		}

		var log = new RecordingSoakLog();
		var outcomes = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(StringComparer.Ordinal);
		var clock = Stopwatch.StartNew();

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		void Count(string operation, object outcome) => outcomes.AddOrUpdate($"{operation}.{outcome}", 1, static (_, count) => count + 1);

		await TestSoak.RunAsync(
			TaskCount,

			body: async index =>
			{
				var random = new Random(HashCode.Combine(seed, index));

				string AnyPath() => Path.Combine(directories[random.Next(directories.Length)], names[random.Next(names.Length)]);

				string AnyDirectory() => directories[random.Next(directories.Length)];

				string? ExistingDirectory() => directories.OrderBy(_ => random.Next()).FirstOrDefault(Directory.Exists);

				string? FreeDirectory() => directories.OrderBy(_ => random.Next()).FirstOrDefault(directory => !Directory.Exists(directory));

				DocumentSnapshot? AnyTracked()
				{
					IReadOnlyList<DocumentSnapshot> all = store.GetSnapshots();
					return all.Count == 0 ? null : all[random.Next(all.Count)];
				}

				for (int step = 0; step < StepsPerTask && clock.Elapsed < s_stepBudget; step++)
				{
					switch (random.Next(14))
					{
						case 0:
						case 1:
						case 2:
							DocumentOpenResult opened = await store.OpenAsync(AnyPath(), s_openOptions with { CreateIfMissing = !favorFreeDestinations && random.Next(3) == 0 });

							log.Observe(opened.Snapshot);
							Count("Open", opened.Outcome);
							break;

						case 3 when AnyTracked() is { } target:
							DocumentMutationResult replaced = store.Replace(new DocumentReplaceRequest(target.Identity, $"{index}-{step}", target.FileFormat));

							log.Observe(replaced.Snapshot);
							Count("Replace", replaced.Outcome);
							break;

						case 4 when AnyTracked() is { } toCommit:
							DocumentCommitResult committed = await store.CommitAsync(new DocumentCommitRequest(toCommit.Identity, toCommit.OnDiskStamp));

							log.Observe(committed.Snapshot);
							Count("Commit", committed.Outcome);
							break;

						case 5 when AnyTracked() is { } toRename:
							DocumentRenameResult renamed = await store.RenameAsync(
								new DocumentRenameRequest(
									Identity: toRename.Identity,
									ExpectedOnDiskStamp: toRename.OnDiskStamp,
									DestinationPath: AnyPath(),
									ReplaceExisting: random.Next(3) == 0
								)
							);

							log.Observe(renamed.Snapshot);
							Count("Rename", renamed.Outcome);
							break;

						case 6 when AnyTracked() is { } toSave:
							DocumentSaveAsResult savedAs = await store.SaveAsAsync(new DocumentSaveAsRequest(toSave.Identity, toSave.OnDiskStamp, AnyPath()));

							log.Observe(savedAs.Snapshot);
							Count("SaveAs", savedAs.Outcome);
							break;

						case 7 when random.Next(8) == 0 && AnyTracked() is { } toDelete:
							DocumentDeleteResult deleted = await store.DeleteAsync(new DocumentDeleteRequest(toDelete.Identity, toDelete.OnDiskStamp));

							log.Observe(deleted.Snapshot);
							Count("Delete", deleted.Outcome);
							break;

						case 8 when AnyTracked() is { } toRelease:
							Count("Release", store.Release(new DocumentReleaseRequest(toRelease.Identity)).Outcome);
							break;

						case 9:
						case 10:
							string from = favorFreeDestinations ? ExistingDirectory() ?? AnyDirectory() : AnyDirectory();
							string onto = favorFreeDestinations ? FreeDirectory() ?? AnyDirectory() : AnyDirectory();

							DocumentDirectoryRenameResult directoryRenamed = await store.RenameDirectoryAsync(
								new DocumentDirectoryRenameRequest(from, onto, ReplaceExisting: random.Next(3) == 0)
							);

							foreach (DocumentSnapshot moved in directoryRenamed.Snapshots)
								log.Observe(moved);

							Count("RenameDirectory", directoryRenamed.Outcome);
							break;

						case 11:
						case 12:
							// A directory that holds no file is no writer of a tracked file, so recreating it leaves the at-rest agreement alone.
							Directory.CreateDirectory(AnyDirectory());
							break;

						case 13 when random.Next(6) == 0:
							DocumentDirectoryDeleteResult directoryDeleted = await store.DeleteDirectoryAsync(new DocumentDirectoryDeleteRequest(AnyDirectory()));

							Count("DeleteDirectory", directoryDeleted.Outcome);
							break;
					}
				}
			},

			seed,
			hangBound: s_hangBound
		);

		TestContext.WriteLine($"Directory soak outcomes: {string.Join(", ", outcomes.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}"))}");

		// Only the store wrote, moved and deleted, so at rest every tracked document agrees with its file: the stamp the store recorded is the
		// stamp of the file, and a clean document holds the text of its file.
		var files = new LocalDocumentFileSystem();

		foreach (DocumentSnapshot snapshot in store.GetSnapshots())
		{
			FileStamp actual = await files.CaptureStampAsync(snapshot.DocumentUri.GetFilePath(), CancellationToken.None);

			if (actual != snapshot.OnDiskStamp)
				log.Violate($"{snapshot.DisplayName} is tracked with a stamp that is not the stamp of its file.");
		}

		log.CheckTrackedDocuments(store, temp.Path);
		log.AssertNoViolations(seed);

		await store.DisposeAsync();

		await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() => store.OpenAsync(Path.Combine(directories[0], names[0]), s_openOptions));

		return outcomes.GetValueOrDefault($"RenameDirectory.{DocumentDirectoryRenameOutcome.Renamed}");
	}

	private static async Task RunOwnStepAsync(DocumentStore store, RecordingSoakLog log, OwnDocument own, Random random, string token)
	{
		if (!own.Tracked)
		{
			DocumentOpenResult opened = await store.OpenAsync(own.Path, s_openOptions);

			log.Record("Open", opened.Outcome, opened.Failure);
			log.Observe(opened.Snapshot);

			Expect(log, opened.Outcome == DocumentOpenOutcome.Opened, $"{own.Path} was not opened ({opened.Outcome}), and no other task touches it.");

			Expect(log, opened.Snapshot?.Content == (own.Disk ?? string.Empty), $"{own.Path} opened with another content than its file.");

			own.Tracked = true;
			own.Logical = own.Disk ?? string.Empty;

			return;
		}

		if (!store.TryGetSnapshot(TestDocumentUris.Of(own.Path), out DocumentSnapshot? snapshot))
		{
			log.Violate($"{own.Path} vanished from the store, and no other task touches it.");

			own.Tracked = false;
			own.Disk = null;

			return;
		}

		DocumentRequestIdentity identity = snapshot.Identity;

		switch (random.Next(7))
		{
			case 0:
			case 1:
				var replace = new DocumentReplaceRequest(identity, token, snapshot.FileFormat);
				DocumentMutationResult replaced = store.Replace(replace);

				log.RecordReplacement(identity, replaced);
				Expect(log, replaced.Outcome == DocumentMutationOutcome.Changed, $"The replacement of {own.Path} ended {replaced.Outcome}.");
				own.Logical = token;
				break;

			case 2:
				if (!snapshot.IsDirty)
					break;

				DocumentCommitResult committed = await store.CommitAsync(new DocumentCommitRequest(identity, snapshot.OnDiskStamp));

				log.Record("Commit", committed.Outcome, committed.Failure);
				log.Observe(committed.Snapshot);
				Expect(log, committed.Outcome == DocumentCommitOutcome.Committed, $"The commit of {own.Path} ended {committed.Outcome}.");
				own.Disk = own.Logical;
				break;

			case 3:
				if (own.Disk is null)
					break;

				DocumentReloadResult reloaded = await store.ReloadAsync(new DocumentReloadRequest(identity));

				log.Record("Reload", reloaded.Outcome, reloaded.Failure);
				log.Observe(reloaded.Snapshot);

				// The file did not change, so the reload has nothing to adopt, whether or not the text has unsaved edits.
				Expect(log, reloaded.Outcome == DocumentReloadOutcome.Unchanged, $"The reload of {own.Path} ended {reloaded.Outcome}.");
				break;

			case 4:
				DocumentMutationResult discarded = store.Discard(new DocumentDiscardRequest(identity));

				log.Record("Discard", discarded.Outcome);
				log.Observe(discarded.Snapshot);
				Expect(log, discarded.Applied, $"The discard of {own.Path} ended {discarded.Outcome}.");
				own.Logical = own.Disk ?? string.Empty;
				break;

			case 5:
				if (own.Disk is null)
					break;

				DocumentRenameResult renamed = await store.RenameAsync(new DocumentRenameRequest(identity, snapshot.OnDiskStamp, own.OtherPath));

				log.Record("Rename", renamed.Outcome, renamed.Failure);
				log.Observe(renamed.Snapshot);
				Expect(log, renamed.Outcome == DocumentRenameOutcome.Renamed, $"The rename of {own.Path} ended {renamed.Outcome}.");
				own.SwapPath();
				break;

			default:
				if (own.Disk is null)
					break;

				DocumentDeleteResult deleted = await store.DeleteAsync(new DocumentDeleteRequest(identity, snapshot.OnDiskStamp));

				log.Record("Delete", deleted.Outcome, deleted.Failure);
				log.Observe(deleted.Snapshot);
				Expect(log, deleted.Outcome == DocumentDeleteOutcome.Deleted, $"The delete of {own.Path} ended {deleted.Outcome}.");

				own.Tracked = false;
				own.Disk = null;
				own.Logical = string.Empty;

				break;
		}
	}

	/// <summary>
	/// Runs one operation on a shared path. A third of the operations use the snapshot the task saw earlier,
	/// so stale identities race with fresh ones.
	/// </summary>
	private static async Task RunSharedStepAsync(
		DocumentStore store,
		RecordingSoakLog log,
		string[] shared,
		Dictionary<string, DocumentSnapshot> remembered,
		Random random,
		string token
	)
	{
		string path = shared[random.Next(shared.Length)];

		store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? current);
		remembered.TryGetValue(path, out DocumentSnapshot? earlier);

		DocumentSnapshot? basis = earlier is not null && random.Next(3) == 0 ? earlier : current ?? earlier;

		if (basis is null || random.Next(8) == 0)
		{
			DocumentOpenResult opened = await store.OpenAsync(path, s_openOptions);

			log.Record("Open", opened.Outcome, opened.Failure);
			log.Observe(opened.Snapshot);
			Remember(remembered, path, opened.Snapshot);

			return;
		}

		string destination = shared[random.Next(shared.Length)];
		DocumentRequestIdentity identity = basis.Identity;

		if (random.Next(4) == 0)
			await Task.Yield();

		// A document without a file has nothing to reload or to resolve against, and its reload reports the missing file.
		int action = random.Next(9);

		if (!basis.ExistsOnDisk && action == 6)
			action = 0;

		switch (action)
		{
			case 0:
			case 1:
			case 2:
				DocumentMutationResult replaced = store.Replace(new DocumentReplaceRequest(identity, token, basis.FileFormat));

				log.RecordReplacement(identity, replaced);
				Remember(remembered, path, replaced.Snapshot);
				break;

			case 3:
				DocumentCommitResult committed = await store.CommitAsync(new DocumentCommitRequest(identity, basis.OnDiskStamp));

				log.Record("Commit", committed.Outcome, committed.Failure);
				log.Observe(committed.Snapshot);
				Remember(remembered, path, committed.Snapshot);
				break;

			case 4:
				DocumentSaveAsResult savedAs = await store.SaveAsAsync(new DocumentSaveAsRequest(identity, basis.OnDiskStamp, destination));

				log.Record("SaveAs", savedAs.Outcome, savedAs.Failure);
				log.Observe(savedAs.Snapshot);
				Remember(remembered, destination, savedAs.Snapshot);
				break;

			case 5:
				DocumentRenameResult renamed = await store.RenameAsync(new DocumentRenameRequest(identity, basis.OnDiskStamp, destination));

				log.Record("Rename", renamed.Outcome, renamed.Failure);
				log.Observe(renamed.Snapshot);
				Remember(remembered, destination, renamed.Snapshot);
				break;

			case 6:
				DocumentReloadResult reloaded = await store.ReloadAsync(new DocumentReloadRequest(identity));

				log.Record("Reload", reloaded.Outcome, reloaded.Failure);
				log.Observe(reloaded.Snapshot);
				Remember(remembered, path, reloaded.Snapshot);
				break;

			case 7:
				DocumentMutationResult discarded = store.Discard(new DocumentDiscardRequest(identity));

				log.Record("Discard", discarded.Outcome);
				log.Observe(discarded.Snapshot);
				Remember(remembered, path, discarded.Snapshot);
				break;

			default:
				if (!basis.ExistsOnDisk || random.Next(2) == 0)
				{
					DocumentDeleteResult deleted = await store.DeleteAsync(new DocumentDeleteRequest(identity, basis.OnDiskStamp));

					log.Record("Delete", deleted.Outcome, deleted.Failure);
					log.Observe(deleted.Snapshot);
				}
				else
				{
					DocumentConflictResolutionMode mode =
						random.Next(2) == 0 ? DocumentConflictResolutionMode.ResolveWithDisk : DocumentConflictResolutionMode.ResolveWithLogical;

					DocumentConflictResolutionResult resolved = await store.ResolveExternalConflictAsync(
						new DocumentConflictResolutionRequest(identity, basis.OnDiskStamp, mode)
					);

					log.Record("ResolveExternalConflict", resolved.Outcome, resolved.Failure);
					log.Observe(resolved.Snapshot);
					Remember(remembered, path, resolved.Snapshot);
				}

				break;
		}
	}

	private static void Remember(Dictionary<string, DocumentSnapshot> remembered, string path, DocumentSnapshot? snapshot)
	{
		if (snapshot is not null)
			remembered[path] = snapshot;
	}

	private static void Expect(RecordingSoakLog log, bool condition, string message)
	{
		if (!condition)
			log.Violate(message);
	}

	/// <summary>
	/// Checks that a document only its task touched ended as the task left it: its text, its file, and the store's view
	/// of both.
	/// </summary>
	private static void VerifyOwnDocument(DocumentStore store, RecordingSoakLog log, OwnDocument own)
	{
		bool tracked = store.TryGetSnapshot(TestDocumentUris.Of(own.Path), out DocumentSnapshot? snapshot);

		if (tracked != own.Tracked)
		{
			log.Violate($"{own.Path} is {(tracked ? "tracked" : "not tracked")} but its task left it {(own.Tracked ? "tracked" : "closed")}.");
			return;
		}

		if (snapshot is not null && snapshot.Content != own.Logical)
			log.Violate($"{own.Path} holds '{snapshot.Content}' where its task left '{own.Logical}', so an edit is lost.");

		string? onDisk = File.Exists(own.Path) ? File.ReadAllText(own.Path) : null;

		if (onDisk != own.Disk)
			log.Violate($"The file {own.Path} holds '{onDisk}' where its task left '{own.Disk}'.");

		if (File.Exists(own.OtherPath))
			log.Violate($"The file {own.OtherPath} exists, but its task moved the document away from it.");
	}

	/// <summary>
	/// A document that one task alone opens, edits, saves, reloads, renames between two paths and deletes,
	/// with the state it expects.
	/// </summary>
	private sealed class OwnDocument(string first, string second)
	{
		public string Path { get; private set; } = first;

		public string OtherPath { get; private set; } = second;

		public bool Tracked { get; set; }

		/// <summary>The text the store holds for the document.</summary>
		public string Logical { get; set; } = string.Empty;

		/// <summary>The text of the file, or <see langword="null"/> when the document has none.</summary>
		public string? Disk { get; set; }

		public void SwapPath() => (Path, OtherPath) = (OtherPath, Path);
	}
}
