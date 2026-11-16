using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the open editors mode: the order of the tabs, what a row shows, the filter, and the activation of the tab
/// the user picks.
/// </summary>
[TestClass]
public sealed class OpenEditorsQuickPickProviderTests
{
	private static readonly string s_folder = Path.Combine(Path.GetTempPath(), "work", "src");

	private static OpenEditorsQuickPickProvider CreateProvider(
		Func<IReadOnlyList<OpenTabDescriptor>> listOpenTabs,
		Action<OpenTabDescriptor> activate,
		OpenEditorsQuickPickOptions? options = null,
		DocumentIdentityPolicy? identity = null
	)
	{
		return new(listOpenTabs, activate, identity: identity ?? new DocumentIdentityPolicy(), options);
	}

	private static OpenTabDescriptor Editor(string name, bool isUnsaved = false, string? title = null) =>
		new(title ?? name, DocumentUri.FromLocalPath(Path.Combine(s_folder, name)), isUnsaved);

	[TestMethod]
	public void Constructor_NullCallbacks_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickProvider(null!, _ => { }, new DocumentIdentityPolicy()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickProvider(() => [], null!, new DocumentIdentityPolicy()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickProvider(() => [], _ => { }, null!));
	}

	[TestMethod]
	public void Descriptor_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor(null!, TestDocumentUris.NonFile, false));
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenTabDescriptor("a", null!, false));
	}

	[TestMethod]
	public void Open_ListsTheTabsInTheOrderOfTheHost()
	{
		OpenTabDescriptor[] editors = [Editor("b.cs"), Editor("a.cs"), Editor("c.lua")];
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }));

		host.Controller.Open("edt ");

		Assert.AreSequenceEqual(["b.cs", "a.cs", "c.lua"], host.RowTexts);
		Assert.AreEqual("b.cs", host.Controller.State.ActiveItem!.Label);
	}

	[TestMethod]
	public void Open_ShowsTheFolderOfTheDocumentAsTheDescriptionAndMarksAnUnsavedOne()
	{
		OpenTabDescriptor[] editors = [Editor("a.cs"), Editor("b.cs", isUnsaved: true)];
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }));

		host.Controller.Open("edt ");

		QuickPickItem[] items = [.. host.Controller.State.Rows.Select(row => row.Item!)];

		Assert.AreEqual(s_folder, items[0].Description);
		Assert.IsNull(items[0].TrailingText);
		Assert.IsNull(items[0].IconKey);
		Assert.AreEqual(OpenEditorsQuickPickOptions.Default.UnsavedText, items[1].TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, items[1].IconKey);
	}

	[TestMethod]
	public void Texts_DefaultToEnglishAndFollowTheOptions()
	{
		OpenTabDescriptor[] editors = [Editor("a.cs")];
		IQuickPickProvider english = CreateProvider(() => editors, _ => { });

		Assert.AreEqual("Open editors", english.Name);
		Assert.AreEqual("Select an open editor to switch to", english.Placeholder);
		Assert.AreEqual("No matching open editors", english.EmptyText);

		IQuickPickProvider german = CreateProvider(
			() => editors,
			_ => { },

			new OpenEditorsQuickPickOptions
			{
				Name = "Editoren",
				Placeholder = "Editor wählen",
				EmptyText = "Kein Editor",
			}
		);

		Assert.AreEqual("Editoren", german.Name);
		Assert.AreEqual("Editor wählen", german.Placeholder);
		Assert.AreEqual("Kein Editor", german.EmptyText);
	}

	[TestMethod]
	public void Options_RejectANullText()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickOptions { Name = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickOptions { Placeholder = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => new OpenEditorsQuickPickOptions { EmptyText = null! });
	}

	[TestMethod]
	public void Open_TheUnsavedTextOfTheOptions_ReplacesTheDefaultAndNullHidesIt()
	{
		OpenTabDescriptor[] editors = [Editor("b.cs", isUnsaved: true)];

		using (
			var localized = new QuickPickTestHost(
				CreateProvider(() => editors, _ => { }, new OpenEditorsQuickPickOptions { UnsavedText = "ungespeichert" })
			)
		)
		{
			localized.Controller.Open("edt ");
			Assert.AreEqual("ungespeichert", localized.Controller.State.ActiveItem!.TrailingText);
		}

		using var hidden = new QuickPickTestHost(CreateProvider(() => editors, _ => { }, new OpenEditorsQuickPickOptions { UnsavedText = null }));

		hidden.Controller.Open("edt ");

		Assert.IsNull(hidden.Controller.State.ActiveItem!.TrailingText);
		Assert.AreEqual(OpenTabDescriptor.UnsavedIconKey, hidden.Controller.State.ActiveItem.IconKey);
	}

	[TestMethod]
	public void Open_ADocumentBelowARoot_ShowsItsFolderBelowTheRoot()
	{
		string root = Path.Combine(Path.GetTempPath(), "work");

		OpenTabDescriptor[] editors =
		[
			Editor("a.cs"),
			new("top.cs", DocumentUri.FromLocalPath(Path.Combine(root, "top.cs")), false),
			new("far.cs", DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "other", "far.cs")), false),
		];

		var options = new OpenEditorsQuickPickOptions { RootPaths = [root] };
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }, options));

		host.Controller.Open("edt ");

		QuickPickItem[] items = [.. host.Controller.State.Rows.Select(row => row.Item!)];

		Assert.AreEqual("src", items[0].Description);
		Assert.IsNull(items[1].Description);
		Assert.AreEqual(Path.Combine(Path.GetTempPath(), "other").TrimEnd(Path.DirectorySeparatorChar), items[2].Description);
	}

	[TestMethod]
	public void Open_TheVolumeOfTheFolderDecidesWhichRootHoldsIt()
	{
		string root = Path.Combine(Path.GetTempPath(), "work");

		var identity = new DocumentIdentityPolicy
		{
			FileDefault = LocalPathComparisonPolicy.CaseInsensitive,
			Volumes = new Dictionary<string, LocalPathComparisonPolicy> { [Path.Combine(root, "cs")] = LocalPathComparisonPolicy.CaseSensitive },
		};

		OpenTabDescriptor[] editors =
		[
			new("a.cs", DocumentUri.FromLocalPath(Path.Combine(root, "cs", "Src", "sub", "a.cs")), false),
			new("b.cs", DocumentUri.FromLocalPath(Path.Combine(root, "cs", "SRC", "sub", "b.cs")), false),
		];

		// The root is spelled in another case, which the default rule reads as the same folder. Below the case-sensitive volume the folder SRC is not the root Src.
		var options = new OpenEditorsQuickPickOptions { RootPaths = [Path.Combine(root.ToUpperInvariant(), "cs", "Src")] };
		using var host = new QuickPickTestHost(CreateProvider(listOpenTabs: () => editors, activate: _ => { }, options, identity));

		host.Controller.Open("edt ");

		Assert.AreSequenceEqual(
			["sub", Path.Combine(path1: root, path2: "cs", path3: "SRC", path4: "sub")],
			host.Controller.State.Rows.Select(row => row.Item!.Description)
		);
	}

	[TestMethod]
	public void Open_SeveralRoots_PutTheNameOfTheRootInFrontOfTheFolder()
	{
		string first = Path.Combine(Path.GetTempPath(), "work");
		string second = Path.Combine(Path.GetTempPath(), "lib");

		OpenTabDescriptor[] editors = [Editor("a.cs"), new("b.cs", DocumentUri.FromLocalPath(Path.Combine(second, "b.cs")), false)];

		var options = new OpenEditorsQuickPickOptions { RootPaths = [first, second] };
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }, options));

		host.Controller.Open("edt ");

		Assert.AreSequenceEqual(["work/src", "lib"], host.Controller.State.Rows.Select(row => row.Item!.Description));
	}

	[TestMethod]
	public void Open_ATabWhoseDocumentHasNoFile_ShowsNoDescription()
	{
		OpenTabDescriptor[] editors = [new("Untitled-1", TestDocumentUris.NonFile, true)];
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }));

		host.Controller.Open("edt ");

		Assert.IsNull(host.Controller.State.ActiveItem!.Description);
	}

	[TestMethod]
	public void Open_TwoTabsOfOneDocument_GetDistinctKeys()
	{
		OpenTabDescriptor[] editors = [Editor("a.cs"), Editor("a.cs", title: "a.cs (2)")];
		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }));

		host.Controller.Open("edt ");

		Assert.HasCount(2, host.Keys.Distinct(StringComparer.Ordinal));
		Assert.AreSequenceEqual(["a.cs", "a.cs (2)"], host.RowTexts);
	}

	[TestMethod]
	public void Open_AQuery_FiltersByTitleAndByFolderAsAPath()
	{
		OpenTabDescriptor[] editors =
		[
			Editor("Alpha.cs"),
			Editor("Beta.cs"),

			new(
				"Gamma.lua",
				DocumentUri.FromLocalPath(Path.Combine(path1: Path.GetTempPath(), path2: "work", path3: "lib", path4: "Gamma.lua")),
				false
			),
		];

		using var host = new QuickPickTestHost(CreateProvider(() => editors, _ => { }));

		host.Controller.Open("edt bet");

		Assert.AreSequenceEqual(["Beta.cs"], host.RowTexts);

		host.Controller.SetText("edt lib/gam");
		host.PassDebounce();

		Assert.AreSequenceEqual(["Gamma.lua"], host.RowTexts);
	}

	[TestMethod]
	public void Open_AQueryThatMatchesNoTab_SaysSo()
	{
		using var host = new QuickPickTestHost(CreateProvider(() => [Editor("a.cs")], _ => { }));

		host.Controller.Open("edt zzz");

		Assert.AreEqual("No matching open editors", host.Controller.State.Rows.Single().Message);
	}

	[TestMethod]
	public void AcceptAsync_ActivatesTheTabOfTheItemWithTheTagTheHostAttached()
	{
		object tag = new();
		List<OpenTabDescriptor> activated = [];
		OpenTabDescriptor[] editors = [Editor("a.cs"), new("b.cs", DocumentUri.FromLocalPath(Path.Combine(s_folder, "b.cs")), false) { Tag = tag }];

		using var host = new QuickPickTestHost(CreateProvider(() => editors, activated.Add));

		host.Controller.Open("edt ");
		host.Controller.MoveActive(1);

		Assert.IsTrue(host.Accept());

		Assert.HasCount(1, activated);
		Assert.AreSame(tag, activated[0].Tag);
		Assert.AreEqual("b.cs", activated[0].Title);
		Assert.IsFalse(host.Controller.State.IsOpen);
	}

	[TestMethod]
	public void GetItemsAsync_AsksTheHostForItsTabsOnTheDispatcherThreadEachTime()
	{
		List<int> threads = [];

		using var host = new QuickPickTestHost(
			CreateProvider(
				() =>
				{
					threads.Add(Environment.CurrentManagedThreadId);
					return [Editor("a.cs")];
				},

				_ => { }
			)
		);

		host.Controller.Open("edt ");
		host.Controller.SetText("edt a");
		host.PassDebounce();

		Assert.HasCount(2, threads);
		Assert.IsTrue(threads.All(thread => thread == host.Dispatcher.OwnerThreadId));
	}

	[TestMethod]
	public void GetItemsAsync_TheHostCallbackThrows_IsAFailedQueryAndTheSessionGoesOn()
	{
		using var host = new QuickPickTestHost(CreateProvider(() => throw new InvalidOperationException("tabs"), _ => { }));

		host.Controller.Open("edt ");

		Assert.IsTrue(host.Controller.State.IsOpen);
		Assert.IsEmpty(host.Controller.State.Rows);
		Assert.IsInstanceOfType<InvalidOperationException>(host.Faults.Single());
	}
}
