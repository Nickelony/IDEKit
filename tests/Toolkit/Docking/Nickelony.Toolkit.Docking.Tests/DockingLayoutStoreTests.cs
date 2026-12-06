using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Tests;

[TestClass]
public sealed class DockingLayoutStoreTests
{
	private static readonly JsonSerializerOptions s_camelCase = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

	private static readonly (string Current, string Former)[] s_formerEditorKeys =
	[
		("Shares", "Sizes"),
		("DocumentUri", "Document"),
		("ActiveDocumentUri", "ActiveDocument"),
		("RecentDocumentUris", "RecentDocuments"),
	];

	private static EditorLayoutState Editors(string document)
	{
		var layout = new EditorLayout();

		_ = layout.Open(DockingTestHost.Uri(document), tag: document);

		return layout.Capture();
	}

	// Two groups side by side, so the state holds shares, tabs, an active document and recent documents.
	private static EditorLayoutState SplitEditors()
	{
		var layout = new EditorLayout();

		EditorTab first = layout.Open(DockingTestHost.Uri("a"), tag: "a");

		_ = layout.Open(DockingTestHost.Uri("b"), tag: "b");
		_ = layout.Split(first, EditorSplitDirection.Right, tag: "c", documentUri: DockingTestHost.Uri("c"));

		layout.SetShares(Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root), [3, 1]);

		return layout.Capture();
	}

	[TestMethod]
	public void ASavedLayout_IsFoundByItsNameInAnyCase_AndIsTheLayoutInForce()
	{
		var store = new DockingLayoutStore();

		DockingNamedLayout saved = store.Save("  Review ", Editors("a"), "panels-a");

		Assert.AreEqual("Review", saved.Name);
		Assert.AreSame(saved, store.Find("review"));
		Assert.AreEqual("Review", store.ActiveName);
		Assert.AreEqual("panels-a", saved.Panels);
		Assert.IsNull(store.Find("missing"));
	}

	[TestMethod]
	public void SavingAgainUnderTheSameNameInAnotherCase_ReplacesTheLayoutAndKeepsItsPlace()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");
		_ = store.Save("two", Editors("b"), "2");
		_ = store.Save("ONE", Editors("c"), "3");

		Assert.AreSequenceEqual(["ONE", "two"], [.. store.Layouts.Select(layout => layout.Name)]);
		Assert.AreEqual("3", store.Find("one")!.Panels);
		Assert.AreEqual("ONE", store.ActiveName);
	}

	[TestMethod]
	public void ANameWithNoCharacter_IsRefused()
	{
		var store = new DockingLayoutStore();

		_ = Assert.ThrowsExactly<ArgumentException>(() => store.Save("   ", Editors("a"), string.Empty));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.Save(null!, Editors("a"), string.Empty));
		Assert.IsEmpty(store.Layouts);
	}

	[TestMethod]
	public void TrySwitch_MakesANamedLayoutTheLayoutInForce_AndReturnsItForTheHostToApply()
	{
		var store = new DockingLayoutStore();

		DockingNamedLayout one = store.Save("one", Editors("a"), "1");

		_ = store.Save("two", Editors("b"), "2");

		Assert.IsTrue(store.TrySwitch("ONE", out DockingNamedLayout? layout));
		Assert.AreSame(one, layout);
		Assert.AreEqual("one", store.ActiveName);
	}

	[TestMethod]
	public void TrySwitch_ToAnUnknownName_ChangesNothing()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");

		Assert.IsFalse(store.TrySwitch("missing", out DockingNamedLayout? layout));
		Assert.IsNull(layout);
		Assert.AreEqual("one", store.ActiveName);
	}

	[TestMethod]
	public void TheDefaultLayout_KeepsWhatTheHostSavedForItWhileANamedLayoutIsInForce()
	{
		var store = new DockingLayoutStore();

		Assert.IsNull(store.DefaultLayout);

		store.SaveActive(Editors("a"), "default-panels");

		_ = store.Save("one", Editors("b"), "1");

		store.SaveActive(Editors("c"), "changed-one");

		Assert.AreEqual("default-panels", store.DefaultLayout!.Panels);
		Assert.AreEqual("changed-one", store.Find("one")!.Panels);

		DockingNamedLayout? layout = store.SwitchToDefault();

		Assert.AreSame(store.DefaultLayout, layout);
		Assert.IsNull(store.ActiveName);
	}

	[TestMethod]
	public void SwitchToDefault_WhenTheDefaultLayoutNeverWasSaved_AnswersNull_SoTheHostOpensItsDefaults()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");

		Assert.IsNull(store.SwitchToDefault());
		Assert.IsNull(store.ActiveName);
	}

	[TestMethod]
	public void SwitchToDefault_RaisesChanged_AndLeavesTheSavedLayoutsAlone()
	{
		var store = new DockingLayoutStore();
		int raised = 0;

		_ = store.Save("one", Editors("a"), "1");

		store.Changed += (_, _) => raised++;

		_ = store.SwitchToDefault();

		Assert.AreEqual(1, raised);
		Assert.HasCount(1, store.Layouts);
		Assert.IsNull(store.ActiveName);
	}

	[TestMethod]
	public void TrySwitch_WithANullName_Throws_AndChangesNothing()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");

		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.TrySwitch(null!, out _));
		Assert.AreEqual("one", store.ActiveName);
	}

	[TestMethod]
	public void Delete_RemovesTheLayoutByName_AndMakesTheDefaultTheLayoutInForceWhenItWasActive()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");
		_ = store.Save("two", Editors("b"), "2");

		Assert.IsTrue(store.Delete("TWO"));
		Assert.IsNull(store.ActiveName);
		Assert.IsFalse(store.Delete("two"));
		Assert.AreSequenceEqual(["one"], [.. store.Layouts.Select(layout => layout.Name)]);
	}

	[TestMethod]
	public void DeletingALayoutThatIsNotInForce_LeavesTheLayoutInForce()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");
		_ = store.Save("two", Editors("b"), "2");

		Assert.IsTrue(store.Delete("one"));
		Assert.AreEqual("two", store.ActiveName);
	}

	[TestMethod]
	public void Changed_IsRaisedByEachChange()
	{
		var store = new DockingLayoutStore();
		int raised = 0;

		store.Changed += (_, _) => raised++;

		_ = store.Save("one", Editors("a"), "1");
		store.SaveActive(Editors("b"), "2");
		_ = store.SwitchToDefault();

		_ = store.Delete("one");
		_ = store.Delete("one");

		Assert.AreEqual(4, raised, "A delete that finds nothing raises nothing.");
	}

	[TestMethod]
	public void ACapturedState_ReturnsAStoreWithTheSameLayoutsDefaultAndActiveName()
	{
		var store = new DockingLayoutStore();

		store.SaveActive(Editors("a"), "default");

		_ = store.Save("one", Editors("b"), "1");
		_ = store.Save("two", Editors("c"), "2");

		var again = new DockingLayoutStore(store.Capture());

		Assert.AreSequenceEqual(["one", "two"], [.. again.Layouts.Select(layout => layout.Name)]);
		Assert.AreEqual("two", again.ActiveName);
		Assert.AreEqual("default", again.DefaultLayout!.Panels);
		Assert.AreEqual("1", again.Find("one")!.Panels);
	}

	[TestMethod]
	public void CurrentVersion_IsTheVersionThatACapturedStateAndANewStateCarry_AndNoStateWritesIt()
	{
		DockingLayoutStoreState captured = new DockingLayoutStore().Capture();

		Assert.AreEqual(DockingLayoutStoreState.CurrentVersion, captured.Version);
		Assert.AreEqual(DockingLayoutStoreState.CurrentVersion, new DockingLayoutStoreState().Version);
		Assert.DoesNotContain(nameof(DockingLayoutStoreState.CurrentVersion), JsonSerializer.Serialize(captured));
	}

	[TestMethod]
	public void AStateOfAnotherVersion_KeepsItsVersionForTheHostToCheck_AndTheConstructorReadsItAsAny()
	{
		var newer = new DockingLayoutStoreState
		{
			Version = DockingLayoutStoreState.CurrentVersion + 1,
			Layouts = [new DockingNamedLayout { Name = "one", Editors = Editors("a"), Panels = "1" }],
		};

		DockingLayoutStoreState read = JsonSerializer.Deserialize<DockingLayoutStoreState>(JsonSerializer.Serialize(newer))!;

		Assert.AreEqual(DockingLayoutStoreState.CurrentVersion + 1, read.Version);
		Assert.AreEqual("1", new DockingLayoutStore(read).Find("one")!.Panels, "The store reads no version; the host compares it with CurrentVersion.");
		Assert.AreEqual(DockingLayoutStoreState.CurrentVersion, new DockingLayoutStore(read).Capture().Version);
	}

	[TestMethod]
	public void AStateThatAPersonEditedByHand_LosesWhatItCannotUse_AndStillLoads()
	{
		var state = new DockingLayoutStoreState
		{
			Layouts =
			[
				new DockingNamedLayout { Name = "one", Panels = "1" },
				new DockingNamedLayout { Name = "ONE", Panels = "duplicate" },
				new DockingNamedLayout { Name = "  ", Panels = "unnamed" },
			],

			ActiveName = "missing",
		};

		var store = new DockingLayoutStore(state);

		Assert.AreSequenceEqual(["one"], [.. store.Layouts.Select(layout => layout.Name)]);
		Assert.AreEqual("1", store.Find("one")!.Panels);
		Assert.IsNull(store.ActiveName);
	}

	[TestMethod]
	[DataRow("""{"Layouts":null}""", 0)]
	[DataRow("""{"Layouts":[null]}""", 0)]
	[DataRow("""{"Layouts":[{"Name":null,"Panels":"p"}]}""", 0)]
	[DataRow("""{"Layouts":[{"Name":"one","Editors":null,"Panels":"p"}]}""", 0)]
	[DataRow("""{"Layouts":[{"Name":"one","Panels":null}]}""", 0)]
	[DataRow("""{"Layouts":[null,{"Name":"one","Panels":"p"}],"DefaultLayout":{"Editors":null},"ActiveName":"one"}""", 1)]
	[DataRow("""{"Layouts":[null,{"Name":"one","Panels":"p"}],"Default":{"Editors":null},"ActiveName":"one"}""", 1)]
	public void AStateWithNullsFromAHandEditedFile_LoadsAndKeepsWhatItCanUse(string json, int expectedCount)
	{
		DockingLayoutStoreState state = JsonSerializer.Deserialize<DockingLayoutStoreState>(json)!;

		var store = new DockingLayoutStore(state);

		Assert.HasCount(expectedCount, store.Layouts);
		Assert.IsNull(store.DefaultLayout);
		Assert.AreEqual(expectedCount == 1 ? "one" : null, store.ActiveName);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void AFileSavedUnderTheFormerDefaultKey_RestoresItsDefaultLayout(bool camelCase)
	{
		// The Avalonia sample stores its layouts with camelCase keys.
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
		string formerKey = Name("Default", camelCase);
		string currentKey = Name("DefaultLayout", camelCase);

		string json = JsonSerializer.Serialize(
			new DockingLayoutStoreState { Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" } },
			options
		);

		// A file written before the rename has no DefaultLayout key at all, not a null one.
		json = json.Replace($"\"{currentKey}\":null,", "", StringComparison.Ordinal);

		Assert.Contains($"\"{formerKey}\":", json);
		Assert.DoesNotContain($"\"{currentKey}\":", json);

		var store = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(json, options)!);

		Assert.AreEqual("former", store.DefaultLayout?.Panels);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void AFileThatHoldsBothDefaultKeys_RestoresTheFormerOne(bool camelCase)
	{
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;

		string json = JsonSerializer.Serialize(
			new DockingLayoutStoreState
			{
				DefaultLayout = new DockingNamedLayout { Editors = Editors("a"), Panels = "current" },
				Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" },
			},
			options
		);

		var store = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(json, options)!);

		Assert.AreEqual("former", store.DefaultLayout?.Panels);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void ASave_WritesTheDefaultLayoutUnderTheNewKeyAndNeverTheFormerOne(bool camelCase)
	{
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;

		string former = JsonSerializer.Serialize(
			new DockingLayoutStoreState { Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" } },
			options
		);

		var restored = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(former, options)!);
		var fresh = new DockingLayoutStore();

		fresh.SaveActive(Editors("b"), "fresh");

		foreach (DockingLayoutStore store in new[] { restored, fresh })
		{
			string saved = JsonSerializer.Serialize(store.Capture(), options);

			Assert.Contains($"\"{Name("DefaultLayout", camelCase)}\":", saved);
			Assert.DoesNotContain($"\"{Name("Default", camelCase)}\":", saved);
		}
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public void AFileWhoseEditorAreasHoldTheFormerKeys_RestoresThem_AndASaveWritesTheNewKeysOnly(bool camelCase)
	{
		JsonSerializerOptions options = camelCase ? s_camelCase : JsonSerializerOptions.Default;
		EditorLayoutState original = SplitEditors();

		var state = new DockingLayoutStoreState
		{
			Layouts = [new DockingNamedLayout { Name = "one", Editors = original, Panels = "p" }],
			DefaultLayout = new DockingNamedLayout { Editors = original, Panels = "d" },
			ActiveName = "one",
		};

		// The file of a version before the rename: the editor areas of the saved layouts and of the default layout hold the former keys.
		JsonNode file = JsonSerializer.SerializeToNode(state, options)!;

		foreach ((string current, string former) in s_formerEditorKeys)
			Assert.IsGreaterThan(0, RenameKeys(file, Name(current, camelCase), Name(former, camelCase)), $"The file holds no '{current}'.");

		string formerJson = file.ToJsonString();

		foreach ((string _, string former) in s_formerEditorKeys)
			Assert.Contains($"\"{Name(former, camelCase)}\":", formerJson);

		var store = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(formerJson, options)!);

		// The restore gives the values of the former keys.
		string expected = JsonSerializer.Serialize(original, options);

		Assert.AreEqual(expected, JsonSerializer.Serialize(store.Find("one")!.Editors, options));
		Assert.AreEqual(expected, JsonSerializer.Serialize(store.DefaultLayout!.Editors, options));

		// A save writes none of the former keys and no empty document of a tab.
		string saved = JsonSerializer.Serialize(store.Capture(), options);

		foreach ((string current, string former) in s_formerEditorKeys)
		{
			Assert.Contains($"\"{Name(current, camelCase)}\":", saved);
			Assert.DoesNotContain($"\"{Name(former, camelCase)}\":", saved);
		}

		Assert.DoesNotContain($"\"{Name("DocumentUri", camelCase)}\":\"\"", saved);

		// The same holds for a layout that the host hands back as it was read.
		EditorLayoutState read = JsonSerializer.Deserialize<DockingLayoutStoreState>(formerJson, options)!.Layouts[0].Editors;
		var other = new DockingLayoutStore();

		_ = other.Save("two", read, "p");
		other.SaveActive(read, "d");

		string savedAgain = JsonSerializer.Serialize(other.Capture(), options);

		foreach ((string _, string former) in s_formerEditorKeys)
			Assert.DoesNotContain($"\"{Name(former, camelCase)}\":", savedAgain);
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		var store = new DockingLayoutStore();

		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.Find(null!));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.Delete(null!));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.Save("a", null!, string.Empty));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.Save("a", new EditorLayoutState(), null!));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.SaveActive(null!, string.Empty));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => store.SaveActive(new EditorLayoutState(), null!));
	}

	private static string Name(string key, bool camelCase) => camelCase ? JsonNamingPolicy.CamelCase.ConvertName(key) : key;

	// Renames every property called from to to, at any depth, and returns how many it renamed.
	private static int RenameKeys(JsonNode? node, string from, string to)
	{
		int renamed = 0;

		switch (node)
		{
			case JsonObject obj:
				foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
				{
					renamed += RenameKeys(property.Value, from, to);

					if (property.Key != from)
						continue;

					_ = obj.Remove(from);
					obj[to] = property.Value;
					renamed++;
				}

				break;

			case JsonArray array:
				foreach (JsonNode? item in array)
					renamed += RenameKeys(item, from, to);

				break;
		}

		return renamed;
	}
}
