using System.Text;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the settings store: the round trip, the defaults, the rejected-file rule, the normalize step,
/// the reload and a failed save.
/// </summary>
[TestClass]
public sealed class JsonDocumentStoreTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonDocumentStore<FakeSettings> CreateStore(
		string path,
		Func<FakeSettings, FakeSettings>? normalize = null,
		JsonDocumentStoreOptions? options = null,
		AtomicFileWriter? writer = null
	)
	{
		return new(
			filePath: path,
			typeInfo: FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize,
			options,
			writer: writer ?? new AtomicFileWriter()
		);
	}

	[TestMethod]
	public async Task SaveAsync_ThenLoadAsyncInAnotherStore_RoundTripsTheDocument()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		JsonDocumentSaveResult saved = await CreateStore(path).SaveAsync(new FakeSettings { Name = "tomb", Size = 42 }, Token);

		JsonDocumentLoadResult<FakeSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.IsNull(load.RejectionReason);
		Assert.AreEqual("tomb", load.Value.Name);
		Assert.AreEqual(42, load.Value.Size);
	}

	[TestMethod]
	public void Load_OfAMissingFile_ReportsMissingAndHoldsTheDefaults()
	{
		using var temp = new TemporaryDirectory();
		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));

		JsonDocumentLoadResult<FakeSettings> load = store.Load();

		Assert.AreEqual(JsonDocumentLoadOutcome.Missing, load.Outcome);
		Assert.AreEqual("default", store.Current.Name);
		Assert.IsNull(store.RejectionReason);
	}

	[TestMethod]
	public void Current_BeforeAnyLoad_IsTheNormalizedDefaults()
	{
		using var temp = new TemporaryDirectory();

		var store = new JsonDocumentStore<FakeSettings>(
			filePath: temp.GetFilePath("settings.json"),
			typeInfo: FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings { Size = 500 },
			normalize: FakeSettings.Clamp
		);

		Assert.AreEqual(100, store.Current.Size);
	}

	[TestMethod]
	public async Task LoadAsync_AppliesTheNormalizeStepToWhatTheFileHolds()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"x","Size":9000}""", Token);

		JsonDocumentLoadResult<FakeSettings> load = await CreateStore(path, FakeSettings.Clamp).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual(100, load.Value.Size);
	}

	[TestMethod]
	public async Task SaveAsync_AppliesTheNormalizeStepToTheDocumentItWrites()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path, FakeSettings.Clamp);

		await store.SaveAsync(new FakeSettings { Size = -5 }, Token);

		Assert.AreEqual(1, store.Current.Size);
		Assert.Contains("\"Size\": 1", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	[DataRow("{ not json", "invalid")]
	[DataRow("null", "null")]
	[DataRow("[1, 2]", "could not be converted")]
	[DataRow("""{"Size":"large"}""", "could not be converted")]
	public async Task LoadAsync_OfAFileThatIsNoDocument_RejectsItWithAReasonAndHoldsTheDefaults(string json, string reasonPart)
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, json, Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		JsonDocumentLoadResult<FakeSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Rejected, load.Outcome);
		Assert.IsTrue(load.RejectionReason!.Contains(reasonPart, StringComparison.OrdinalIgnoreCase), load.RejectionReason);
		Assert.AreEqual(load.RejectionReason, store.RejectionReason);
		Assert.AreEqual("default", store.Current.Name);
	}

	[TestMethod]
	public async Task SaveAsync_OverARejectedFile_WritesNothingAndKeepsTheFileByteForByte()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		byte[] original = Encoding.UTF8.GetBytes("{ a hand edit with a mistake, \r\n  \"Size\": }");

		await File.WriteAllBytesAsync(path, original, Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		await store.LoadAsync(Token);

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "overwrite" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, saved.Outcome);
		Assert.AreEqual(store.RejectionReason, saved.RejectionReason);

		Assert.AreSequenceEqual(original, await File.ReadAllBytesAsync(path, Token));
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
	}

	[TestMethod]
	public async Task SaveAsync_BeforeAnyLoad_StillRefusesToOverwriteARejectedFile()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings(), Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, saved.Outcome);
		Assert.AreEqual("{ not json", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task ReloadAsync_AfterTheUserFixesARejectedFile_ReadsItAndAcceptsSaves()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		await store.LoadAsync(Token);

		await File.WriteAllTextAsync(path, """{"Name":"fixed"}""", Token);

		JsonDocumentLoadResult<FakeSettings> reload = await store.ReloadAsync(Token);
		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "after" }, Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, reload.Outcome);
		Assert.IsNull(store.RejectionReason);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
	}

	[TestMethod]
	public async Task ReloadAsync_AfterTheUserRemovesARejectedFile_ReportsMissingAndAcceptsSaves()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, "{ not json", Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		await store.LoadAsync(Token);

		File.Delete(path);
		JsonDocumentLoadResult<FakeSettings> reload = await store.ReloadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Missing, reload.Outcome);
		Assert.IsNull(store.RejectionReason);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, (await store.SaveAsync(new FakeSettings(), Token)).Outcome);
	}

	[TestMethod]
	public async Task Reject_BecauseTheHostRefusedTheContent_RefusesSavesUntilTheNextLoad()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"valid json"}""", Token);
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		await store.LoadAsync(Token);

		store.Reject("Two commands share one key chord.");
		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings(), Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, saved.Outcome);
		Assert.AreEqual("Two commands share one key chord.", saved.RejectionReason);
		Assert.AreEqual("""{"Name":"valid json"}""", await File.ReadAllTextAsync(path, Token));

		await store.LoadAsync(Token);

		Assert.IsNull(store.RejectionReason);
	}

	[TestMethod]
	public async Task SaveAsync_WhenThePublishFails_KeepsTheOldFileWholeAndTheOldDocument()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		byte[] before = await File.ReadAllBytesAsync(path, Token);

		var crashing = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new UnauthorizedAccessException("The process ended before the publish.") }
		);

		JsonDocumentStore<FakeSettings> crashed = CreateStore(path, writer: crashing);
		await crashed.LoadAsync(Token);
		JsonDocumentSaveResult saved = await crashed.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Failed, saved.Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(saved.Exception);
		Assert.AreEqual("first", crashed.Current.Name);

		Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(path, Token));

		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));
		Assert.AreEqual("first", (await CreateStore(path).LoadAsync(Token)).Value.Name);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAValidHandEdit_WritesNothingReloadsTheEditAndReportsAConflict()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);

		const string handEdit = """{"Name":"edited by hand","Size":7}""";
		await File.WriteAllTextAsync(path, handEdit, Token);

		List<JsonDocumentLoadResult<FakeSettings>> changes = [];
		store.Changed += (object? _, ChangedEventArgs<FakeSettings> e) => changes.Add(e.Load);

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNull(saved.RejectionReason);
		Assert.AreEqual(handEdit, await File.ReadAllTextAsync(path, Token), "The hand edit stays.");
		Assert.AreEqual("edited by hand", store.Current.Name, "The store holds what the file holds.");
		Assert.HasCount(1, changes);
		Assert.AreEqual("edited by hand", changes[0].Value.Name);
		Assert.IsEmpty(Directory.GetFiles(temp.Path, "*.tmp"));

		JsonDocumentSaveResult retried = await store.SaveAsync(new FakeSettings { Name = "second", Size = store.Current.Size }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, retried.Outcome);
		Assert.AreEqual("second", (await CreateStore(path).LoadAsync(Token)).Value.Name);
	}

	[TestMethod]
	public async Task SaveAsync_AfterABrokenHandEdit_KeepsTheFileRejectsItAndReportsAConflictWithTheReason()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllTextAsync(path, "{ a hand edit with a mistake", Token);

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, saved.Outcome);
		Assert.IsNotNull(saved.RejectionReason);
		Assert.AreEqual(saved.RejectionReason, store.RejectionReason);
		Assert.AreEqual("{ a hand edit with a mistake", await File.ReadAllTextAsync(path, Token));

		JsonDocumentSaveResult next = await store.SaveAsync(new FakeSettings { Name = "third" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, next.Outcome, "The rejected file is protected from then on.");
		Assert.AreEqual("{ a hand edit with a mistake", await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task SaveAsync_AfterTheFileWasDeletedOrCreatedMeanwhile_ReportsAConflict()
	{
		using var temp = new TemporaryDirectory();

		string deletedPath = temp.GetFilePath("deleted.json");
		JsonDocumentStore<FakeSettings> deleted = CreateStore(deletedPath);

		await deleted.SaveAsync(new FakeSettings { Name = "first" }, Token);
		File.Delete(deletedPath);

		string createdPath = temp.GetFilePath("created.json");
		JsonDocumentStore<FakeSettings> created = CreateStore(createdPath);

		await created.LoadAsync(Token);
		await File.WriteAllTextAsync(createdPath, """{"Name":"made by hand"}""", Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, (await deleted.SaveAsync(new FakeSettings(), Token)).Outcome);
		Assert.IsFalse(File.Exists(deletedPath));
		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, (await created.SaveAsync(new FakeSettings(), Token)).Outcome);
		Assert.AreEqual("""{"Name":"made by hand"}""", await File.ReadAllTextAsync(createdPath, Token));
	}

	[TestMethod]
	public async Task SaveAsync_AfterTheFileWasRewrittenWithTheSameBytes_StillSaves()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllBytesAsync(path, await File.ReadAllBytesAsync(path, Token), Token);

		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
	}

	[TestMethod]
	public async Task SaveAsync_AfterAHandEdit_RaisesChangedAfterTheStoreIsFreeSoAHandlerCanSaveAgain()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllTextAsync(path, """{"Name":"edited by hand"}""", Token);

		JsonDocumentSaveResult? fromHandler = null;

		store.Changed += (_, e) => fromHandler = store.Save(new FakeSettings { Name = e.Load.Value.Name + " and merged" });

		await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, fromHandler?.Outcome);
		Assert.AreEqual("edited by hand and merged", (await CreateStore(path).LoadAsync(Token)).Value.Name);
	}

	[TestMethod]
	public async Task SaveAsync_ToAFolderThatDoesNotExist_CreatesTheFolder()
	{
		using var temp = new TemporaryDirectory();
		string path = Path.Combine(path1: temp.Path, path2: "nested", path3: "deeper", path4: "settings.json");

		JsonDocumentSaveResult saved = await CreateStore(path).SaveAsync(new FakeSettings(), Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.IsTrue(File.Exists(path));
	}

	[TestMethod]
	public async Task SaveAsync_WithATokenCanceledBeforeTheCall_ReportsCanceledAndWritesNothing()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonDocumentSaveResult saved = await CreateStore(path).SaveAsync(new FakeSettings(), canceled.Token);

		Assert.AreEqual(JsonDocumentSaveOutcome.Canceled, saved.Outcome);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task LoadAsync_WithATokenCanceledBeforeTheCall_ReportsCanceledAndKeepsTheCurrentDocument()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "kept" }, Token);
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonDocumentLoadResult<FakeSettings> load = await store.LoadAsync(canceled.Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Canceled, load.Outcome);
		Assert.AreEqual("kept", store.Current.Name);
	}

	[TestMethod]
	public async Task ReloadAsync_RaisesChangedWithTheLoad_AndSaveRaisesNothing()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		List<JsonDocumentLoadResult<FakeSettings>> changes = [];

		store.Changed += (_, e) => changes.Add(e.Load);

		await store.SaveAsync(new FakeSettings { Name = "saved" }, Token);
		Assert.IsEmpty(changes);

		await File.WriteAllTextAsync(path, """{"Name":"edited by hand"}""", Token);
		await store.ReloadAsync(Token);

		Assert.HasCount(1, changes);
		Assert.AreEqual(JsonDocumentLoadOutcome.Read, changes[0].Outcome);
		Assert.AreEqual("edited by hand", changes[0].Value.Name);
		Assert.AreEqual("edited by hand", store.Current.Name);
	}

	[TestMethod]
	public async Task ReloadAsync_WithADispatcher_PostsTheChangedEvent()
	{
		using var temp = new TemporaryDirectory();

		var dispatcher = new RecordingUiDispatcher();

		JsonDocumentStore<FakeSettings> store = CreateStore(
			temp.GetFilePath("settings.json"),
			options: new JsonDocumentStoreOptions { Dispatcher = dispatcher }
		);

		int raised = 0;

		store.Changed += (_, _) => raised++;

		await store.ReloadAsync(Token);

		Assert.AreEqual(1, dispatcher.PostCount);
		Assert.AreEqual(1, raised);
	}

	[TestMethod]
	public async Task ReloadAsync_WithACanceledToken_RaisesNothing()
	{
		using var temp = new TemporaryDirectory();

		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));
		int raised = 0;

		store.Changed += (_, _) => raised++;
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		JsonDocumentLoadResult<FakeSettings> load = await store.ReloadAsync(canceled.Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Canceled, load.Outcome);
		Assert.AreEqual(0, raised);
	}

	[TestMethod]
	public async Task SaveAsync_FromTwoCallersAtOnce_LeavesOneCompleteDocument()
	{
		using var temp = new TemporaryDirectory();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await Task.WhenAll(Enumerable.Range(0, 20).Select(i => store.SaveAsync(new FakeSettings { Name = $"writer-{i}", Size = i + 1 }, Token)));

		JsonDocumentLoadResult<FakeSettings> load = await CreateStore(path).LoadAsync(Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual(store.Current.Name, load.Value.Name);
	}

	[TestMethod]
	[DataRow(JsonDocumentConflictPolicy.Refuse)]
	[DataRow(JsonDocumentConflictPolicy.Merge)]
	public async Task SaveAsync_OverAFileWithComments_WritesTheFormOfTheDocumentAndDropsTheComments(JsonDocumentConflictPolicy policy)
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		await File.WriteAllTextAsync(
			path,

			"""
			{
			  // the font the user picked
			  "Name": "x",
			  "Size": 12
			}
			""",

			Token
		);

		var store = new JsonDocumentStore<FakeSettings>(
			filePath: path,
			typeInfo: FakeSettings.CommentedTypeInfo,
			createDefaults: static () => new FakeSettings(),
			options: new JsonDocumentStoreOptions { ConflictPolicy = policy }
		);

		JsonDocumentLoadResult<FakeSettings> load = await store.LoadAsync(Token);
		JsonDocumentSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "x", Size = 14 }, Token);

		Assert.AreEqual(JsonDocumentLoadOutcome.Read, load.Outcome);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.DoesNotContain("//", await File.ReadAllTextAsync(path, Token));
		Assert.AreEqual(14, (await CreateStore(path).LoadAsync(Token)).Value.Size);
	}

	[TestMethod]
	public void Constructor_WithABlankPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => CreateStore(" "));

	[TestMethod]
	public void Constructor_WithoutTheTypeInfoOrTheDefaults_Throws()
	{
		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("settings.json");

		Assert.ThrowsExactly<ArgumentNullException>(() => new JsonDocumentStore<FakeSettings>(path, null!, static () => new FakeSettings()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new JsonDocumentStore<FakeSettings>(path, FakeSettings.TypeInfo, null!));
	}

	[TestMethod]
	public void Reject_WithABlankReason_Throws()
	{
		using var temp = new TemporaryDirectory();
		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));

		Assert.ThrowsExactly<ArgumentException>(() => store.Reject(" "));
	}
}
