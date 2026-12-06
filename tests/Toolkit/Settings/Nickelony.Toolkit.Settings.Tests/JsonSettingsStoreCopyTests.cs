using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the rule that the store keeps a copy of its own: no caller of a load or a save holds the document that
/// <c>Current</c> returns, and the handlers of <c>Changed</c> share that copy.
/// </summary>
[TestClass]
public sealed class JsonSettingsStoreCopyTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static JsonSettingsStore<FakeSettings> CreateStore(string path)
	{
		return new(
			filePath: path,
			typeInfo: FakeSettings.TypeInfo,
			createDefaults: static () => new FakeSettings(),
			normalize: null,
			options: null
		);
	}

	[TestMethod]
	public async Task SaveAsync_ThenChangeOfThePassedDocument_DoesNotReachCurrent()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));
		var document = new FakeSettings { Name = "saved", Size = 20 };

		await store.SaveAsync(document, Token);

		document.Name = "changed afterwards";

		Assert.AreNotSame(document, store.Current);
		Assert.AreEqual("saved", store.Current.Name);
		Assert.AreEqual(20, store.Current.Size);
	}

	[TestMethod]
	public async Task LoadAsync_WithAMemberThatNormalizeSetAndTheSerializerSkips_HoldsItsConstructorValueInCurrent()
	{
		using var temp = new TemporaryFolder();

		var store = new JsonSettingsStore<FakeIgnoringSettings>(
			temp.GetFilePath("settings.json"),
			FakeIgnoringSettings.TypeInfo,
			createDefaults: static () => new FakeIgnoringSettings(),
			normalize: static settings =>
			{
				settings.Session = "set by normalize";
				return settings;
			}
		);

		JsonSettingsLoadResult<FakeIgnoringSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual("set by normalize", load.Value.Session, "The caller of the load owns the normalized document.");
		Assert.AreEqual("constructed", store.Current.Session);
	}

	[TestMethod]
	public async Task SaveAsync_OfAValueThatAnIgnoreConditionDrops_ReadsTheInitializerInCurrent()
	{
		using var temp = new TemporaryFolder();

		var store = new JsonSettingsStore<FakeIgnoringSettings>(
			temp.GetFilePath("settings.json"),
			FakeIgnoringSettings.TypeInfo,
			createDefaults: static () => new FakeIgnoringSettings()
		);

		await store.SaveAsync(new FakeIgnoringSettings { Nickname = null }, Token);

		Assert.AreEqual("initial", store.Current.Nickname);
	}

	[TestMethod]
	public async Task SaveAsync_WithAMemberTheSerializerSkips_HoldsItsConstructorValueInCurrent()
	{
		using var temp = new TemporaryFolder();

		var store = new JsonSettingsStore<FakeIgnoringSettings>(
			temp.GetFilePath("settings.json"),
			FakeIgnoringSettings.TypeInfo,
			createDefaults: static () => new FakeIgnoringSettings()
		);

		await store.SaveAsync(new FakeIgnoringSettings { Name = "saved", Session = "kept by the caller" }, Token);

		Assert.AreEqual("saved", store.Current.Name);
		Assert.AreEqual("constructed", store.Current.Session);
	}

	[TestMethod]
	public async Task LoadAsync_ThenChangeOfTheReturnedDocument_DoesNotReachCurrent()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"from file","Size":30}""", Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path);
		JsonSettingsLoadResult<FakeSettings> load = await store.LoadAsync(Token);

		load.Value.Name = "changed afterwards";

		Assert.AreNotSame(load.Value, store.Current);
		Assert.AreEqual("from file", store.Current.Name);
	}

	[TestMethod]
	public async Task LoadAsync_OfAMissingFile_HoldsADocumentThatTheCallerDoesNotOwn()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));
		JsonSettingsLoadResult<FakeSettings> load = await store.LoadAsync(Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Missing, load.Outcome);
		Assert.AreNotSame(load.Value, store.Current);
		Assert.AreEqual(load.Value.Name, store.Current.Name);
	}

	[TestMethod]
	public async Task ReloadAsync_RaisesChangedWithTheCopyThatCurrentReturns_AndReturnsADocumentOfItsOwn()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		await File.WriteAllTextAsync(path, """{"Name":"from file","Size":30}""", Token);

		JsonSettingsStore<FakeSettings> store = CreateStore(path);
		List<FakeSettings> announced = [];

		store.Changed += (_, e) => announced.Add(e.Load.Value);

		JsonSettingsLoadResult<FakeSettings> load = await store.ReloadAsync(Token);

		FakeSettings handled = Assert.ContainsSingle(announced);

		Assert.AreSame(store.Current, handled);
		Assert.AreNotSame(load.Value, handled);
		Assert.AreEqual("from file", handled.Name);
	}

	[TestMethod]
	public async Task SaveAsync_OverAFileAnotherProgramChanged_RaisesChangedWithTheCopyThatCurrentReturns()
	{
		using var temp = new TemporaryFolder();

		string path = temp.GetFilePath("settings.json");
		JsonSettingsStore<FakeSettings> store = CreateStore(path);

		await store.SaveAsync(new FakeSettings { Name = "first" }, Token);
		await File.WriteAllTextAsync(path, """{"Name":"edited by hand","Size":40}""", Token);

		List<FakeSettings> announced = [];

		store.Changed += (_, e) => announced.Add(e.Load.Value);

		JsonSettingsSaveResult saved = await store.SaveAsync(new FakeSettings { Name = "second" }, Token);

		Assert.AreEqual(JsonSettingsSaveOutcome.Conflict, saved.Outcome);
		Assert.AreSame(store.Current, Assert.ContainsSingle(announced));
		Assert.AreEqual("edited by hand", store.Current.Name);
	}

	[TestMethod]
	public async Task LoadAsync_WithATokenCanceledBeforeTheCall_ReturnsTheCurrentDocument()
	{
		using var temp = new TemporaryFolder();

		JsonSettingsStore<FakeSettings> store = CreateStore(temp.GetFilePath("settings.json"));
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		JsonSettingsLoadResult<FakeSettings> load = await store.LoadAsync(canceled.Token);

		Assert.AreEqual(JsonSettingsLoadOutcome.Canceled, load.Outcome);
		Assert.AreSame(store.Current, load.Value);
	}

	private sealed class FakeIgnoringSettings
	{
		public string Name { get; set; } = "default";

		[JsonIgnore]
		public string Session { get; set; } = "constructed";

		[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		public string? Nickname { get; set; } = "initial";

		internal static JsonTypeInfo<FakeIgnoringSettings> TypeInfo { get; } =
			(JsonTypeInfo<FakeIgnoringSettings>)
				new JsonSerializerOptions { WriteIndented = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() }.GetTypeInfo(
					typeof(FakeIgnoringSettings)
				);
	}
}
