using System.Collections.Concurrent;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the service over a store that answers later: the awaited load, the serialized mutations
/// and the canceled token.
/// </summary>
public partial class KeyBindingServiceTests
{
	[TestMethod]
	public async Task CreateAsync_AStoreThatLoadsLater_WaitsForTheLoadAndAppliesTheOverrides()
	{
		var store = new GatedOverrideStore(CreateOverrides(nameof(TestCommand.Save), ("F6", (int)KeyModifiers.None)));
		store.HoldLoad();

		Task<KeyBindingService> creation = KeyBindingService.CreateAsync(CreateCatalog(), store);

		Assert.IsFalse(creation.IsCompleted);

		store.ReleaseLoad();
		KeyBindingService service = await creation;

		Assert.AreEqual(new KeyStroke(KeyCode.F6, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task CreateAsync_TheTokenIsCanceledWhileTheStoreLoads_Propagates()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());
		store.HoldLoad();

		using var cancellation = new CancellationTokenSource();
		Task<KeyBindingService> creation = KeyBindingService.CreateAsync(CreateCatalog(), store, cancellationToken: cancellation.Token);

		await cancellation.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(() => creation);
	}

	[TestMethod]
	public async Task CreateAsync_TheStoreReturnsNull_Throws()
	{
		var store = new GatedOverrideStore(null!);
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => KeyBindingService.CreateAsync(CreateCatalog(), store));
	}

	[TestMethod]
	public async Task CreateAsync_NullArguments_Throw()
	{
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => KeyBindingService.CreateAsync(null!, new RecordingOverrideStore()));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => KeyBindingService.CreateAsync(CreateCatalog(), null!));
	}

	[TestMethod]
	public async Task ApplyAsync_ASlowStore_PublishesOnlyAfterTheSaveCompletes()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);
		int changes = 0;

		service.BindingsChanged += (_, _) => changes++;

		store.HoldSaves();
		Task<KeyBindingOutcome> apply = service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);

		Assert.IsFalse(apply.IsCompleted);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
		Assert.AreEqual(0, changes);

		await store.ReleaseSaveAsync();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await apply);
		Assert.AreEqual(new KeyStroke(KeyCode.F5, KeyModifiers.None), service.GetBindings(TestCommand.Save)[0]);
		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public async Task ApplyAsync_OverlappingMutations_RunOneAtATimeAndEachSeesTheStateOfTheOneBefore()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);

		store.HoldSaves();

		Task<KeyBindingOutcome> first = service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);
		Task<KeyBindingOutcome> second = service.ApplyAsync(TestCommand.Undo, [new KeyStroke(KeyCode.F6, KeyModifiers.None)]);

		Assert.AreEqual(1, store.SaveCalls, "The second mutation waits until the first save ends.");

		await store.ReleaseSaveAsync();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await first);

		await store.ReleaseSaveAsync();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await second);
		Assert.HasCount(2, store.Snapshots);
		Assert.HasCount(1, store.Snapshots[0].Entries);
		Assert.HasCount(2, store.Snapshots[1].Entries);
	}

	[TestMethod]
	public async Task ApplyAsync_ACanceledTokenBeforeTheCall_ReturnsCanceledWithoutSaving()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);

		KeyBindingOutcome outcome = await service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.F5, KeyModifiers.None)],
			cancellationToken: new CancellationToken(canceled: true)
		);

		Assert.AreEqual(KeyBindingOutcome.Canceled, outcome);
		Assert.AreEqual(0, store.SaveCalls);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task ApplyAsync_TheTokenIsCanceledWhileAnotherMutationRuns_ReturnsCanceledAndLeavesBothStatesAlone()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);

		store.HoldSaves();
		Task<KeyBindingOutcome> first = service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);

		using var cancellation = new CancellationTokenSource();

		Task<KeyBindingOutcome> waiting = service.ApplyAsync(
			TestCommand.Undo,
			[new KeyStroke(KeyCode.F6, KeyModifiers.None)],
			cancellationToken: cancellation.Token
		);

		await cancellation.CancelAsync();

		Assert.AreEqual(KeyBindingOutcome.Canceled, await waiting);

		await store.ReleaseSaveAsync();

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await first);
		Assert.AreEqual(1, store.SaveCalls);
		Assert.AreEqual(new KeyStroke(KeyCode.Z, KeyModifiers.Control), service.GetBindings(TestCommand.Undo)[0]);
	}

	[TestMethod]
	public async Task ApplyAsync_TheStoreSeesTheTokenOfTheCallerAndItsCancellationEndsTheMutation()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides());

		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);
		int changes = 0;

		service.BindingsChanged += (_, _) => changes++;

		store.HoldSaves();

		using var cancellation = new CancellationTokenSource();

		Task<KeyBindingOutcome> apply = service.ApplyAsync(
			TestCommand.Save,
			[new KeyStroke(KeyCode.F5, KeyModifiers.None)],
			cancellationToken: cancellation.Token
		);

		Assert.AreEqual(cancellation.Token, store.LastSaveToken);

		await cancellation.CancelAsync();

		Assert.AreEqual(KeyBindingOutcome.Canceled, await apply);
		Assert.AreEqual(0, changes);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task ResetAsync_ACanceledTokenBeforeTheCall_ReturnsCanceled()
	{
		KeyBindingService service = CreateService(CreateOverrides(nameof(TestCommand.Save), ("X", (int)KeyModifiers.Control)));

		Assert.AreEqual(KeyBindingOutcome.Canceled, await service.ResetAsync(TestCommand.Save, new CancellationToken(canceled: true)));
		Assert.AreEqual(KeyBindingOutcome.Canceled, await service.ResetAllAsync(new CancellationToken(canceled: true)));
		Assert.AreEqual(new KeyStroke(KeyCode.X, KeyModifiers.Control), service.GetBindings(TestCommand.Save)[0]);
	}

	[TestMethod]
	public async Task ApplyAsync_TheStoreFaultsAfterAnEarlierMutationEnded_TheNextMutationStillRuns()
	{
		var store = new GatedOverrideStore(new KeyBindingOverrides()) { ThrowOnNextSave = true };
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), store);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)])
		);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]));
	}

	/// <summary>A store whose load and saves complete only when the test releases them.</summary>
	private sealed class GatedOverrideStore(KeyBindingOverrides loaded) : IKeyBindingOverrideStore
	{
		private readonly ConcurrentQueue<TaskCompletionSource> _heldSaves = new();

		private TaskCompletionSource? _loadGate;
		private bool _holdSaves;

		public int SaveCalls { get; private set; }

		public List<KeyBindingOverrides> Snapshots { get; } = [];

		public CancellationToken LastSaveToken { get; private set; }

		public bool ThrowOnNextSave { get; set; }

		public void HoldLoad() => _loadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		public void ReleaseLoad() => _loadGate!.SetResult();

		public void HoldSaves() => _holdSaves = true;

		public async Task ReleaseSaveAsync()
		{
			DateTime deadline = DateTime.UtcNow.AddSeconds(5);

			TaskCompletionSource? gate;

			while (!_heldSaves.TryDequeue(out gate))
			{
				Assert.IsLessThan(deadline, DateTime.UtcNow, "No save is waiting to be released.");
				await Task.Delay(1);
			}

			gate.SetResult();
		}

		public async Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
		{
			if (_loadGate is not null)
				await _loadGate.Task.WaitAsync(cancellationToken);

			return loaded;
		}

		public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
		{
			SaveCalls++;
			LastSaveToken = cancellationToken;

			if (ThrowOnNextSave)
			{
				ThrowOnNextSave = false;
				throw new InvalidOperationException("store failed");
			}

			if (_holdSaves)
			{
				var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				_heldSaves.Enqueue(gate);

				await gate.Task.WaitAsync(cancellationToken);
			}

			Snapshots.Add(snapshot);

			return true;
		}
	}
}
