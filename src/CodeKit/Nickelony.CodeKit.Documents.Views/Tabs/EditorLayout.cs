using System.ComponentModel;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Tabs;

/// <summary>
/// Holds the editor groups of an editor area, how they are arranged and the tabs of each, so a host draws tabs from state it does not keep itself.
/// </summary>
/// <remarks>
/// <para>
/// A layout always holds one group, which may be empty. <see cref="Split"/> adds a group beside another and shows the same document in it with a tab
/// of its own, so one document can have a tab, and a view, in several groups. A group that loses its last tab leaves the layout and its sibling
/// takes its room, unless it is the only group. A tab that is closed leaves <see cref="EditorGroup.ActiveTab"/> on the tab shown most recently
/// before it.
/// </para>
/// <para>
/// The layout is engine-free and creates no view: the host makes the view of a tab before it calls <see cref="Open"/> or <see cref="Split"/>,
/// keeps it in <see cref="EditorTab.Tag"/>, and disposes it when <see cref="TabClosed"/> reports the tab. Documents are told apart under the identity
/// policy of the constructor, so a tab and a store record that name one document match. A layout belongs to the thread of the editors it describes
/// and is not thread-safe. <see cref="EditorTabCloser"/> applies the close rules and asks the host about unsaved documents.
/// </para>
/// <para>
/// An operation changes the layout first and raises <see cref="TabClosed"/> for each tab it closed, then <see cref="Changed"/> once, so a handler
/// reads a layout that is whole. A handler may call the layout again, and a fault of a handler reaches the caller of the operation.
/// </para>
/// </remarks>
public sealed class EditorLayout
{
	private readonly DocumentUriComparer _documents;
	private readonly List<EditorGroup> _recentGroups = [];
	private readonly List<TabClosedEventArgs> _closed = [];

	private EditorGroup _activeGroup;
	private bool _isChanged;

	/// <param name="identityPolicy">
	/// Decides which spellings of a document URI name one document, or <see langword="null"/> for the policy of the current platform. A host passes
	/// the policy of its document store.
	/// </param>
	public EditorLayout(DocumentIdentityPolicy? identityPolicy = null)
	{
		_documents = (identityPolicy ?? new DocumentIdentityPolicy()).Comparer;

		var first = new EditorGroup(this);

		Root = first;
		_activeGroup = first;
		_recentGroups.Add(first);
	}

	/// <summary>Raised after an operation changed a tab, a group, the arrangement or what is active.</summary>
	/// <remarks>
	/// An operation raises it once, on the thread that made the call, and raises nothing when it changed nothing.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>Raised for each tab that left the layout, before <see cref="Changed"/>.</summary>
	/// <remarks>
	/// A tab that moved to another group did not close, and a tab that moved into a group that already showed its document did.
	/// </remarks>
	public event EventHandler<TabClosedEventArgs>? TabClosed;

	/// <summary>The arrangement: one group, or the split that holds every group.</summary>
	public EditorLayoutNode Root { get; private set; }

	/// <summary>Every group, from the first part of each split to the second, which is left to right and top to bottom.</summary>
	public IReadOnlyList<EditorGroup> Groups => [.. EnumerateGroups(Root)];

	/// <summary>The group that has the focus, which the commands that act on the active tab follow.</summary>
	public EditorGroup ActiveGroup => _activeGroup;

	/// <summary>The tab shown by <see cref="ActiveGroup"/>, or <see langword="null"/> while that group holds none.</summary>
	public EditorTab? ActiveTab => _activeGroup.ActiveTab;

	/// <summary>Finds the tab that shows a document.</summary>
	/// <param name="documentUri">The document to look for.</param>
	/// <param name="group">
	/// The group to look in, or <see langword="null"/> to look in <see cref="ActiveGroup"/> first and then in the other groups in layout order.
	/// </param>
	/// <returns>The tab, or <see langword="null"/> when no tab of the groups shows the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a group of this layout.</exception>
	public EditorTab? FindTab(DocumentUri documentUri, EditorGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (group is not null)
			return FindTabIn(RequireGroup(group), documentUri);

		if (FindTabIn(_activeGroup, documentUri) is { } active)
			return active;

		return EnumerateGroups(Root).Select(other => FindTabIn(other, documentUri)).FirstOrDefault(tab => tab is not null);
	}

	/// <summary>Lists every tab that shows a document, in layout order.</summary>
	/// <param name="documentUri">The document to look for.</param>
	/// <returns>The tabs, one for each group that shows the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<EditorTab> FindTabs(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return [.. EnumerateGroups(Root).Select(group => FindTabIn(group, documentUri)).OfType<EditorTab>()];
	}

	/// <summary>Shows a document in a group, which keeps its tab when it has one and otherwise gets a new unpinned tab.</summary>
	/// <param name="documentUri">The document to show.</param>
	/// <param name="tag">The host's object for a new tab, which an existing tab keeps instead.</param>
	/// <param name="group">The group that shows the document, or <see langword="null"/> for <see cref="ActiveGroup"/>.</param>
	/// <param name="activate">Whether the tab becomes the one its group shows and the group becomes the active group.</param>
	/// <param name="index">
	/// The place of a new tab in the strip, kept after the pinned tabs, or <see langword="null"/> for the end. An existing tab stays
	/// where it is, and a new preview tab that replaces another takes the place of the one it replaces.
	/// </param>
	/// <param name="isPreview">
	/// Whether the tab is a preview tab, which replaces the preview tab the group holds already and which a person keeps open
	/// by editing it, pinning it, or opening the document again without this flag.
	/// </param>
	/// <returns>The tab that shows the document in the group.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a group of this layout.</exception>
	/// <remarks>
	/// The first tab of an empty group is shown whatever <paramref name="activate"/> says,
	/// so a group that holds a tab always shows one. A host that makes a view for a new tab calls <see cref="FindTab"/> first,
	/// so it makes none for a document the group already shows. A document that the group shows already keeps its tab: a preview tab
	/// that is opened without <paramref name="isPreview"/> stays open from then on, and an open tab never becomes a preview. The replaced tab closes
	/// without a question, so a host calls <see cref="KeepOpen"/> on the first edit of a preview tab.
	/// </remarks>
	public EditorTab Open(
		DocumentUri documentUri,
		object? tag = null,
		EditorGroup? group = null,
		bool activate = true,
		int? index = null,
		bool isPreview = false
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		EditorGroup target = group is null ? _activeGroup : RequireGroup(group);

		if (FindTabIn(target, documentUri) is { } existing)
		{
			if (!isPreview && existing.IsPreview)
			{
				existing.IsPreview = false;
				_isChanged = true;
			}

			if (activate)
				Show(target, existing);

			Publish();

			return existing;
		}

		var tab = new EditorTab(documentUri, tag, isPinned: false);
		EditorTab? replaced = isPreview ? target.TabList.Find(static other => other.IsPreview) : null;

		// The new tab goes in before the old one goes out, so a group whose only tab is the preview tab stays in the layout.
		Attach(target, tab, index ?? (replaced is null ? null : target.TabList.IndexOf(replaced)));

		if (replaced is not null)
			Close(target, replaced);

		tab.IsPreview = isPreview;

		if (activate || target.TabList.Count == 1)
			Show(target, tab);

		Publish();

		return tab;
	}

	/// <summary>Makes a preview tab a tab that the next preview does not replace.</summary>
	/// <param name="tab">The tab to keep open; a tab that is no preview changes nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	public void KeepOpen(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		RequireTab(tab);

		if (tab.IsPreview)
		{
			tab.IsPreview = false;
			_isChanged = true;
		}

		Publish();
	}

	/// <summary>Makes a tab the one its group shows and its group the active group.</summary>
	/// <param name="tab">The tab to show.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <remarks>
	/// Showing a tab moves it to the front of <see cref="EditorGroup.RecentTabs"/>. A tab that is already shown in the active group changes nothing.
	/// </remarks>
	public void Activate(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup group = RequireTab(tab);

		Show(group, tab);
		Publish();
	}

	/// <summary>Shows a tab of the active group by its place in the order of use, as a switch between recent tabs does.</summary>
	/// <param name="step">
	/// What <see cref="EditorGroup.GetRecentTab"/> takes: 1 is the tab shown before the active one, and -1 is the one shown least recently.
	/// </param>
	/// <returns>The tab that is shown now, or <see langword="null"/> when the active group holds fewer than two tabs.</returns>
	public EditorTab? ActivateRecent(int step)
	{
		if (_activeGroup.GetRecentTab(step) is not { } tab)
			return null;

		Show(_activeGroup, tab);
		Publish();

		return tab;
	}

	/// <summary>Pins a tab, which moves it to the end of the pinned tabs of its group.</summary>
	/// <param name="tab">The tab to pin.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	public void Pin(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup group = RequireTab(tab);

		if (!tab.IsPinned)
			Repin(group, tab, isPinned: true);

		Publish();
	}

	/// <summary>Unpins a tab, which moves it to the first place after the pinned tabs of its group.</summary>
	/// <param name="tab">The tab to unpin.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	public void Unpin(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup group = RequireTab(tab);

		if (tab.IsPinned)
			Repin(group, tab, isPinned: false);

		Publish();
	}

	/// <summary>Moves a tab along its strip, or to another group, where it keeps its pin and becomes the shown tab.</summary>
	/// <param name="tab">The tab to move.</param>
	/// <param name="group">The group the tab ends in, which is its own group to reorder the strip.</param>
	/// <param name="index">
	/// The place of the tab in the strip after the move, kept among the pinned tabs for a pinned tab
	/// and after them otherwise, or <see langword="null"/> for the end of its kind.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> or <paramref name="group"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or <paramref name="group"/> is not a group of this layout.</exception>
	/// <remarks>
	/// Moving a tab within its group leaves the shown tab alone. A group that is left empty closes. A tab that moves into a group that already shows
	/// its document closes, because a group holds one tab of a document, and the tab of that group is shown.
	/// </remarks>
	public void Move(EditorTab tab, EditorGroup group, int? index = null)
	{
		ArgumentNullException.ThrowIfNull(tab);
		ArgumentNullException.ThrowIfNull(group);

		EditorGroup source = RequireTab(tab);
		RequireGroup(group);

		if (source == group)
		{
			Reorder(source, tab, index);
		}
		else if (FindTabIn(group, tab.DocumentUri) is { } shown)
		{
			Close(source, tab);
			Show(group, shown);
		}
		else
		{
			Detach(source, tab);

			// A group has one preview tab, so the one that arrives is kept.
			if (tab.IsPreview && group.TabList.Exists(static other => other.IsPreview))
				tab.IsPreview = false;

			Attach(group, tab, index);
			Show(group, tab);
		}

		Publish();
	}

	/// <summary>
	/// Splits the group of a tab, shows a document in the new group, which is the document of the tab by default, and makes that tab the shown one.
	/// </summary>
	/// <param name="tab">The tab whose document the new group shows.</param>
	/// <param name="kind">Where the new group stands in relation to the group that was split.</param>
	/// <param name="tag">The host's object for the tab of the new group, such as a view made for it.</param>
	/// <param name="documentUri">The document the new group shows, or <see langword="null"/> for the document of <paramref name="tab"/>.</param>
	/// <returns>The new unpinned tab, which is the only tab of the new group.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <exception cref="InvalidEnumArgumentException"><paramref name="kind"/> is not a member of <see cref="EditorSplitKind"/>.</exception>
	/// <remarks>
	/// The tab of the original group stays where it is, so a split of the same document leaves it two tabs that each need a view
	/// of their own. A split of a group that is already half of a split nests a new split in its place.
	/// </remarks>
	public EditorTab Split(EditorTab tab, EditorSplitKind kind, object? tag = null, DocumentUri? documentUri = null)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup source = RequireTab(tab);

		if (kind is not (EditorSplitKind.Right or EditorSplitKind.Down))
			throw new InvalidEnumArgumentException(nameof(kind), (int)kind, typeof(EditorSplitKind));

		var created = new EditorGroup(this);
		var split = new EditorSplit(kind, source, created);

		ReplaceNode(source, split);

		source.Parent = split;
		created.Parent = split;

		_recentGroups.Add(created);

		var shown = new EditorTab(documentUri ?? tab.DocumentUri, tag, isPinned: false);

		Attach(created, shown, index: null);
		Show(created, shown);

		Publish();

		return shown;
	}

	/// <summary>Takes a tab out of the layout, which asks nothing about unsaved text.</summary>
	/// <param name="tab">The tab to close.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A tab that is closed already is ignored. When the tab was the shown one of its group, the group shows the tab used
	/// most recently before it. <see cref="EditorTabCloser"/> asks the host first and is the way to close a tab that shows unsaved text.
	/// </remarks>
	public void Remove(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		if (tab.Group is null)
			return;

		Close(RequireTab(tab), tab);
		Publish();
	}

	/// <summary>Points the tabs of a document at the URI it has after a rename or a save as.</summary>
	/// <param name="oldDocumentUri">The document the tabs show.</param>
	/// <param name="newDocumentUri">The document they show after the change.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldDocumentUri"/> or <paramref name="newDocumentUri"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// Every group that shows <paramref name="oldDocumentUri"/> shows <paramref name="newDocumentUri"/> in the same place. A store never renames
	/// a document onto one that is open, so no group ends with two tabs of one document.
	/// </remarks>
	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		foreach (EditorGroup group in EnumerateGroups(Root))
		{
			foreach (EditorTab tab in group.TabList.Where(tab => _documents.Equals(tab.DocumentUri, oldDocumentUri)))
			{
				tab.DocumentUri = newDocumentUri;
				_isChanged = true;
			}
		}

		Publish();
	}

	private static IEnumerable<EditorGroup> EnumerateGroups(EditorLayoutNode node)
	{
		if (node is EditorSplit split)
		{
			foreach (EditorGroup group in EnumerateGroups(split.First))
				yield return group;

			foreach (EditorGroup group in EnumerateGroups(split.Second))
				yield return group;
		}
		else if (node is EditorGroup leaf)
		{
			yield return leaf;
		}
	}

	private static int CountPinned(EditorGroup group) => group.TabList.Count(static tab => tab.IsPinned);

	private EditorTab? FindTabIn(EditorGroup group, DocumentUri documentUri) =>
		group.TabList.FirstOrDefault(tab => _documents.Equals(tab.DocumentUri, documentUri));

	private EditorGroup RequireGroup(EditorGroup group)
	{
		if (!ReferenceEquals(group.Owner, this) || (group.Parent is null && !ReferenceEquals(Root, group)))
			throw new ArgumentException("The group is not a group of this layout.", nameof(group));

		return group;
	}

	private EditorGroup RequireTab(EditorTab tab)
	{
		if (tab.Group is { } group && ReferenceEquals(group.Owner, this))
			return group;

		throw new ArgumentException("The tab is not open in this layout.", nameof(tab));
	}

	// Gives a tab its place in a strip: among the pinned tabs when it is pinned and after them otherwise, at the end of its kind by default.
	private static int PlaceIn(EditorGroup group, EditorTab tab, int? index)
	{
		int pinned = CountPinned(group);

		return tab.IsPinned
			? Math.Clamp(index ?? pinned, 0, pinned)
			: Math.Clamp(index ?? group.TabList.Count, pinned, group.TabList.Count);
	}

	// Puts a tab into a group and gives it the last place of use.
	private void Attach(EditorGroup group, EditorTab tab, int? index)
	{
		group.TabList.Insert(PlaceIn(group, tab, index), tab);
		group.RecentList.Add(tab);

		tab.Group = group;

		_isChanged = true;
	}

	private void Repin(EditorGroup group, EditorTab tab, bool isPinned)
	{
		group.TabList.Remove(tab);
		tab.IsPinned = isPinned;

		// A pinned tab is one the person chose to keep.
		if (isPinned)
			tab.IsPreview = false;

		group.TabList.Insert(CountPinned(group), tab);

		_isChanged = true;
	}

	private void Reorder(EditorGroup group, EditorTab tab, int? index)
	{
		int before = group.TabList.IndexOf(tab);
		group.TabList.RemoveAt(before);
		int place = PlaceIn(group, tab, index);
		group.TabList.Insert(place, tab);

		if (place != before)
			_isChanged = true;
	}

	// Takes a tab out of its group without closing it, and closes the group when nothing is left in it.
	private void Detach(EditorGroup group, EditorTab tab)
	{
		group.TabList.Remove(tab);
		group.RecentList.Remove(tab);

		tab.Group = null;

		if (group.ActiveTab == tab)
			group.ActiveTab = group.RecentList.Count > 0 ? group.RecentList[0] : null;

		if (group.TabList.Count == 0 && group.Parent is { } parent)
			RemoveGroup(group, parent);

		_isChanged = true;
	}

	private void Close(EditorGroup group, EditorTab tab)
	{
		Detach(group, tab);

		bool isLast = !EnumerateGroups(Root).Any(other => FindTabIn(other, tab.DocumentUri) is not null);

		_closed.Add(new TabClosedEventArgs(tab, isLast));
	}

	private void RemoveGroup(EditorGroup group, EditorSplit parent)
	{
		EditorLayoutNode sibling = ReferenceEquals(parent.First, group) ? parent.Second : parent.First;

		ReplaceNode(parent, sibling);

		group.Parent = null;
		parent.Parent = null;

		_recentGroups.Remove(group);

		if (_activeGroup == group)
			_activeGroup = _recentGroups[0];
	}

	// Puts a node where another stood in the arrangement. The children of the new node are the caller's to set.
	private void ReplaceNode(EditorLayoutNode old, EditorLayoutNode replacement)
	{
		EditorSplit? parent = old.Parent;

		replacement.Parent = parent;

		if (parent is null)
			Root = replacement;
		else if (ReferenceEquals(parent.First, old))
			parent.First = replacement;
		else
			parent.Second = replacement;
	}

	private void Show(EditorGroup group, EditorTab tab)
	{
		if (group.ActiveTab != tab)
		{
			group.ActiveTab = tab;
			_isChanged = true;
		}

		if (group.RecentList.Count == 0 || group.RecentList[0] != tab)
		{
			group.RecentList.Remove(tab);
			group.RecentList.Insert(0, tab);

			_isChanged = true;
		}

		if (_activeGroup != group)
		{
			_activeGroup = group;
			_isChanged = true;
		}

		if (_recentGroups[0] != group)
		{
			_recentGroups.Remove(group);
			_recentGroups.Insert(0, group);
		}
	}

	// A handler may change the layout, so the state is cleared before the first event is raised.
	private void Publish()
	{
		if (!_isChanged && _closed.Count == 0)
			return;

		TabClosedEventArgs[] closed = [.. _closed];

		_closed.Clear();
		_isChanged = false;

		foreach (TabClosedEventArgs args in closed)
			TabClosed?.Invoke(this, args);

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
