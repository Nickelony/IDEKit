using System.Text.Json;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void CaptureAndRestore_RebuildTheGroupsTabsWindowsAndWhatIsActive()
	{
		EditorLayout source = BuildBusyLayout(out EditorArea window);
		EditorLayoutState state = source.Capture();

		var target = new EditorLayout();

		target.Restore(state, (tab, _) => EditorTabRestoreDecision.Keep(tab.DocumentUri));

		Assert.AreEqual(Shape(source), Shape(target));
		Assert.AreEqual(source.MainArea.Id, target.MainArea.Id);
		Assert.AreEqual(source.ActiveGroup.Id, target.ActiveGroup.Id);

		for (int i = 0; i < source.Groups.Count; i++)
		{
			EditorGroup expected = source.Groups[i];
			EditorGroup actual = target.Groups[i];

			Assert.AreEqual(expected.Id, actual.Id);
			Assert.AreSequenceEqual(expected.Tabs.Select(Describe), actual.Tabs.Select(Describe));
			Assert.AreSequenceEqual(expected.RecentTabs.Select(tab => tab.DocumentUri), actual.RecentTabs.Select(tab => tab.DocumentUri));
			Assert.AreEqual(expected.ActiveTab?.DocumentUri, actual.ActiveTab?.DocumentUri);
		}

		EditorArea restored = Assert.ContainsSingle(target.FloatingAreas);

		Assert.AreEqual(window.Id, restored.Id);
		Assert.AreEqual(window.Bounds, restored.Bounds);
		Assert.IsTrue(restored.IsMaximized);
		Assert.IsNull(restored.Tag, "A restore leaves the tag of an area to the host.");
		Assert.AreEqual(Uri("a").ToString(), target.FindTab(Uri("a"))?.Tag);

		static string Describe(EditorTab tab) => $"{tab.DocumentUri}/{tab.IsPinned}/{tab.IsPreview}";
	}

	[TestMethod]
	public void ACapturedState_SurvivesAJsonRoundTrip()
	{
		EditorLayout source = BuildBusyLayout(out _);
		EditorLayoutState state = source.Capture();

		string json = JsonSerializer.Serialize(state);

		EditorLayoutState read =
			JsonSerializer.Deserialize<EditorLayoutState>(json) ?? throw new InvalidOperationException("The state read as null.");

		var target = new EditorLayout();

		target.Restore(read, (_, _) => EditorTabRestoreDecision.Keep());

		Assert.AreEqual(Shape(source), Shape(target));
		Assert.AreEqual(json, JsonSerializer.Serialize(target.Capture()));
	}

	[TestMethod]
	public void Restore_ADocumentThatIsGone_IsDroppedAndTheGroupAndWindowThatHeldOnlyItCollapse()
	{
		EditorLayout source = BuildBusyLayout(out _);
		EditorLayoutState state = source.Capture();

		var target = new EditorLayout();

		// The floating window held "float", the right group held "right", and the active group of the state held "float".
		target.Restore(
			state,

			(tab, _) =>
				tab.DocumentUri == Uri("float").ToString() || tab.DocumentUri == Uri("right").ToString()
					? EditorTabRestoreDecision.Drop
					: EditorTabRestoreDecision.Keep()
		);

		Assert.IsEmpty(target.FloatingAreas);
		Assert.HasCount(2, target.Groups);
		Assert.IsFalse(target.Groups.Any(group => group.Tabs.Count == 0));
		Assert.IsNull(target.FindTab(Uri("float")));
		Assert.IsNull(target.FindTab(Uri("right")));
		Assert.IsTrue(target.Groups.Contains(target.ActiveGroup));
		Assert.IsNotNull(target.ActiveTab, "The active group falls back to a group that holds a tab.");
	}

	[TestMethod]
	public void Restore_WhenNoTabRemains_KeepsOneEmptyGroupInTheMainArea()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();
		var target = new EditorLayout();

		target.Restore(state, (_, _) => EditorTabRestoreDecision.Drop);

		Assert.IsEmpty(target.FloatingAreas);

		EditorGroup only = Assert.ContainsSingle(target.Groups);

		Assert.IsEmpty(only.Tabs);
		Assert.AreSame(only, target.ActiveGroup);
		Assert.AreSame(target.MainArea, only.Area);
	}

	[TestMethod]
	public void Restore_ReplacesTheOldLayoutWithoutAskingAndClosesEveryOldTab()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "view a");
		EditorTab b = layout.Open(Uri("b"), tag: "view b");
		EditorTab gone = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "view gone", documentUri: Uri("gone"));

		EditorGroup oldGroup = a.Group!;

		var state = new EditorLayoutState
		{
			Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Root = Leaf("g1") } },
			Groups = [new EditorGroupState { Id = "g1", Tabs = [new EditorTabState { DocumentUri = Uri("a").ToString() }] }],
		};

		var closed = new List<TabClosedEventArgs>();
		var events = new List<string>();

		layout.TabClosed += (_, e) =>
		{
			closed.Add(e);
			events.Add("closed");
		};

		layout.Changed += (_, _) => events.Add("changed");

		layout.Restore(state, (_, _) => EditorTabRestoreDecision.Keep("new view"));

		Assert.AreSequenceEqual([a, b, gone], closed.Select(e => e.Tab).OrderBy(Name));
		Assert.IsFalse(a.IsOpen);
		Assert.IsFalse(b.IsOpen);
		Assert.IsFalse(gone.IsOpen);
		Assert.AreEqual("closed closed closed changed", string.Join(' ', events));
		Assert.IsFalse(closed.Single(e => e.Tab == a).IsLastTabOfDocument, "The restored layout shows the document again.");
		Assert.IsTrue(closed.Single(e => e.Tab == b).IsLastTabOfDocument);
		Assert.IsTrue(closed.Single(e => e.Tab == gone).IsLastTabOfDocument);
		Assert.AreEqual("new view", layout.FindTab(Uri("a"))?.Tag);
		Assert.ThrowsExactly<ArgumentException>(() => layout.Open(Uri("x"), group: oldGroup));
		Assert.IsEmpty(oldGroup.Tabs);
	}

	[TestMethod]
	public void Restore_AStateThatCannotBeRead_ThrowsAndChangesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");

		string before = Shape(layout);

		int changed = 0;
		int asked = 0;

		layout.Changed += (_, _) => changed++;

		EditorTabRestorer restorer = (_, _) =>
		{
			asked++;
			return EditorTabRestoreDecision.Keep();
		};

		EditorArrangement arrangement = new() { Main = new EditorAreaArrangement { Root = Columns([Leaf("g1"), Leaf("g2")]) } };
		EditorGroupState g1 = new() { Id = "g1", Tabs = [new EditorTabState { DocumentUri = Uri("a").ToString() }] };

		EditorLayoutState[] unreadable =
		[
			new()
			{
				Version = 2,
				Arrangement = arrangement,
				Groups = [g1],
			},

			new()
			{
				Version = 0,
				Arrangement = arrangement,
				Groups = [g1],
			},

			new() { Arrangement = arrangement, Groups = [g1, new EditorGroupState { Id = "other" }] },
			new() { Arrangement = arrangement, Groups = [g1, g1] },

			new()
			{
				Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Root = Columns([Leaf("g1")]) } },
				Groups = [g1],
			},

			new()
			{
				Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Root = new EditorArrangementNode() } },
				Groups = [],
			},

			new()
			{
				Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Root = Columns([Leaf("g1"), Leaf("g1")]) } },
				Groups = [g1],
			},

			new() { Arrangement = arrangement, Groups = [null!] },

			new()
			{
				Arrangement = arrangement,
				Groups = [new EditorGroupState { Id = "g1", Tabs = [new EditorTabState { DocumentUri = Uri("a").ToString() }, null!] }],
			},
		];

		foreach (EditorLayoutState state in unreadable)
			Assert.ThrowsExactly<ArgumentException>(() => layout.Restore(state, restorer));

		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Restore(null!, restorer));
		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Restore(new EditorLayoutState(), null!));

		Assert.AreEqual(before, Shape(layout));
		Assert.AreEqual(0, changed);
		Assert.AreEqual(0, asked, "The restorer is asked only about a state that can be read.");
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void Restore_AFailingRestorer_LeavesTheLayoutAsItWas()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		string before = Shape(layout);

		var state = new EditorLayoutState
		{
			Arrangement = new EditorArrangement { Main = new EditorAreaArrangement { Root = Leaf("g1") } },
			Groups = [new EditorGroupState { Id = "g1", Tabs = [new EditorTabState { DocumentUri = Uri("x").ToString() }] }],
		};

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			layout.Restore(state, (_, _) => throw new InvalidOperationException("The view failed."))
		);

		Assert.ThrowsExactly<InvalidOperationException>(() => layout.Restore(state, (_, _) => null!));
		Assert.AreEqual(before, Shape(layout));
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void Restore_RepairsWhatItCan()
	{
		var layout = new EditorLayout();

		string other = Uri("other").ToString();

		var state = new EditorLayoutState
		{
			Arrangement = new EditorArrangement
			{
				Main = new EditorAreaArrangement
				{
					Root = new EditorArrangementNode
					{
						Orientation = EditorSplitOrientation.Columns,
						Children = [Leaf("g1"), Leaf("g2"), Leaf("g3")],
						Shares = [2, 4, 2],
					},
				},
			},

			Groups =
			[
				new EditorGroupState
				{
					Id = "g1",

					Tabs =
					[
						new EditorTabState { DocumentUri = Uri("a").ToString() },

						new EditorTabState
						{
							DocumentUri = Uri("b").ToString(),
							IsPinned = true,
							IsPreview = true,
						},

						new EditorTabState { DocumentUri = "not a uri" },
						new EditorTabState { DocumentUri = Uri("a").ToString(), IsPinned = true },
						new EditorTabState { DocumentUri = Uri("p").ToString(), IsPreview = true },
						new EditorTabState { DocumentUri = Uri("q").ToString(), IsPreview = true },
					],

					ActiveDocumentUri = Uri("missing").ToString(),
					RecentDocumentUris = [Uri("q").ToString(), "bad", Uri("q").ToString(), Uri("a").ToString()],
				},

				new EditorGroupState
				{
					Id = "g2",
					Tabs = [new EditorTabState { DocumentUri = other }],
					ActiveDocumentUri = other,
				},
			],

			ActiveGroupId = "g3",
		};

		var asked = new List<string>();

		layout.Restore(
			state,

			(tab, group) =>
			{
				asked.Add($"{group}:{tab.DocumentUri}");
				return EditorTabRestoreDecision.Keep();
			}
		);

		// g3 has no state and no tab, so it leaves, and the shares of the rest scale to one.
		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.HasCount(2, root.Children);
		Assert.AreEqual(1.0 / 3, root.Shares[0], 1e-9);
		Assert.AreEqual(2.0 / 3, root.Shares[1], 1e-9);

		EditorGroup g1 = layout.Groups[0];

		Assert.AreEqual("g1", g1.Id);

		Assert.AreSequenceEqual(
			[Uri("b"), Uri("a"), Uri("p"), Uri("q")],
			g1.Tabs.Select(tab => tab.DocumentUri),
			"The pinned tab comes first, and a repeated document is dropped."
		);

		Assert.IsTrue(g1.Tabs[0].IsPinned);
		Assert.IsFalse(g1.Tabs[0].IsPreview, "A pinned tab is no preview.");
		Assert.IsTrue(g1.Tabs[2].IsPreview);
		Assert.IsFalse(g1.Tabs[3].IsPreview, "A group has one preview tab, the first.");
		Assert.AreEqual(Uri("q"), g1.ActiveTab?.DocumentUri, "The first of the recent documents is shown when the active one is gone.");
		Assert.AreSequenceEqual([Uri("q"), Uri("a"), Uri("b"), Uri("p")], g1.RecentTabs.Select(tab => tab.DocumentUri));
		Assert.AreSame(layout.Groups[1], layout.Groups[1].ActiveTab?.Group);
		Assert.AreSame(g1, layout.ActiveGroup, "The saved active group left, so the first group that holds a tab is active.");
		Assert.IsFalse(asked.Any(entry => entry.Contains("not a uri", StringComparison.Ordinal)));
		Assert.HasCount(1, asked.Where(entry => entry.Contains(Uri("a").ToString(), StringComparison.Ordinal)));
	}

	[TestMethod]
	public void Restore_AKeptTabWithNoTag_TakesItLaterThroughSetTag()
	{
		EditorLayoutState state = BuildBusyLayout(out _).Capture();
		var target = new EditorLayout();

		target.Restore(state, (_, _) => EditorTabRestoreDecision.Keep());

		EditorTab tab = target.FindTab(Uri("a")) ?? throw new InvalidOperationException("The tab is missing.");
		int changed = 0;

		target.Changed += (_, _) => changed++;

		Assert.IsNull(tab.Tag);

		target.SetTag(tab, "made later");

		Assert.AreEqual("made later", tab.Tag);
		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void AnEditorTabRestoreDecision_ReadsAsTheHostAnswered()
	{
		Assert.IsFalse(EditorTabRestoreDecision.Drop.IsKept);
		Assert.IsNull(EditorTabRestoreDecision.Drop.Tag);
		Assert.IsTrue(EditorTabRestoreDecision.Keep().IsKept);
		Assert.IsNull(EditorTabRestoreDecision.Keep().Tag);
		Assert.AreEqual("tag", EditorTabRestoreDecision.Keep("tag").Tag);
	}

	[TestMethod]
	public void CurrentVersion_IsTheVersionOfACapturedStateAndOfANewOne_AndNoStateWritesIt()
	{
		EditorLayoutState captured = new EditorLayout().Capture();

		Assert.AreEqual(EditorLayoutState.CurrentVersion, captured.Version);
		Assert.AreEqual(EditorLayoutState.CurrentVersion, new EditorLayoutState().Version);
		Assert.DoesNotContain(nameof(EditorLayoutState.CurrentVersion), JsonSerializer.Serialize(captured));
	}

	[TestMethod]
	public void RestoreAndArrange_RefuseTheVersionAfterTheCurrentOne_AndTakeTheCurrentOne()
	{
		var layout = new EditorLayout();

		_ = layout.Open(Uri("a"), tag: "a");

		EditorLayoutState current = layout.Capture();
		EditorLayoutState newer = current with { Version = EditorLayoutState.CurrentVersion + 1 };

		Assert.ThrowsExactly<ArgumentException>(() => layout.Restore(newer, (_, _) => EditorTabRestoreDecision.Keep()));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Arrange(newer));

		layout.Arrange(current);
		layout.Restore(current, (_, _) => EditorTabRestoreDecision.Keep());

		Assert.IsNotNull(layout.FindTab(Uri("a")));
	}

	// Three groups beside each other, a pinned and a preview tab among them, the second group active, and a maximized floating window.
	private static EditorLayout BuildBusyLayout(out EditorArea window)
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab p = layout.Open(Uri("p"), tag: "p", isPreview: true);

		layout.Pin(b);
		layout.Activate(a);

		EditorTab right = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "right", documentUri: Uri("right"));
		EditorTab below = layout.Split(tab: right, direction: EditorSplitDirection.Down, tag: "below", documentUri: Uri("below"));
		EditorTab floated = layout.Split(tab: below, direction: EditorSplitDirection.Right, tag: "float", documentUri: Uri("float"));

		layout.SetShares(Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root), [3, 1]);

		window = layout.Float(floated, new WindowBounds(X: 100, Y: 120, Width: 640, Height: 480));
		window.IsMaximized = true;

		layout.Activate(right);

		Assert.IsTrue(p.IsPreview);

		return layout;
	}
}
