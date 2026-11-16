using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the thread that raises <see cref="IKeyBindingService.BindingsChanged"/> over a store that completes
/// on the thread pool.
/// </summary>
public partial class KeyBindingServiceTests
{
	[TestMethod]
	public async Task ApplyAsync_WithoutADispatcherOverAPoolStore_RaisesOnAThreadOfThePool()
	{
		using var dispatcher = new DedicatedThreadDispatcher("Key bindings UI");
		KeyBindingService service = await KeyBindingService.CreateAsync(CreateCatalog(), new PoolOverrideStore());
		var raisedOnTheDispatcher = new List<bool>();

		service.BindingsChanged += (_, _) => raisedOnTheDispatcher.Add(dispatcher.CheckAccess());

		await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);

		Assert.AreSequenceEqual([false], raisedOnTheDispatcher);
	}

	[TestMethod]
	public async Task ApplyAsync_WithADispatcherOverAPoolStore_RaisesOnTheDispatcherThreadForEveryMutation()
	{
		using var dispatcher = new DedicatedThreadDispatcher("Key bindings UI");

		KeyBindingService service = await KeyBindingService.CreateAsync(
			CreateCatalog(),
			new PoolOverrideStore(),
			new KeyBindingServiceOptions { Dispatcher = dispatcher }
		);

		var raisedOnTheDispatcher = new List<bool>();

		service.BindingsChanged += (_, _) => raisedOnTheDispatcher.Add(dispatcher.CheckAccess());

		await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);
		await service.ResetAsync(TestCommand.Save);
		await service.ApplyAsync(TestCommand.Undo, [new KeyStroke(KeyCode.F6, KeyModifiers.None)]);
		await service.ResetAllAsync();
		await dispatcher.InvokeAsync(static () => { });

		Assert.AreSequenceEqual([true, true, true, true], raisedOnTheDispatcher);
	}

	[TestMethod]
	public async Task ReloadAsync_WithADispatcherOverAPoolStore_RaisesOnTheDispatcherThread()
	{
		using var dispatcher = new DedicatedThreadDispatcher("Key bindings UI");

		KeyBindingService service = await KeyBindingService.CreateAsync(
			CreateCatalog(),
			new PoolOverrideStore(),
			new KeyBindingServiceOptions { Dispatcher = dispatcher }
		);

		var raisedOnTheDispatcher = new List<bool>();

		service.BindingsChanged += (_, _) => raisedOnTheDispatcher.Add(dispatcher.CheckAccess());

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ReloadAsync());
		await dispatcher.InvokeAsync(static () => { });

		Assert.AreSequenceEqual([true], raisedOnTheDispatcher);
	}

	[TestMethod]
	public async Task ApplyAsync_WithADispatcher_PublishesTheBindingsBeforeTheHandlerRuns()
	{
		using var dispatcher = new DedicatedThreadDispatcher("Key bindings UI");

		KeyBindingService service = await KeyBindingService.CreateAsync(
			CreateCatalog(),
			new PoolOverrideStore(),
			new KeyBindingServiceOptions { Dispatcher = dispatcher }
		);

		var seenByTheHandler = new List<KeyChord>();

		service.BindingsChanged += (_, _) => seenByTheHandler.AddRange(service.GetBindings(TestCommand.Save));

		await service.ApplyAsync(TestCommand.Save, [new KeyStroke(KeyCode.F5, KeyModifiers.None)]);
		await dispatcher.InvokeAsync(static () => { });

		Assert.AreSequenceEqual([new KeyChord(new KeyStroke(KeyCode.F5, KeyModifiers.None))], seenByTheHandler);
	}

	/// <summary>
	/// A store whose load and saves complete on a thread of the pool, as the JSON store of the settings package does.
	/// </summary>
	private sealed class PoolOverrideStore : IKeyBindingOverrideStore
	{
		public async Task<KeyBindingOverrides> LoadAsync(CancellationToken cancellationToken)
		{
			await Task.Delay(1, cancellationToken).ConfigureAwait(false);
			return new KeyBindingOverrides();
		}

		public async Task<bool> SaveAsync(KeyBindingOverrides snapshot, CancellationToken cancellationToken)
		{
			await Task.Delay(1, cancellationToken).ConfigureAwait(false);
			return true;
		}
	}
}
