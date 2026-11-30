using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the update of the document under the gate of the store: concurrent updates, a failing update function,
/// cancellation, the rejected file, a conflict and the merge policy.
/// </summary>
[TestClass]
public sealed class JsonDocumentStoreUpdateTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonDocumentStore<FakeSettings> CreateStore(
		string path,
		JsonDocumentStoreOptions? options = null,
		AtomicFileWriter? writer = null
	)
	{
		return new(
			path,
			FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize: null,
			options,
			writer: writer ?? new AtomicFileWriter()
		);
	}

	[TestMethod]
	public async Task UpdateAsync_FromManyTasksAtOnce_LosesNoChange()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		const int count = 40;

		await store.SaveAsync(new FakeSettings { Name = string.Empty, Size = 0 }, Token);

		JsonDocumentSaveResult[] results = await Task.WhenAll(
			Enumerable
				.Range(0, count)
				.Select(index =>
					Task.Run(
						() =>
							store.UpdateAsync(
								settings =>
								{
									settings.Size++;
									settings.Name += $"[{index}]";
									return settings;
								},
								Token
							),

						Token
					)
				)
		);

		FakeSettings reloaded = (await CreateStore(path).LoadAsync(Token)).Value;

		Assert.IsTrue(results.All(result => result.Outcome is JsonDocumentSaveOutcome.Saved));
		Assert.AreEqual(count, reloaded.Size);
		Assert.AreEqual(count, store.Current.Size);

		foreach (int index in Enumerable.Range(0, count))
			Assert.Contains($"[{index}]", reloaded.Name);
	}

	[TestMethod]
	public async Task UpdateAsync_OnAStoreThatNeverLoaded_LoadsFirstAndUpdatesTheFileContent()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"from the file","Size":7}""", Token);

		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		JsonDocumentSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				settings.Size++;
				return settings;
			},
			Token
		);

		FakeSettings reloaded = (await CreateStore(path).LoadAsync(Token)).Value;

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, updated.Outcome);
		Assert.AreEqual("from the file", reloaded.Name);
		Assert.AreEqual(8, reloaded.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_OfAMissingFile_CreatesItFromTheDefaults()
	{
		using var temp = new TemporaryFolder();

		string path = Path.Combine(temp.Path, "nested", "settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		JsonDocumentSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				settings.Name = "created";
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, updated.Outcome);
		Assert.AreEqual("created", (await CreateStore(path).LoadAsync(Token)).Value.Name);
		Assert.AreEqual(10, store.Current.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_AppliesTheNormalizeStepToTheResult()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		var store = new JsonDocumentStore<FakeSettings>(
			path,
			FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize: FakeSettings.Clamp
		);

		await store.UpdateAsync(
			settings =>
			{
				settings.Size = 5000;
				return settings;
			},
			Token
		);

		Assert.AreEqual(100, store.Current.Size);
		Assert.AreEqual(100, (await CreateStore(path).LoadAsync(Token)).Value.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheUpdateThrows_PropagatesWritesNothingAndKeepsTheDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first", Size = 3 }, Token);
		byte[] before = await File.ReadAllBytesAsync(path, Token);

		InvalidOperationException thrown = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			store.UpdateAsync(
				settings =>
				{
					settings.Name = "half changed";
					settings.Size = 99;

					throw new InvalidOperationException("The update failed.");
				},
				Token
			)
		);

		Assert.AreEqual("The update failed.", thrown.Message);
		Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(path, Token));
		Assert.AreEqual("first", store.Current.Name);
		Assert.AreEqual(3, store.Current.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_AfterAnUpdateThrew_StillRunsTheNextUpdate()
	{
		using var temp = new TemporaryFolder();

		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			store.UpdateAsync(static _ => throw new InvalidOperationException("The update failed."), Token)
		);

		JsonDocumentSaveResult next = await store.UpdateAsync(
			settings =>
			{
				settings.Name = "next";
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, next.Outcome);
		Assert.AreEqual("next", store.Current.Name);
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheUpdateReturnsNull_ThrowsAndWritesNothing()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => store.UpdateAsync(static _ => null!, Token));

		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task UpdateAsync_WithANullUpdate_ThrowsArgumentNullException()
	{
		using var temp = new TemporaryFolder();
		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => store.UpdateAsync(null!, Token));
	}

	[TestMethod]
	public async Task UpdateAsync_WithATokenCanceledBeforeTheCall_ReportsCanceledWithoutRunningTheUpdate()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();
		bool ran = false;

		JsonDocumentSaveResult updated = await CreateStore(path)
			.UpdateAsync(
				settings =>
				{
					ran = true;
					return settings;
				},
				canceled.Token
			);

		Assert.AreEqual(JsonDocumentSaveOutcome.Canceled, updated.Outcome);
		Assert.IsFalse(ran);
		Assert.IsFalse(File.Exists(path));
	}

	[TestMethod]
	public async Task UpdateAsync_CanceledWhileWaitingForTheGate_WritesNothingAndKeepsTheOtherUpdate()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();
		using var canceling = new CancellationTokenSource();
		bool waitingUpdateRan = false;

		Task<JsonDocumentSaveResult> holder = Task.Run(
			() =>
				store.UpdateAsync(
					settings =>
					{
						entered.Set();
						release.Wait(Token);

						settings.Name = "holder";
						return settings;
					},
					Token
				),

			Token
		);

		entered.Wait(Token);

		Task<JsonDocumentSaveResult> waiting = store.UpdateAsync(
			settings =>
			{
				waitingUpdateRan = true;
				settings.Name = "waiting";
				return settings;
			},
			canceling.Token
		);

		await canceling.CancelAsync();
		JsonDocumentSaveResult canceled = await waiting;

		release.Set();
		JsonDocumentSaveResult held = await holder;

		Assert.AreEqual(JsonDocumentSaveOutcome.Canceled, canceled.Outcome);
		Assert.IsFalse(waitingUpdateRan);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, held.Outcome);
		Assert.AreEqual("holder", (await CreateStore(path).LoadAsync(Token)).Value.Name);
	}

	[TestMethod]
	public async Task UpdateAsync_OnARejectedFile_ReportsRejectedWithoutRunningTheUpdate()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		const string broken = """{"Name": """;
		await File.WriteAllTextAsync(path, broken, Token);

		JsonDocumentStore<FakeSettings> store = CreateStore(path);
		bool ran = false;

		JsonDocumentSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				ran = true;
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Rejected, updated.Outcome);
		Assert.IsNotNull(updated.RejectionReason);
		Assert.IsFalse(ran);
		Assert.AreEqual(broken, await File.ReadAllTextAsync(path, Token));
	}

	[TestMethod]
	public async Task UpdateAsync_AfterAHandEdit_ReportsAConflictThenAppliesTheNextUpdateToTheReloadedDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first", Size = 1 }, Token);

		const string handEdit = """{"Name":"edited by hand","Size":7}""";
		await File.WriteAllTextAsync(path, handEdit, Token);

		List<JsonDocumentLoadResult<FakeSettings>> changes = [];
		store.Changed += (_, e) => changes.Add(e.Load);

		JsonDocumentSaveResult conflicted = await store.UpdateAsync(
			settings =>
			{
				settings.Size++;
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Conflict, conflicted.Outcome);
		Assert.AreEqual(handEdit, await File.ReadAllTextAsync(path, Token));
		Assert.HasCount(1, changes);
		Assert.AreEqual("edited by hand", store.Current.Name);

		JsonDocumentSaveResult again = await store.UpdateAsync(
			settings =>
			{
				settings.Size++;
				return settings;
			},
			Token
		);

		FakeSettings reloaded = (await CreateStore(path).LoadAsync(Token)).Value;

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, again.Outcome);
		Assert.AreEqual("edited by hand", reloaded.Name);
		Assert.AreEqual(8, reloaded.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_UnderTheMergePolicy_MergesWithAnotherStoresChange()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		var options = new JsonDocumentStoreOptions { ConflictPolicy = JsonDocumentConflictPolicy.Merge };
		JsonDocumentStore<FakeSettings> first = CreateStore(path, options);
		JsonDocumentStore<FakeSettings> second = CreateStore(path, options);

		await first.SaveAsync(new FakeSettings { Name = "one", Size = 1 }, Token);
		await second.LoadAsync(Token);

		await first.UpdateAsync(
			settings =>
			{
				settings.Size = 50;
				return settings;
			},
			Token
		);

		List<JsonDocumentLoadResult<FakeSettings>> changes = [];
		second.Changed += (_, e) => changes.Add(e.Load);

		JsonDocumentSaveResult merged = await second.UpdateAsync(
			settings =>
			{
				settings.Name = "two";
				return settings;
			},
			Token
		);

		JsonObject file = JsonNode.Parse(await File.ReadAllTextAsync(path, Token))!.AsObject();

		Assert.AreEqual(JsonDocumentSaveOutcome.Merged, merged.Outcome);
		Assert.AreEqual("two", (string?)file["Name"]);
		Assert.AreEqual(50, (int?)file["Size"]);
		Assert.AreEqual(50, second.Current.Size);
		Assert.HasCount(1, changes);
		Assert.AreEqual(50, changes[0].Value.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_UnderTheMergePolicy_LosesAnIncrementThatTwoStoresBuiltFromTheSameBase()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		var options = new JsonDocumentStoreOptions { ConflictPolicy = JsonDocumentConflictPolicy.Merge };
		JsonDocumentStore<FakeSettings> first = CreateStore(path, options);
		JsonDocumentStore<FakeSettings> second = CreateStore(path, options);

		await first.SaveAsync(new FakeSettings { Name = "base", Size = 10 }, Token);
		await second.LoadAsync(Token);

		JsonDocumentSaveResult firstResult = await first.UpdateAsync(
			settings =>
			{
				settings.Size++;
				return settings;
			},
			Token
		);

		// The second store still holds the base of 10, so its increment writes 11 over the 11 of the first store.
		JsonDocumentSaveResult secondResult = await second.UpdateAsync(
			settings =>
			{
				settings.Size++;
				return settings;
			},
			Token
		);

		FakeSettings reloaded = (await CreateStore(path).LoadAsync(Token)).Value;

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, firstResult.Outcome);
		Assert.AreEqual(JsonDocumentSaveOutcome.Merged, secondResult.Outcome);
		Assert.AreEqual(11, reloaded.Size);
		Assert.AreEqual(11, second.Current.Size);
	}

	[TestMethod]
	public async Task Update_SavesSynchronouslyAndCombinesWithSave()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonDocumentStore<FakeSettings> store = CreateStore(path);

		JsonDocumentSaveResult updated = store.Update(settings =>
		{
			settings.Name = "updated";
			return settings;
		});

		JsonDocumentSaveResult saved = store.Save(new FakeSettings { Name = "saved", Size = store.Current.Size + 1 });

		FakeSettings reloaded = (await CreateStore(path).LoadAsync(Token)).Value;

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, updated.Outcome);
		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, saved.Outcome);
		Assert.AreEqual("saved", reloaded.Name);
		Assert.AreEqual(11, reloaded.Size);
	}

	[TestMethod]
	public async Task UpdateAsync_ThatEndsAsSaved_RaisesNoChanged()
	{
		using var temp = new TemporaryFolder();

		JsonDocumentStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));
		int changes = 0;
		store.Changed += (_, _) => changes++;

		JsonDocumentSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				settings.Name = "updated";
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Saved, updated.Outcome);
		Assert.AreEqual(0, changes);
	}

	[TestMethod]
	public async Task UpdateAsync_WhenTheWriteFails_KeepsTheFileAndTheCurrentDocument()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		await CreateStore(path).SaveAsync(new FakeSettings { Name = "first", Size = 3 }, Token);
		byte[] before = await File.ReadAllBytesAsync(path, Token);

		var crashing = new AtomicFileWriter(
			new AtomicFilePrimitives { ReplaceFile = (_, _, _) => throw new UnauthorizedAccessException("The process ended before the publish.") }
		);

		JsonDocumentStore<FakeSettings> crashed = CreateStore(path, writer: crashing);
		await crashed.LoadAsync(Token);

		JsonDocumentSaveResult updated = await crashed.UpdateAsync(
			settings =>
			{
				settings.Name = "second";
				settings.Size = 99;
				return settings;
			},
			Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Failed, updated.Outcome);
		Assert.IsInstanceOfType<UnauthorizedAccessException>(updated.Exception);
		Assert.AreEqual("first", crashed.Current.Name);
		Assert.AreEqual(3, crashed.Current.Size);
		Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(path, Token));
	}

	[TestMethod]
	public async Task UpdateAsync_WithAMemberTheSerializerSkips_ResetsItToTheConstructorValueInCurrent()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");

		var store = new JsonDocumentStore<IgnoringSettings>(
			path,
			IgnoringSettings.TypeInfo,
			createDefaults: static () => new IgnoringSettings()
		);

		IgnoringSettings saved = new() { Name = "saved", Session = "kept by save" };
		await store.SaveAsync(saved, Token);

		Assert.AreEqual("kept by save", store.Current.Session);

		await store.UpdateAsync(
			settings =>
			{
				settings.Name = "updated";
				return settings;
			},
			Token
		);

		Assert.AreEqual("updated", store.Current.Name);
		Assert.AreEqual("constructed", store.Current.Session);
	}

	[TestMethod]
	public async Task UpdateAsync_CanceledAfterTheGateIsEnteredAndBeforeTheFunctionRuns_ReportsCanceledWithoutRunningIt()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		using var canceling = new CancellationTokenSource();
		bool armed = false;

		// The first load of a missing file builds the defaults after the gate is entered, which is where this test cancels.
		var store = new JsonDocumentStore<FakeSettings>(
			path,
			FakeSettings.TypeInfo,
			createDefaults: () =>
			{
				if (armed)
					canceling.Cancel();

				return new FakeSettings();
			}
		);

		armed = true;
		bool ran = false;

		JsonDocumentSaveResult updated = await store.UpdateAsync(
			settings =>
			{
				ran = true;
				return settings;
			},
			canceling.Token
		);

		Assert.AreEqual(JsonDocumentSaveOutcome.Canceled, updated.Outcome);
		Assert.IsFalse(ran);
		Assert.IsFalse(File.Exists(path));
	}

	private sealed class IgnoringSettings
	{
		public string Name { get; set; } = "default";

		[JsonIgnore]
		public string Session { get; set; } = "constructed";

		internal static JsonTypeInfo<IgnoringSettings> TypeInfo { get; } =
			(JsonTypeInfo<IgnoringSettings>)
				new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() }.GetTypeInfo(
					typeof(IgnoringSettings)
				);
	}
}
