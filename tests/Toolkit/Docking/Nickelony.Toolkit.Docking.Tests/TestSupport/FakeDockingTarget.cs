using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Docking.Tests;

/// <summary>
/// A docking library of the test: a main window and floating windows of panes of documents, edited by gestures
/// that do what the real libraries do when a person drags a tab, and realized from a snapshot the way an adapter
/// realizes it.
/// </summary>
/// <remarks>
/// A gesture edits the model and raises <see cref="Changed"/>, which a test connects to the synchronizer.
/// The model removes an empty pane, unless <see cref="KeepsEmptyPanes"/> says it keeps it, and a split
/// left with one child, and it nests a split of the orientation of its parent the way a drop does, so the layout
/// has to normalize it.
/// </remarks>
internal sealed class FakeDockingTarget : IDockingTarget
{
	private readonly List<Window> _floating = [];

	private Pane? _focused;

	/// <summary>Raised after every gesture, as the events of a library are.</summary>
	public event Action? Changed;

	public Window Main { get; } = new() { IsMain = true };

	public IReadOnlyList<Window> Floating => _floating;

	/// <summary>The pane that has the focus, or <see langword="null"/> while a panel does.</summary>
	public Pane? Focused
	{
		get => _focused;
		set
		{
			_focused = value;
			LastFocused = value ?? LastFocused;
		}
	}

	/// <summary>The pane that last had the focus, which a panel that took the focus does not change.</summary>
	public Pane? LastFocused { get; private set; }

	/// <summary>The number of times that <see cref="Apply"/> ran.</summary>
	public int RealizeCount { get; private set; }

	/// <summary>
	/// The gestures that <see cref="Apply"/> runs raise <see cref="Changed"/> too, as the events of a real
	/// library do.
	/// </summary>
	public bool RaisesChangedWhileRealizing { get; set; }

	/// <summary>
	/// A pane that loses its last document stays in its window, as a document dock of Dock
	/// does when it is not collapsable.
	/// </summary>
	public bool KeepsEmptyPanes { get; set; }

	/// <summary>Makes <see cref="Capture"/> throw, as a library does that cannot be read.</summary>
	public bool FailsToDescribe { get; set; }

	/// <summary>
	/// Makes <see cref="Apply"/> throw before it changes the library, as a hook of the host does that fails.
	/// </summary>
	public bool FailsToRealize { get; set; }

	public DockingSnapshot Capture()
	{
		if (FailsToDescribe)
			throw new InvalidOperationException("The library cannot be read.");

		return new DockingSnapshot
		{
			Main = DescribeWindow(Main),
			Floating = [.. _floating.Select(DescribeWindow)],
			ActivePaneKey = Focused,
			LastActivePaneKey = LastFocused,
		};
	}

	public void Apply(DockingSnapshot wanted, DockingMap map)
	{
		if (FailsToRealize)
			throw new InvalidOperationException("The library cannot be changed.");

		RealizeCount++;

		Dictionary<object, Document> documents = new(ReferenceEqualityComparer.Instance);

		foreach (Pane pane in AllPanes())
		{
			foreach (Document document in pane.Documents)
				documents[document] = document;
		}

		Main.Root = Build(wanted.Main.Root, map, documents);

		_floating.Clear();

		foreach (DockingAreaSnapshot area in wanted.Floating)
		{
			Window window = area.Key as Window ?? new Window();

			if (area.Key is null && area.Area is { } layoutArea)
				map.Bind(layoutArea, window);

			window.Root = Build(area.Root, map, documents);
			window.Bounds = area.Bounds;
			window.IsMaximized = area.IsMaximized;

			_floating.Add(window);
		}

		Focused = (wanted.ActiveGroup is { } group ? map.KeyOf(group) : wanted.ActivePaneKey) as Pane;

		if (RaisesChangedWhileRealizing)
			Changed?.Invoke();
	}

	/// <summary>Lists the panes of every window.</summary>
	public IEnumerable<Pane> AllPanes() => Windows().SelectMany(window => Panes(window.Root));

	/// <summary>
	/// Describes the library as a line of text, so a test compares what a person would see: panes in brackets,
	/// splits as columns or rows.
	/// </summary>
	public string Show()
	{
		string floating = string.Concat(_floating.Select(window => $" | window {Text(window.Root)}"));
		return Text(Main.Root) + floating;
	}

	/// <summary>Drops a document into the strip of a pane.</summary>
	public void MoveDocument(Document document, Pane target, int index)
	{
		RemoveDocument(document);

		int place = Math.Clamp(index, 0, target.Documents.Count);

		target.Documents.Insert(place, document);
		target.Selected = document;

		Raise();
	}

	/// <summary>Drops a document on an edge of a pane, which gives it a pane of its own beside the target.</summary>
	public void DropOnEdge(Document document, Pane target, EditorSplitDirection edge)
	{
		RemoveDocument(document);

		var pane = new Pane();

		pane.Documents.Add(document);
		pane.Selected = document;

		InsertBeside(target, pane, edge);
		Raise();
	}

	/// <summary>Tears a document out of its strip into a window of its own with a pane the library makes.</summary>
	public Window FloatDocument(Document document, WindowBounds? bounds = null)
	{
		RemoveDocument(document);

		var pane = new Pane();

		pane.Documents.Add(document);
		pane.Selected = document;

		var window = new Window { Root = pane, Bounds = bounds };

		_floating.Add(window);

		Raise();

		return window;
	}

	/// <summary>
	/// Floats a pane itself with its documents, as Dock does when the only document of a pane floats.
	/// </summary>
	public Window FloatPane(Pane pane, WindowBounds? bounds = null)
	{
		Remove(pane);

		var window = new Window { Root = pane, Bounds = bounds };

		pane.Parent = null;
		_floating.Add(window);

		Raise();

		return window;
	}

	/// <summary>Docks a whole window on an edge of a pane, which inserts the subtree of its panes.</summary>
	public void DockWindowOnEdge(Window window, Pane target, EditorSplitDirection edge)
	{
		FakeNode root = window.Root ?? throw new InvalidOperationException("The window is empty.");

		_ = _floating.Remove(window);

		window.Root = null;
		root.Parent = null;

		InsertBeside(target, root, edge);
		Raise();
	}

	public void Select(Document document)
	{
		Pane pane = AllPanes().Single(candidate => candidate.Documents.Contains(document));

		pane.Selected = document;
		Focused = pane;

		Raise();
	}

	/// <summary>Selects a document in its pane while another pane keeps the focus.</summary>
	public void SelectInBackground(Document document)
	{
		AllPanes().Single(candidate => candidate.Documents.Contains(document)).Selected = document;
		Raise();
	}

	public void Focus(Pane pane)
	{
		Focused = pane;
		Raise();
	}

	/// <summary>Moves the focus to a panel, which no pane of the editor area has then.</summary>
	public void FocusPanel()
	{
		Focused = null;
		Raise();
	}

	public void ResizeSplit(Split split, params double[] shares)
	{
		split.Shares.Clear();
		split.Shares.AddRange(shares);

		Raise();
	}

	public void SetBounds(Window window, WindowBounds bounds)
	{
		window.Bounds = bounds;
		Raise();
	}

	public Document? FindDocument(string title) => AllPanes().SelectMany(pane => pane.Documents).FirstOrDefault(document => document.Title == title);

	private static IEnumerable<Pane> Panes(FakeNode? node)
	{
		if (node is Pane pane)
		{
			yield return pane;
		}
		else if (node is Split split)
		{
			foreach (Pane nested in split.Children.SelectMany(Panes))
				yield return nested;
		}
	}

	private static string Text(FakeNode? node)
	{
		return node switch
		{
			Pane pane => "["
				+ string.Join(' ', pane.Documents.Select(document => document == pane.Selected ? "*" + document.Title : document.Title))
				+ "]",

			Split split => (split.Orientation == EditorSplitOrientation.Columns ? "cols(" : "rows(")
				+ string.Join(' ', split.Children.Select(Text))
				+ ")",

			_ => "-",
		};
	}

	private void Raise() => Changed?.Invoke();

	private Window[] Windows() => [Main, .. _floating];

	private DockingAreaSnapshot DescribeWindow(Window window)
	{
		return new DockingAreaSnapshot
		{
			Key = window.IsMain ? null : window,
			Root = DescribeNode(window.Root),
			Bounds = window.Bounds,
			IsMaximized = window.IsMaximized,
		};
	}

	private static DockingNodeSnapshot DescribeNode(FakeNode? node)
	{
		return node switch
		{
			Pane pane => new DockingNodeSnapshot
			{
				Pane = new DockingPaneSnapshot
				{
					Key = pane,
					Tabs = [.. pane.Documents.Select(document => new DockingTabSnapshot { Key = document })],
					ActiveIndex = pane.Selected is null ? -1 : pane.Documents.IndexOf(pane.Selected),
				},
			},

			Split split => new DockingNodeSnapshot
			{
				Orientation = split.Orientation,
				Children = [.. split.Children.Select(DescribeNode)],
				Shares = [.. split.Shares],
			},

			_ => new DockingNodeSnapshot(),
		};
	}

	private static FakeNode? Build(DockingNodeSnapshot node, DockingMap map, Dictionary<object, Document> documents)
	{
		if (node.Pane is { } snapshot)
		{
			Pane pane = snapshot.Key as Pane ?? new Pane();

			if (snapshot.Key is null && snapshot.Group is { } group)
				map.Bind(group, pane);

			pane.Documents.Clear();
			pane.Parent = null;

			foreach (DockingTabSnapshot tab in snapshot.Tabs)
			{
				Document document = tab.Key is { } key && documents.TryGetValue(key, out Document? known) ? known : new Document();

				if (tab.Key is null && tab.Tab is { } layoutTab)
					map.Bind(layoutTab, document);

				document.Title = tab.Tab?.Tag as string ?? document.Title;
				pane.Documents.Add(document);
			}

			pane.Selected = snapshot.ActiveIndex >= 0 ? pane.Documents[snapshot.ActiveIndex] : null;

			return pane;
		}

		if (node.Children is not { } children || node.Orientation is not { } orientation)
			return null;

		var split = new Split { Orientation = orientation };
		IReadOnlyList<double> shares = DockingNodeSnapshot.NormalizeShares(node.Shares, children.Count);

		for (int i = 0; i < children.Count; i++)
		{
			if (Build(children[i], map, documents) is { } child)
			{
				child.Parent = split;

				split.Children.Add(child);
				split.Shares.Add(shares[i]);
			}
		}

		return split;
	}

	private Window WindowOf(FakeNode node)
	{
		FakeNode top = node;

		while (top.Parent is { } parent)
			top = parent;

		return Windows().First(window => ReferenceEquals(window.Root, top));
	}

	private void RemoveDocument(Document document)
	{
		Pane pane = AllPanes().Single(candidate => candidate.Documents.Contains(document));

		_ = pane.Documents.Remove(document);

		if (ReferenceEquals(pane.Selected, document))
			pane.Selected = pane.Documents.LastOrDefault();

		if (pane.Documents.Count == 0 && !KeepsEmptyPanes)
			Remove(pane);
	}

	// Takes a node out of its window and collapses what it leaves: a split of one child is that child, and an empty floating window closes.
	private void Remove(FakeNode node)
	{
		Window window = WindowOf(node);

		if (node.Parent is not { } parent)
		{
			window.Root = null;

			if (!window.IsMain)
				_ = _floating.Remove(window);

			return;
		}

		int index = parent.Children.IndexOf(node);

		parent.Children.RemoveAt(index);
		parent.Shares.RemoveAt(index);

		node.Parent = null;

		if (parent.Children.Count == 1)
		{
			FakeNode only = parent.Children[0];

			if (parent.Parent is { } grandparent)
			{
				int place = grandparent.Children.IndexOf(parent);

				grandparent.Children[place] = only;
				only.Parent = grandparent;
			}
			else
			{
				window.Root = only;
				only.Parent = null;
			}
		}
	}

	// Puts a node beside a pane, the way a library does on a drop: a sibling when the parent has the orientation, and a new split otherwise.
	private void InsertBeside(Pane target, FakeNode node, EditorSplitDirection edge)
	{
		EditorSplitOrientation orientation = edge is EditorSplitDirection.Right or EditorSplitDirection.Left
			? EditorSplitOrientation.Columns
			: EditorSplitOrientation.Rows;

		bool isAfter = edge is EditorSplitDirection.Right or EditorSplitDirection.Down;
		Window window = WindowOf(target);

		if (target.Parent is { } parent && parent.Orientation == orientation)
		{
			int index = parent.Children.IndexOf(target);
			int place = isAfter ? index + 1 : index;

			double half = parent.Shares[index] / 2;

			parent.Shares[index] = half;

			parent.Children.Insert(place, node);
			parent.Shares.Insert(place, half);

			node.Parent = parent;

			return;
		}

		var split = new Split { Orientation = orientation };

		if (target.Parent is { } outer)
		{
			outer.Children[outer.Children.IndexOf(target)] = split;
			split.Parent = outer;
		}
		else
		{
			window.Root = split;
		}

		split.Children.AddRange(isAfter ? [target, node] : [node, target]);
		split.Shares.AddRange([0.5, 0.5]);

		target.Parent = split;
		node.Parent = split;
	}

	internal abstract class FakeNode
	{
		public Split? Parent { get; set; }
	}

	internal sealed class Pane : FakeNode
	{
		public List<Document> Documents { get; } = [];
		public Document? Selected { get; set; }
	}

	internal sealed class Split : FakeNode
	{
		public EditorSplitOrientation Orientation { get; set; }

		public List<FakeNode> Children { get; } = [];

		public List<double> Shares { get; } = [];
	}

	internal sealed class Document
	{
		public string Title { get; set; } = string.Empty;
	}

	internal sealed class Window
	{
		public bool IsMain { get; init; }

		public FakeNode? Root { get; set; }

		public WindowBounds? Bounds { get; set; }

		public bool IsMaximized { get; set; }
	}
}
