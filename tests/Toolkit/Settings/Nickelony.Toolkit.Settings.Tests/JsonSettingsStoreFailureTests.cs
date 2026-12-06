using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the outcomes that tell a host how to react: a file that cannot be read now beside one whose content is no document,
/// and a write that may or may not have taken effect beside one that did not.
/// </summary>
[TestClass]
public sealed class JsonSettingsStoreFailureTests
{
	private const int GenericIOFailure = unchecked((int)0x80131620);

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static AtomicFileWriter CreateWriterWhosePublishFails() =>
		new(new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new IOException("The disk is full.", GenericIOFailure) });

	private static JsonSettingsStore<FakeSettings> CreateStore(string path, AtomicFileWriter? writer = null)
	{
		return new(
			filePath: path,
			typeInfo: FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize: null,
			options: null,
			writer: writer ?? new AtomicFileWriter()
		);
	}

	private static JsonSettingsStore<FakeEvolvingSettings> CreateMergingStore(string path, AtomicFileWriter writer)
	{
		return new(
			filePath: path,
			typeInfo: FakeEvolvingSettings.TypeInfo,
			createDefaults: static () => new FakeEvolvingSettings(),
			normalize: null,
			options: new JsonSettingsStoreOptions { ConflictPolicy = JsonSettingsConflictPolicy.Merge },
			writer
		);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileThatCannotBeOpened_FailsWithTheExceptionAndRefusesSavesUntilALoadReadsTheFile()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		// A folder in the place of the file cannot be opened as a file, which is no fault of the content.
		Directory.CreateDirectory(path);

		JsonSettingsStore<FakeSettings> store = CreateStore(path);
		JsonSettingsLoadResult<FakeSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Failed, load.Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(load.Exception);
		Assert.AreEqual(load.RejectionReason, store.RejectionReason);
		Assert.IsNotNull(load.RejectionReason);
		Assert.AreEqual("default", load.Value.Name);

		Assert.AreEqual(JsonSettingsSaveOutcome.Rejected, (await store.SaveAsync(new FakeSettings { Name = "new" }, Token)).Outcome);

		Directory.Delete(path);

		JsonSettingsLoadResult<FakeSettings> reload = await store.ReloadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Missing, reload.Outcome);
		Assert.IsNull(store.RejectionReason);
		Assert.AreEqual(JsonSettingsSaveOutcome.Saved, (await store.SaveAsync(new FakeSettings { Name = "new" }, Token)).Outcome);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileAnotherProgramHolds_FailsWithAnIOExceptionAndALaterLoadReadsItOnceItIsFree()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"held","Size":3}""", Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path);
		JsonSettingsLoadResult<FakeSettings> failed;

		using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
			failed = await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Failed, failed.Outcome);
		Assert.IsInstanceOfType<IOException>(failed.Exception);
		Assert.IsNotNull(store.RejectionReason);

		JsonSettingsLoadResult<FakeSettings> read = await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Read, read.Outcome);
		Assert.AreEqual("held", read.Value.Name);
		Assert.IsNull(store.RejectionReason);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFileContentThatNoDocumentCanBeReadFrom_StaysRejectedAndNotFailed()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);

		JsonSettingsLoadResult<FakeSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Rejected, load.Outcome);
	}

	[TestMethod]
	public async Task LoadAsync_OfAFilePastTheBoundOfTheStore_IsRejectedBecauseItsContentIsNoDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		using (FileStream stream = File.Create(path))
			stream.SetLength(64L * 1024 * 1024 + 1);

		JsonSettingsLoadResult<FakeSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Rejected, load.Outcome);
		Assert.IsInstanceOfType<InvalidDataException>(load.Exception, "A rejected load never carries an I/O exception, which only a failed load does.");
	}

	[TestMethod]
	public async Task SaveAsync_WhenTheFinalReplaceRaisesAnErrorOfUnknownEffect_ReportsPublishStateUnknownAndKeepsTheOldDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await CreateStore(path).SaveAsync(new FakeSettings { Name = "first" }, Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path, CreateWriterWhosePublishFails());
		await store.LoadAsync(Token);

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.PublishStateUnknown, saved.Outcome);
		Assert.AreEqual("The disk is full.", saved.Exception?.Message);
		Assert.AreEqual("first", store.Current.Name, "The store keeps the old document.");
		Assert.IsNull(store.RejectionReason);
	}

	[TestMethod]
	public async Task SaveAsync_AfterPublishStateUnknownWhenTheFileDidChange_EndsAsAConflict()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await CreateStore(path).SaveAsync(new FakeSettings { Name = "first" }, Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path, CreateWriterWhosePublishFails());
		await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.PublishStateUnknown, (await store.SaveAsync(new FakeSettings { Name = "second" }, Token)).Outcome);

		// The replace took effect after all, which the store learns from its next save.
		await File.WriteAllTextAsync(path, """{"Name":"second","Size":10}""", Token);

		JsonSettingsSaveResult next = await store.SaveAsync(new FakeSettings { Name = "third" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, next.Outcome);
		Assert.AreEqual("second", store.Current.Name, "The conflict reloaded the file.");
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheFinalReplaceRaisesAnErrorOfUnknownEffect_ReportsPublishStateUnknown()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await CreateStore(path).SaveAsync(new FakeSettings { Name = "first" }, Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path, CreateWriterWhosePublishFails());
		await store.LoadAsync(Token);

		JsonSettingsSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				settings.Name = "second";
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonSettingsSaveOutcome.PublishStateUnknown, updated.Outcome);
		Assert.AreEqual("first", store.Current.Name);
	}

	[TestMethod]
	public async Task SaveAsync_OfAMergeWhoseFinalReplaceRaisesAnErrorOfUnknownEffect_ReportsPublishStateUnknownAndKeepsTheOldDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await CreateMergingStore(path, new AtomicFileWriter()).SaveAsync(new FakeEvolvingSettings { Name = "first" }, Token);

		JsonSettingsStore<FakeEvolvingSettings> store = CreateMergingStore(path, CreateWriterWhosePublishFails());
		await store.LoadAsync(Token);

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeEvolvingSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.PublishStateUnknown, saved.Outcome);
		Assert.AreEqual("The disk is full.", saved.Exception?.Message);
		Assert.AreEqual("first", store.Current.Name);
	}

	[TestMethod]
	public async Task SaveAsync_WhenTheWriteFailsBeforeTheFileChanged_StillReportsFailed()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await CreateStore(path).SaveAsync(new FakeSettings { Name = "first" }, Token);

		var denied = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new UnauthorizedAccessException("The file is read only.") }
		);

		JsonSettingsStore<FakeSettings> store = CreateStore(path, denied);
		await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Failed, (await store.SaveAsync(new FakeSettings { Name = "second" }, Token)).Outcome);
	}
}
