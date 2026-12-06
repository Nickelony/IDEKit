using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the rule of the <c>Changed</c> event: a handler that throws neither reaches the caller of the load or the save, nor
/// the dispatcher, nor keeps the later handlers from running, and its fault goes to the reporter of the store.
/// </summary>
[TestClass]
public sealed class JsonSettingsStoreChangedTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonSettingsStore<FakeSettings> CreateStore(string path, Action<Exception>? reportFault, JsonSettingsStoreOptions? options = null)
	{
		return new(
			path,
			FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize: null,
			options,
			reportFault
		);
	}

	[TestMethod]
	public async Task ReloadAsync_AHandlerThatThrows_DoesNotReachTheCallerAndTheLaterHandlersStillRun()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		List<Exception> faults = [];

		JsonSettingsStore<FakeSettings> store = CreateStore(path, faults.Add);
		InvalidOperationException failure = new("The handler failed.");
		int later = 0;

		store.Changed += (_, _) => throw failure;
		store.Changed += (_, _) => later++;

		JsonSettingsLoadResult<FakeSettings> load = await store.ReloadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Missing, load.Outcome);
		Assert.AreEqual(1, later);
		Assert.AreSame(failure, Assert.ContainsSingle(faults));
	}

	[TestMethod]
	public void Reload_AHandlerThatThrowsAndNoReporter_DropsTheFault()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"), reportFault: null);

		store.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		Assert.AreEqual(JsonSettingsLoadOutcome.Missing, store.Reload().Outcome);
	}

	[TestMethod]
	public async Task LoadAsync_RaisesNoChanged_WhileReloadAsyncDoes()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"from file"}""", Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path, reportFault: null);
		int raised = 0;

		store.Changed += (_, _) => raised++;

		await store.LoadAsync(Token);

		Assert.AreEqual(0, raised, "A load replaces the current document and announces nothing.");

		await store.ReloadAsync(Token);

		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task ReloadAsync_WithATokenCanceledBeforeTheCall_RaisesNothingAndKeepsTheCurrentDocument()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"), reportFault: null);
		FakeSettings before = store.Current;
		int raised = 0;

		store.Changed += (_, _) => raised++;

		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonSettingsLoadResult<FakeSettings> load = await store.ReloadAsync(canceled.Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Canceled, load.Outcome);
		Assert.AreSame(before, store.Current);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public void Reload_AReporterThatThrows_DoesNotReachTheCaller()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(
			temp.GetFilePath("settings.json"),
			reportFault: _ => throw new InvalidOperationException("The reporter failed.")
		);

		store.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		Assert.AreEqual(JsonSettingsLoadOutcome.Missing, store.Reload().Outcome);
	}

	[TestMethod]
	public async Task SaveAsync_AHandlerThatThrowsAfterAConflict_DoesNotReachTheCallerOfTheSave()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		List<Exception> faults = [];

		JsonSettingsStore<FakeSettings> store = CreateStore(path, faults.Add);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllTextAsync(path, """{"Name":"edited by hand","Size":7}""", Token);

		store.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.AreEqual("edited by hand", store.Current.Name);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public async Task UpdateAsync_AHandlerThatThrowsAfterAConflict_DoesNotReachTheCallerOfTheUpdate()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		List<Exception> faults = [];

		JsonSettingsStore<FakeSettings> store = CreateStore(path, faults.Add);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllTextAsync(path, """{"Name":"edited by hand","Size":7}""", Token);

		store.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");

		JsonSettingsSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				settings.Name = "second";
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, updated.Outcome);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public async Task ReloadAsync_WithADispatcher_PostsTheEventAndContainsAHandlerThatThrows()
	{
		using var temp = new TemporaryFolder();

		List<Exception> faults = [];
		var dispatcher = new RecordingUiDispatcher();

		JsonSettingsStore<FakeSettings> store = CreateStore(
			temp.GetFilePath("settings.json"),
			faults.Add,
			new JsonSettingsStoreOptions { Dispatcher = dispatcher }
		);

		int later = 0;

		store.Changed += (_, _) => throw new InvalidOperationException("The handler failed.");
		store.Changed += (_, _) => later++;

		_ = await store.ReloadAsync(Token);

		Assert.AreEqual(1, dispatcher.PostCount);
		Assert.AreEqual(1, later);
		Assert.HasCount(1, faults);
	}
}
