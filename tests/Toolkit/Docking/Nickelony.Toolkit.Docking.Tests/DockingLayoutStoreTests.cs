using System.Text.Json;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.Tests;

[TestClass]
public sealed class DockingLayoutStoreTests
{
	private static EditorLayoutState Editors(string document)
	{
		var layout = new EditorLayout();

		_ = layout.Open(DockingTestHost.Uri(document), tag: document);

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

		Assert.IsTrue(store.TrySwitch(null, out DockingNamedLayout? layout));
		Assert.AreSame(store.DefaultLayout, layout);
		Assert.IsNull(store.ActiveName);
	}

	[TestMethod]
	public void TrySwitchToTheDefaultLayoutThatNeverWasSaved_AnswersNull_SoTheHostOpensItsDefaults()
	{
		var store = new DockingLayoutStore();

		_ = store.Save("one", Editors("a"), "1");

		Assert.IsTrue(store.TrySwitch(null, out DockingNamedLayout? layout));
		Assert.IsNull(layout);
		Assert.IsNull(store.ActiveName);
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
		_ = store.TrySwitch(null, out _);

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
	public void AFileSavedUnderTheFormerDefaultKey_RestoresItsDefaultLayout()
	{
		string json = JsonSerializer.Serialize(
			new DockingLayoutStoreState { Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" } }
		);

		// A file written before the rename has no DefaultLayout key at all, not a null one.
		json = json.Replace("\"DefaultLayout\":null,", "", StringComparison.Ordinal);

		Assert.Contains("\"Default\":", json);
		Assert.DoesNotContain("\"DefaultLayout\":", json);

		var store = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(json)!);

		Assert.AreEqual("former", store.DefaultLayout?.Panels);
	}

	[TestMethod]
	public void AFileThatHoldsBothDefaultKeys_RestoresTheFormerOne()
	{
		string json = JsonSerializer.Serialize(
			new DockingLayoutStoreState
			{
				DefaultLayout = new DockingNamedLayout { Editors = Editors("a"), Panels = "current" },
				Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" },
			}
		);

		var store = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(json)!);

		Assert.AreEqual("former", store.DefaultLayout?.Panels);
	}

	[TestMethod]
	public void ASave_WritesTheDefaultLayoutUnderTheNewKeyAndNeverTheFormerOne()
	{
		string former = JsonSerializer.Serialize(
			new DockingLayoutStoreState { Default = new DockingNamedLayout { Editors = Editors("a"), Panels = "former" } }
		);

		var restored = new DockingLayoutStore(JsonSerializer.Deserialize<DockingLayoutStoreState>(former)!);
		var fresh = new DockingLayoutStore();

		fresh.SaveActive(Editors("b"), "fresh");

		foreach (DockingLayoutStore store in new[] { restored, fresh })
		{
			string saved = JsonSerializer.Serialize(store.Capture());

			Assert.Contains("\"DefaultLayout\":", saved);
			Assert.DoesNotContain("\"Default\":", saved);
		}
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
}
