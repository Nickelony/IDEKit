using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.EditorGroups.Tests;

public sealed partial class EditorLayoutTests
{
	[TestMethod]
	public void Arrange_ThreeColumnsAsRowsWithShares_KeepsTheGroupsAndTheirTabs()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");
		EditorTab c = layout.Split(b, EditorSplitDirection.Right, tag: "c");

		EditorGroup ga = a.Group!;
		EditorGroup gb = b.Group!;
		EditorGroup gc = c.Group!;

		int changed = 0;

		layout.Changed += (_, _) => changed++;

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Rows([Leaf(gc), Leaf(ga), Leaf(gb)], [1, 2, 1]) } });

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreEqual(EditorSplitOrientation.Rows, root.Orientation);
		Assert.AreSequenceEqual([gc, ga, gb], root.Children);
		Assert.AreSequenceEqual([0.25, 0.5, 0.25], root.Shares);
		Assert.AreEqual("a", Names(ga));
		Assert.AreEqual("b", Names(gb));
		Assert.AreEqual("c", Names(gc));
		Assert.AreSame(c, layout.ActiveTab);
		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void Arrange_TheShapeThatTheLayoutHas_ChangesNothingAndRaisesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Split(a, EditorSplitDirection.Down);
		layout.Float(layout.Open(Uri("b")), new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4));

		int changed = 0;

		layout.Changed += (_, _) => changed++;
		layout.Arrange(layout.Capture().Arrangement);

		Assert.AreEqual(0, changed);
		Assert.HasCount(1, layout.FloatingAreas);
	}

	[TestMethod]
	public void Arrange_AGroupTheArrangementOmits_MergesItsTabsIntoTheFirstGroupOfTheMainArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab a2 = layout.Split(a, EditorSplitDirection.Right, tag: "a2");
		EditorTab c = layout.Open(Uri("c"), tag: "c", group: a2.Group);
		EditorTab d = layout.Split(tab: c, direction: EditorSplitDirection.Right, tag: "d", documentUri: Uri("d"));

		EditorGroup first = a.Group!;
		EditorGroup omitted = a2.Group!;

		var closed = new List<TabClosedEventArgs>();
		int changed = 0;

		layout.TabClosed += (_, e) => closed.Add(e);
		layout.Changed += (_, _) => changed++;

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Rows([Leaf(first), Leaf(d.Group!)]) } });

		Assert.AreEqual("a b c", Names(first));
		Assert.AreEqual("d", Names(d.Group!));
		Assert.IsFalse(a2.IsOpen, "The tab of a document the target shows closes.");
		Assert.AreSame(a2, Assert.ContainsSingle(closed).Tab);
		Assert.IsFalse(closed[0].IsLastTabOfDocument);
		Assert.IsTrue(c.IsOpen);
		Assert.AreEqual(1, changed);
		Assert.IsFalse(layout.Groups.Contains(omitted));
		Assert.ThrowsExactly<ArgumentException>(() => layout.Open(Uri("x"), group: omitted));
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void Arrange_TheActiveGroupTheArrangementOmits_ShowsItsActiveTabInTheGroupThatTookItsTabs()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: Uri("b"));
		EditorTab c = layout.Open(documentUri: Uri("c"), tag: "c", group: b.Group, activate: false);

		EditorGroup first = a.Group!;

		layout.Activate(b);

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Columns([Leaf(first), Leaf("empty")]) } });

		Assert.AreSame(first, layout.ActiveGroup);
		Assert.AreSame(b, layout.ActiveTab, "The group that received the tabs shows the tab that the omitted active group showed.");
		Assert.AreSame(b, first.ActiveTab);
		Assert.AreEqual("a b c", Names(first));
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public void Arrange_AGroupIdTheLayoutLacks_CreatesAnEmptyGroupThatStays()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorGroup first = a.Group!;

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Columns([Leaf(first), Leaf("new")]) } });

		EditorGroup created = layout.Groups[1];

		Assert.AreEqual("new", created.Id);
		Assert.IsEmpty(created.Tabs);
		Assert.AreSame(layout.MainArea, created.Area);

		layout.Arrange(layout.Capture().Arrangement);

		Assert.HasCount(2, layout.Groups, "An empty group stays until the next arrangement omits it.");

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Leaf(first) } });

		Assert.AreSame(first, Assert.ContainsSingle(layout.Groups));
	}

	[TestMethod]
	public void Arrange_FloatingAreas_MatchByIdAndKeepTheirTag()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");
		EditorTab c = layout.Open(Uri("c"), tag: "c");

		EditorArea one = layout.Float(b);
		EditorArea two = layout.Float(c);

		one.Tag = "window one";
		two.Tag = "window two";

		EditorGroup gb = b.Group!;
		EditorGroup gc = c.Group!;

		layout.Arrange(
			new EditorArrangement
			{
				Main = new EditorAreaArrangement { Root = Leaf(a.Group!) },

				Floating =
				[
					new EditorAreaArrangement
					{
						Id = two.Id,
						Root = Leaf(gc),
						Bounds = new WindowBounds(X: 1, Y: 2, Width: 30, Height: 40),
						IsMaximized = true,
					},

					new EditorAreaArrangement { Root = Leaf(gb) },
				],
			}
		);

		Assert.HasCount(2, layout.FloatingAreas);
		Assert.AreSame(two, layout.FloatingAreas[0]);
		Assert.AreEqual("window two", two.Tag);
		Assert.AreEqual(new WindowBounds(X: 1, Y: 2, Width: 30, Height: 40), two.Bounds);
		Assert.IsTrue(two.IsMaximized);
		Assert.AreNotSame(one, layout.FloatingAreas[1], "An area with no id is a new area.");
		Assert.AreSame(layout.FloatingAreas[1], gb.Area);
		Assert.AreNotEqual(one.Id, layout.FloatingAreas[1].Id);
		Assert.AreEqual("a", Names(a.Group!));
	}

	[TestMethod]
	public void Arrange_AFloatingAreaTheArrangementOmits_LeavesAndItsTabsMerge()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Open(Uri("b"), tag: "b");

		EditorArea area = layout.Float(b);

		layout.Arrange(new EditorArrangement { Main = new EditorAreaArrangement { Root = Leaf(a.Group!) } });

		Assert.IsEmpty(layout.FloatingAreas);
		Assert.AreEqual("a b", Names(a.Group!));
		Assert.AreSame(a.Group, b.Group);
		Assert.IsNotNull(area);
	}

	[TestMethod]
	public void Arrange_AFloatingAreaTheLayoutLacks_IsCreatedWithItsIdAndPlace()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));

		layout.Arrange(
			new EditorArrangement
			{
				Main = new EditorAreaArrangement { Root = Leaf(a.Group!) },

				Floating =
				[
					new EditorAreaArrangement
					{
						Id = "window",
						Root = Leaf("floating"),
						Bounds = new WindowBounds(X: 5, Y: 6, Width: 7, Height: 8),
					},
				],
			}
		);

		EditorArea area = Assert.ContainsSingle(layout.FloatingAreas);

		Assert.AreEqual("window", area.Id);
		Assert.AreEqual(new WindowBounds(X: 5, Y: 6, Width: 7, Height: 8), area.Bounds);
		Assert.AreEqual("floating", Assert.IsInstanceOfType<EditorGroup>(area.Root).Id);
	}

	[TestMethod]
	public void Arrange_ASplitInsideASplitOfItsOrientation_JoinsItIntoItsParent()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);
		EditorTab c = layout.Split(b, EditorSplitDirection.Right);

		layout.Arrange(
			new EditorArrangement
			{
				Main = new EditorAreaArrangement { Root = Columns([Leaf(a.Group!), Columns([Leaf(b.Group!), Leaf(c.Group!)], [1, 3])], [1, 1]) },
			}
		);

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(layout.MainArea.Root);

		Assert.AreSequenceEqual([a.Group, b.Group, c.Group], root.Children);
		Assert.AreSequenceEqual([0.5, 0.125, 0.375], root.Shares);
	}

	[TestMethod]
	public void Arrange_CanNameTheMainAreaAndMoveAGroupToAFloatingArea()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"));
		EditorTab b = layout.Split(a, EditorSplitDirection.Right);

		layout.Arrange(
			new EditorArrangement
			{
				Main = new EditorAreaArrangement { Id = "editors", Root = Leaf(a.Group!) },
				Floating = [new EditorAreaArrangement { Id = "w", Root = Leaf(b.Group!) }],
			}
		);

		Assert.AreEqual("editors", layout.MainArea.Id);
		Assert.AreSame(layout.FloatingAreas[0], b.Group!.Area);
		Assert.AreEqual("w", b.Group.Area.Id);
	}

	[TestMethod]
	public void Arrange_ATargetTheLayoutCannotRead_ThrowsAndChangesNothing()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(Uri("a"), tag: "a");
		EditorTab b = layout.Split(a, EditorSplitDirection.Right, tag: "b");

		EditorGroup ga = a.Group!;
		EditorGroup gb = b.Group!;

		string before = Shape(layout);
		int changed = 0;

		layout.Changed += (_, _) => changed++;

		static EditorAreaArrangement Main(EditorArrangementNode root) => new() { Root = root };

		EditorArrangementNode[] unreadable =
		[
			new(),

			new()
			{
				GroupId = ga.Id,
				Orientation = EditorSplitOrientation.Columns,
				Children = [Leaf(gb)],
			},

			new() { GroupId = ga.Id, Shares = [1] },
			new() { Orientation = EditorSplitOrientation.Columns, Children = [Leaf(ga)] },
			new() { Orientation = EditorSplitOrientation.Columns, Children = [] },
			new() { Orientation = EditorSplitOrientation.Columns },
			new() { Children = [Leaf(ga), Leaf(gb)] },
			new() { Orientation = (EditorSplitOrientation)7, Children = [Leaf(ga), Leaf(gb)] },
			Columns([Leaf(ga), Leaf(gb)], [1]),
			Columns([Leaf(ga), Leaf(gb)], [1, 0]),
			Columns([Leaf(ga), Leaf(gb)], [1, -2]),
			Columns([Leaf(ga), Leaf(gb)], [1, double.NaN]),
			Columns([Leaf(ga), Leaf(gb)], [double.PositiveInfinity, 1]),
			Columns([Leaf(ga), Leaf(ga)]),
			Columns([Leaf(ga), Leaf("")]),
			Columns([Leaf(ga), null!]),
		];

		foreach (EditorArrangementNode root in unreadable)
			Assert.ThrowsExactly<ArgumentException>(() => layout.Arrange(new EditorArrangement { Main = Main(root) }), Describe(root));

		Assert.ThrowsExactly<ArgumentException>(() => layout.Arrange(new EditorArrangement { Main = Main(Leaf(ga)), Floating = [Main(Leaf(ga))] }));

		Assert.ThrowsExactly<ArgumentException>(() =>
			layout.Arrange(
				new EditorArrangement
				{
					Main = Main(Leaf(ga)),
					Floating = [new EditorAreaArrangement { Id = "w", Root = Leaf(gb) }, new EditorAreaArrangement { Id = "w", Root = Leaf("c") }],
				}
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			layout.Arrange(
				new EditorArrangement
				{
					Main = new EditorAreaArrangement { Id = "w", Root = Leaf(ga) },
					Floating = [new EditorAreaArrangement { Id = "w", Root = Leaf(gb) }],
				}
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			layout.Arrange(
				new EditorArrangement
				{
					Main = new EditorAreaArrangement { Id = " ", Root = Leaf(ga) },
				}
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			layout.Arrange(
				new EditorArrangement
				{
					Main = new EditorAreaArrangement { Root = Leaf(ga), Bounds = new WindowBounds(X: 0, Y: 0, Width: 1, Height: 1) },
				}
			)
		);

		Assert.ThrowsExactly<ArgumentException>(() =>
			layout.Arrange(
				new EditorArrangement
				{
					Main = new EditorAreaArrangement { Root = Leaf(ga), IsMaximized = true },
				}
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => layout.Arrange((EditorArrangement)null!));

		Assert.AreEqual(before, Shape(layout));
		Assert.AreEqual(0, changed);
		Assert.AreEqual("a", Names(ga));
		Assert.AreEqual("b", Names(gb));
	}

	private static EditorArrangementNode Leaf(EditorGroup group) => Leaf(group.Id);

	private static EditorArrangementNode Leaf(string id) => new() { GroupId = id };

	private static EditorArrangementNode Columns(IReadOnlyList<EditorArrangementNode> children, IReadOnlyList<double>? shares = null)
	{
		return new()
		{
			Orientation = EditorSplitOrientation.Columns,
			Children = children,
			Shares = shares,
		};
	}

	private static EditorArrangementNode Rows(IReadOnlyList<EditorArrangementNode> children, IReadOnlyList<double>? shares = null)
	{
		return new()
		{
			Orientation = EditorSplitOrientation.Rows,
			Children = children,
			Shares = shares,
		};
	}

	private static string Describe(EditorArrangementNode? node) =>
		node is null ? "null node" : $"{node.GroupId}/{node.Orientation}/{node.Children?.Count}/{node.Shares?.Count}";

	// A text of the places of the groups, so two layouts or two moments of one layout compare.
	private static string Shape(EditorLayout layout)
	{
		return string.Join(
			';',
			new[] { layout.MainArea }.Concat(layout.FloatingAreas).Select(area => $"{area.Id}:{area.Bounds}:{area.IsMaximized}:{ShapeOf(area.Root)}")
		);
	}

	private static string ShapeOf(EditorLayoutNode node)
	{
		return node switch
		{
			EditorSplit split =>
				$"{split.Orientation}({string.Join(',', split.Children.Zip(split.Shares, (child, size) => $"{ShapeOf(child)}={size:0.####}"))})",

			EditorGroup group =>
				$"{group.Id}[{string.Join('+', group.Tabs.Select(tab => $"{tab.DocumentUri}{(tab.IsPinned ? "!" : string.Empty)}{(tab.IsPreview ? "?" : string.Empty)}"))}]",

			_ => "?",
		};
	}
}
