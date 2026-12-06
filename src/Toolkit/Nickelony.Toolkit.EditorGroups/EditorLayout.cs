using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>
/// Holds the editor areas of a host, how their groups are arranged and the tabs of each, so a host draws tabs
/// from state it does not keep itself.
/// </summary>
/// <remarks>
/// <para>
/// A layout always holds one area, <see cref="MainArea"/>, which always holds a group
/// that may be empty. <see cref="Split"/> adds a group beside another and shows the same document in it with a tab
/// of its own, so one document can have a tab, and a view, in several groups.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A group that loses its last tab leaves the layout and its neighbors take its room, unless it is the only group
/// of the main area. A floating area that loses its last group leaves too.
/// </description>
/// </item>
/// <item>
/// <description>
/// A tab that is closed leaves <see cref="EditorGroup.ActiveTab"/> on the tab shown most recently before it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The layout is engine-free and creates no view. The host makes the view
/// of a tab before it calls <see cref="Open"/> or <see cref="Split"/>, keeps it in <see cref="EditorTab.Tag"/>,
/// and disposes it when <see cref="TabClosed"/> reports the tab.
/// </description>
/// </item>
/// <item>
/// <description>
/// Documents are told apart under the identity policy of the constructor, so a tab and a store record that name
/// one document match.
/// </description>
/// </item>
/// <item>
/// <description>
/// A layout belongs to the thread of the editors it describes and is not thread-safe.
/// <see cref="EditorTabCloser"/> applies the close rules and asks the host about unsaved documents.
/// </description>
/// </item>
/// <item>
/// <description>
/// An operation changes the layout first and raises <see cref="TabClosed"/> for each tab it closed,
/// then <see cref="Changed"/> once, so a handler reads a layout that is whole. A handler may call
/// the layout again, and a fault of a handler reaches the caller of the operation.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class EditorLayout
{
	private const string FloatJustification = "Float is the word that both docking libraries and their users have for a window of tabs.";

	private const string OverloadJustification =
		"The two overloads take a different first argument and share one optional bounds parameter, so a call never binds to the wrong one.";

	private readonly DocumentUriComparer _documents;
	private readonly List<EditorGroup> _recentGroups = [];
	private readonly List<EditorArea> _floating = [];
	private readonly List<TabClosedEventArgs> _closed = [];

	private bool _isChanged;
	private int _lastId;

	/// <param name="identityPolicy">
	/// Decides which spellings of a document URI name one document, or <see langword="null"/> for the policy
	/// of the current platform. A host passes the policy of its document store.
	/// </param>
	public EditorLayout(DocumentIdentityPolicy? identityPolicy = null)
	{
		_documents = (identityPolicy ?? new DocumentIdentityPolicy()).Comparer;

		_lastId = 1;

		MainArea = new EditorArea(owner: this, id: "main", isFloating: false, createRoot: area => NewGroup(area, "g1"));

		ActiveGroup = (EditorGroup)MainArea.Root;
	}

	/// <summary>
	/// Raised after an operation changed a tab, a group, the arrangement, a window or what is active.
	/// </summary>
	/// <remarks>
	/// An operation raises it once, on the thread that made the call, and raises nothing when it changed nothing.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>Raised for each tab that left the layout, before <see cref="Changed"/>.</summary>
	/// <remarks>
	/// A tab that moved to another group did not close, and a tab that moved into a group that already showed
	/// its document did.
	/// </remarks>
	public event EventHandler<TabClosedEventArgs>? TabClosed;

	/// <summary>The area the host draws in its own window, which always holds a group.</summary>
	public EditorArea MainArea { get; }

	/// <summary>The areas that stand in windows of their own, in the order they were created.</summary>
	public IReadOnlyList<EditorArea> FloatingAreas => [.. _floating];

	/// <summary>
	/// Every group of every area, the main area first, each from the first child of a split to the last.
	/// </summary>
	/// <remarks>
	/// A host that draws the main area from this list draws <see cref="EditorArea.Groups"/>
	/// of <see cref="MainArea"/> instead.
	/// </remarks>
	public IReadOnlyList<EditorGroup> Groups => [.. EnumerateGroups()];

	/// <summary>
	/// The group that has the focus, which the commands that act on the active tab follow; it may stand
	/// in a floating area.
	/// </summary>
	public EditorGroup ActiveGroup { get; private set; }

	/// <summary>
	/// The tab shown by <see cref="ActiveGroup"/>, or <see langword="null"/> while that group holds none.
	/// </summary>
	public EditorTab? ActiveTab => ActiveGroup.ActiveTab;

	/// <summary>Finds the tab that shows a document.</summary>
	/// <param name="documentUri">The document to look for.</param>
	/// <param name="group">
	/// The group to look in, or <see langword="null"/> to look in <see cref="ActiveGroup"/> first
	/// and then in the other groups in layout order.
	/// </param>
	/// <returns>The tab, or <see langword="null"/> when no tab of the groups shows the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a group of this layout.</exception>
	public EditorTab? FindTab(DocumentUri documentUri, EditorGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (group is not null)
			return FindTabIn(ValidateGroup(group), documentUri);

		if (FindTabIn(ActiveGroup, documentUri) is { } active)
			return active;

		return EnumerateGroups().Select(other => FindTabIn(other, documentUri)).FirstOrDefault(tab => tab is not null);
	}

	/// <summary>Lists every tab that shows a document, in layout order.</summary>
	/// <param name="documentUri">The document to look for.</param>
	/// <returns>The tabs, one for each group that shows the document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<EditorTab> FindTabs(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return [.. EnumerateGroups().Select(group => FindTabIn(group, documentUri)).OfType<EditorTab>()];
	}

	/// <summary>
	/// Shows a document in a group, which keeps its tab when it has one and otherwise gets a new unpinned tab.
	/// </summary>
	/// <param name="documentUri">The document to show.</param>
	/// <param name="tag">The host's object for a new tab, which an existing tab keeps instead.</param>
	/// <param name="group">
	/// The group that shows the document, or <see langword="null"/> for <see cref="ActiveGroup"/>.
	/// </param>
	/// <param name="activate">
	/// Whether the tab becomes the one its group shows and the group becomes the active group.
	/// </param>
	/// <param name="index">
	/// The place of a new tab in the strip, kept after the pinned tabs, or <see langword="null"/> for the end.
	/// An existing tab stays where it is, and a new preview tab that replaces another takes its place.
	/// </param>
	/// <param name="isPreview">
	/// Whether the tab is a preview tab, which replaces the preview tab the group holds already and which the user
	/// keeps open by editing it, pinning it, or opening the document again without this flag.
	/// </param>
	/// <returns>The tab that shows the document in the group.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a group of this layout.</exception>
	/// <remarks>
	/// The first tab of an empty group is shown whatever <paramref name="activate"/> says, so a group
	/// that holds a tab always shows one, and only <paramref name="activate"/> makes the group the active group.
	/// A host that makes a view for a new tab calls <see cref="FindTab"/> first, so it makes none for a document
	/// the group already shows. A document that the group shows already keeps its tab: a preview tab that is opened
	/// without <paramref name="isPreview"/> stays open from then on, and an open tab never becomes a preview.
	/// The replaced tab closes without a question, so a host calls <see cref="KeepOpen"/> on the first edit
	/// of a preview tab.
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

		EditorGroup target = group is null ? ActiveGroup : ValidateGroup(group);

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

		// The only tab of a group is shown whatever the caller asks, but a group that was not the active group stays so.
		if (activate)
			Show(target, tab);
		else if (target.TabList.Count == 1)
			ShowTab(target, tab);

		Publish();

		return tab;
	}

	/// <summary>Opens a document in a new group beside another group, so no group loses its preview tab.</summary>
	/// <param name="documentUri">The document to show.</param>
	/// <param name="beside">The group the new group stands beside, in any area.</param>
	/// <param name="direction">Which side of <paramref name="beside"/> the new group stands on.</param>
	/// <param name="tag">The host's object for the new tab.</param>
	/// <param name="activate">Whether the new tab becomes the active tab; otherwise, the active group stays.</param>
	/// <param name="isPreview">Whether the new tab is a preview tab, which a later preview replaces.</param>
	/// <returns>The new unpinned tab, which is the only tab of the new group.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="beside"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="beside"/> is not a group of this layout.</exception>
	/// <exception cref="InvalidEnumArgumentException">
	/// <paramref name="direction"/> is not a member of <see cref="EditorSplitDirection"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="Open"/> with <c>isPreview</c> replaces the preview tab of its group, so a host that wants
	/// a lookup beside its code opens it here instead. The new group holds a tab of its own even when another group
	/// shows the document already. Every call makes a new group, so a host that opens a lookup more than once keeps
	/// the <see cref="EditorTab.Group"/> of the first tab and opens the later lookups into it with <see cref="Open"/>.
	/// </remarks>
	public EditorTab OpenBeside(
		DocumentUri documentUri,
		EditorGroup beside,
		EditorSplitDirection direction,
		object? tag = null,
		bool activate = true,
		bool isPreview = false
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(beside);

		ValidateGroup(beside);
		ValidateDirection(direction);
		EditorGroup created = NewGroup(beside.Area);
		EditorTree.InsertBeside(area: beside.Area, target: beside, node: created, direction);
		var tab = new EditorTab(documentUri, tag, isPinned: false) { IsPreview = isPreview };

		Attach(created, tab, index: null);

		// The only tab of a group is shown whatever the caller asks, but a group that was not the active group stays so.
		if (activate)
			Show(created, tab);
		else
			ShowTab(created, tab);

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
	/// Showing a tab moves it to the front of <see cref="EditorGroup.RecentTabs"/>. A tab that is already shown
	/// in the active group changes nothing.
	/// </remarks>
	public void Activate(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup group = RequireTab(tab);

		Show(group, tab);
		Publish();
	}

	/// <summary>
	/// Makes a tab the one its group shows, which leaves the active group and the order of use of the groups alone.
	/// </summary>
	/// <param name="tab">The tab to show.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <remarks>
	/// A view that selects a tab in a group without the focus calls this instead of <see cref="Activate"/>.
	/// The tab moves to the front of <see cref="EditorGroup.RecentTabs"/> as it does when <see cref="Activate"/>
	/// shows it.
	/// </remarks>
	public void Select(EditorTab tab)
	{
		ArgumentNullException.ThrowIfNull(tab);

		ShowTab(RequireTab(tab), tab);
		Publish();
	}

	/// <summary>
	/// Shows a tab of the active group by its place in the order of use, as a switch between recent tabs does.
	/// </summary>
	/// <param name="step">
	/// What <see cref="EditorGroup.GetRecentTab"/> takes: 1 is the tab shown
	/// before the active one, and -1 is the one shown least recently.
	/// </param>
	/// <returns>
	/// The tab that is shown now, or <see langword="null"/> when the active group holds fewer than two tabs.
	/// </returns>
	public EditorTab? ActivateRecent(int step)
	{
		if (ActiveGroup.GetRecentTab(step) is not { } tab)
			return null;

		Show(ActiveGroup, tab);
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

	/// <summary>
	/// Moves a tab along its strip, or to another group, where it keeps its pin and becomes the shown tab.
	/// </summary>
	/// <param name="tab">The tab to move.</param>
	/// <param name="group">The group the tab ends in, which is its own group to reorder the strip.</param>
	/// <param name="index">
	/// The place of the tab in the strip after the move, kept among the pinned tabs for a pinned tab
	/// and after them otherwise, or <see langword="null"/> for the end of its kind.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tab"/> or <paramref name="group"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="tab"/> is closed or <paramref name="group"/> is not a group of this layout.
	/// </exception>
	/// <remarks>
	/// Moving a tab within its group leaves the shown tab alone. A group that is left empty closes. A tab that moves
	/// into a group that already shows its document closes, because a group holds one tab of a document, and the tab
	/// of that group is shown.
	/// </remarks>
	public void Move(EditorTab tab, EditorGroup group, int? index = null)
	{
		ArgumentNullException.ThrowIfNull(tab);
		ArgumentNullException.ThrowIfNull(group);

		EditorGroup source = RequireTab(tab);
		ValidateGroup(group);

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
	/// Splits the group of a tab, shows a document in the new group, which is the document of the tab by default,
	/// and makes that tab the shown one.
	/// </summary>
	/// <param name="tab">The tab whose document the new group shows.</param>
	/// <param name="direction">Which side of the group of <paramref name="tab"/> the new group stands on.</param>
	/// <param name="tag">The host's object for the tab of the new group, such as a view made for it.</param>
	/// <param name="documentUri">
	/// The document the new group shows, or <see langword="null"/> for the document of <paramref name="tab"/>.
	/// </param>
	/// <returns>The new unpinned tab, which is the only tab of the new group.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <exception cref="InvalidEnumArgumentException">
	/// <paramref name="direction"/> is not a member of <see cref="EditorSplitDirection"/>.
	/// </exception>
	/// <remarks>
	/// The tab of the original group stays where it is, so a split of the same document leaves it two tabs
	/// that each need a view of their own. A group that stands in a split of the orientation of
	/// <paramref name="direction"/> gets the new group as a sibling and shares its room with it, and a group in a split
	/// of the other orientation, or in none, is replaced by a new split of the two.
	/// </remarks>
	public EditorTab Split(EditorTab tab, EditorSplitDirection direction, object? tag = null, DocumentUri? documentUri = null)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup source = RequireTab(tab);
		ValidateDirection(direction);
		EditorGroup created = NewGroup(source.Area);
		EditorTree.InsertBeside(area: source.Area, target: source, node: created, direction);
		var shown = new EditorTab(documentUri ?? tab.DocumentUri, tag, isPinned: false);

		Attach(created, shown, index: null);
		Show(created, shown);

		Publish();

		return shown;
	}

	/// <summary>
	/// Moves a tab itself, with its pin, its preview state and its tag, into a new group beside another group.
	/// </summary>
	/// <param name="tab">The tab to move.</param>
	/// <param name="beside">The group the new group stands beside, in any area.</param>
	/// <param name="direction">Which side of <paramref name="beside"/> the new group stands on.</param>
	/// <returns>
	/// The new group, which shows the tab, or the group of the tab when it is <paramref name="beside"/> and holds
	/// the tab alone.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="tab"/> or <paramref name="beside"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="tab"/> is closed or <paramref name="beside"/> is not a group of this layout.
	/// </exception>
	/// <exception cref="InvalidEnumArgumentException">
	/// <paramref name="direction"/> is not a member of <see cref="EditorSplitDirection"/>.
	/// </exception>
	/// <remarks>
	/// <see cref="Split"/> makes a second tab for a document and leaves the first, whereas this moves the tab,
	/// so no tab closes and nothing asks the closer about unsaved text. A group that the move leaves empty
	/// leaves the layout. The group that holds only the tab it is moved beside stays where it is.
	/// </remarks>
	public EditorGroup MoveToNewGroup(EditorTab tab, EditorGroup beside, EditorSplitDirection direction)
	{
		ArgumentNullException.ThrowIfNull(tab);
		ArgumentNullException.ThrowIfNull(beside);

		EditorGroup source = RequireTab(tab);

		ValidateGroup(beside);
		ValidateDirection(direction);

		if (ReferenceEquals(source, beside) && source.TabList.Count == 1)
			return source;

		Detach(source, tab);

		EditorGroup created = NewGroup(beside.Area);

		EditorTree.InsertBeside(area: beside.Area, target: beside, node: created, direction);

		Attach(created, tab, index: null);
		Show(created, tab);

		Publish();

		return created;
	}

	/// <summary>
	/// Takes a tab out of its group into a window of its own, which keeps its pin, its preview state and its tag.
	/// </summary>
	/// <param name="tab">The tab to float.</param>
	/// <param name="bounds">Where the window stands, or <see langword="null"/> while no place is chosen.</param>
	/// <returns>
	/// The floating area that holds the tab, which is the area of its group when the tab was the only tab
	/// of a floating group.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <remarks>
	/// Floating the only tab of a group floats the group, identity included. The tab becomes the shown tab
	/// of its group, and that group becomes the active group.
	/// </remarks>
	[SuppressMessage("Design", "CA1720:Identifier contains type name", Justification = FloatJustification)]
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public EditorArea Float(EditorTab tab, WindowBounds? bounds = null)
	{
		ArgumentNullException.ThrowIfNull(tab);

		EditorGroup source = RequireTab(tab);
		EditorArea area;

		if (source.TabList.Count == 1)
		{
			area = FloatGroup(source, bounds);
		}
		else
		{
			Detach(source, tab);

			area = NewFloatingArea(root => NewGroup(root), bounds);

			Attach((EditorGroup)area.Root, tab, index: null);
		}

		Show((EditorGroup)area.Root, tab);

		Publish();

		return area;
	}

	/// <summary>
	/// Takes a whole group, with its tabs, its order of use and its identity, out of its area into a window of its own.
	/// </summary>
	/// <param name="group">The group to float.</param>
	/// <param name="bounds">Where the window stands, or <see langword="null"/> while no place is chosen.</param>
	/// <returns>The floating area that holds the group.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> is not a group of this layout.</exception>
	/// <remarks>
	/// A group that already is the whole of a floating area stays there, and a <paramref name="bounds"/>
	/// that is not <see langword="null"/> replaces the bounds of that area. Floating the only group of the main area
	/// leaves a new empty group behind.
	/// </remarks>
	[SuppressMessage("Design", "CA1720:Identifier contains type name", Justification = FloatJustification)]
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public EditorArea Float(EditorGroup group, WindowBounds? bounds = null)
	{
		ArgumentNullException.ThrowIfNull(group);

		ValidateGroup(group);

		EditorArea area = FloatGroup(group, bounds);

		Publish();

		return area;
	}

	/// <summary>Moves a whole group beside another group, which may stand in another area.</summary>
	/// <param name="group">The group to move, with its tabs, its order of use and its identity.</param>
	/// <param name="target">The group to move it beside.</param>
	/// <param name="direction">Which side of <paramref name="target"/> the group stands on.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="group"/> or <paramref name="target"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="group"/> or <paramref name="target"/> is not a group of this layout.
	/// </exception>
	/// <exception cref="InvalidEnumArgumentException">
	/// <paramref name="direction"/> is no member of <see cref="EditorSplitDirection"/>.
	/// </exception>
	/// <remarks>
	/// A group that was the whole of a floating area closes the area, and the only group of the main
	/// area leaves a new empty group behind. Moving a group beside itself changes nothing. To fold the tabs of a
	/// group into another strip instead, call <see cref="MergeGroup"/>.
	/// </remarks>
	public void MoveGroup(EditorGroup group, EditorGroup target, EditorSplitDirection direction)
	{
		ArgumentNullException.ThrowIfNull(group);
		ArgumentNullException.ThrowIfNull(target);

		ValidateGroup(group);
		ValidateGroup(target);
		ValidateDirection(direction);

		if (ReferenceEquals(group, target))
			return;

		PlaceGroupBeside(group, target, direction);

		Publish();
	}

	/// <summary>
	/// Merges the tabs of a group into the strip of another group, and closes the emptied group unless it is the only
	/// group of the main area.
	/// </summary>
	/// <param name="group">The group whose tabs move.</param>
	/// <param name="target">The group that receives them.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="group"/> or <paramref name="target"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="group"/> or <paramref name="target"/> is not a group of this layout.
	/// </exception>
	/// <remarks>
	/// The merge follows the rule of <see cref="Move"/>: a tab whose document <paramref name="target"/> shows closes,
	/// and the others join the end of the strip. A group that was the whole of a floating area closes the area. The
	/// only group of the main area stays in place, empty and with its id, because the main area always holds a group.
	/// Merging a group into itself changes nothing.
	/// </remarks>
	public void MergeGroup(EditorGroup group, EditorGroup target)
	{
		ArgumentNullException.ThrowIfNull(group);
		ArgumentNullException.ThrowIfNull(target);

		ValidateGroup(group);
		ValidateGroup(target);

		if (ReferenceEquals(group, target))
			return;

		bool wasActive = ReferenceEquals(ActiveGroup, group);
		EditorTab? shown = MergeTabs(group, target);

		if (wasActive && shown is not null)
			Show(target, shown);
		else
			EnsureActive(target);

		RemoveEmptyGroup(group);

		_isChanged = true;

		Publish();
	}

	/// <summary>Sets the share that each child of a split takes.</summary>
	/// <param name="split">The split whose children are resized, which a node of this layout holds.</param>
	/// <param name="shares">One positive, finite share for each child, which the layout scales to sum to 1.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="split"/> or <paramref name="shares"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="split"/> is not part of this layout, <paramref name="shares"/> holds another count
	/// than the split has children, or a share is not positive and finite.
	/// </exception>
	/// <remarks>
	/// A change of every share by less than a millionth changes nothing and raises nothing, so a splitter that reports
	/// every pixel does not flood <see cref="Changed"/>.
	/// </remarks>
	public void SetShares(EditorSplit split, IReadOnlyList<double> shares)
	{
		ArgumentNullException.ThrowIfNull(split);
		ArgumentNullException.ThrowIfNull(shares);

		if (!IsPartOfLayout(split))
			throw new ArgumentException("The split is not part of this layout.", nameof(split));

		if (shares.Count != split.ChildList.Count)
			throw new ArgumentException("A split needs one share for each child.", nameof(shares));

		if (shares.Any(static share => !double.IsFinite(share) || share <= 0))
			throw new ArgumentException("A share must be positive and finite.", nameof(shares));

		IReadOnlyList<double> normalizedShares = EditorTree.Normalize(shares);

		if (EditorTree.AreSameShares(normalizedShares, split.ShareList))
			return;

		split.ShareList.Clear();
		split.ShareList.AddRange(normalizedShares);

		_isChanged = true;

		Publish();
	}

	/// <summary>
	/// Replaces the host's object of a tab, which raises <see cref="Changed"/> so a view that draws the layout redraws.
	/// </summary>
	/// <param name="tab">The tab whose object changes.</param>
	/// <param name="tag">The host's object, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> is closed or belongs to another layout.</exception>
	/// <remarks>
	/// A host that makes a view lazily after <see cref="Restore"/> sets the tag here, and the layout never changes
	/// a tag itself.
	/// </remarks>
	public void SetTag(EditorTab tab, object? tag)
	{
		ArgumentNullException.ThrowIfNull(tab);

		RequireTab(tab);

		if (!ReferenceEquals(tab.Tag, tag))
		{
			tab.Tag = tag;
			_isChanged = true;
		}

		Publish();
	}

	/// <summary>
	/// Reshapes the groups to an arrangement; a tab closes only where a merge meets a group that shows its document already.
	/// </summary>
	/// <param name="arrangement">The shape to give the groups of every area.</param>
	/// <exception cref="ArgumentNullException"><paramref name="arrangement"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The arrangement cannot be read, and the layout stays as it was:
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The arrangement holds no main area or no list of floating areas, or the list holds a null area.
	/// </description>
	/// </item>
	/// <item><description>A node is null, is both a group and a split, or is neither.</description></item>
	/// <item>
	/// <description>
	/// A split has fewer than two children, an orientation that no member names, or shares that do not match
	/// its children or are not positive and finite.
	/// </description>
	/// </item>
	/// <item><description>A group id or an area id is named twice, or an id is empty.</description></item>
	/// <item><description>The main area has bounds or is maximized.</description></item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// <para>
	/// A group that the arrangement names keeps its tabs and takes the place the arrangement gives it, in any area.
	/// Areas match by id, so an area keeps its <see cref="EditorArea.Tag"/>, and a floating area that the layout lacks
	/// is created.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A group that the arrangement omits merges its tabs into the first group of the main area,
	/// by the rule of <see cref="Move"/>, and leaves. When the active group is omitted, that first group becomes
	/// the active group and shows the tab the omitted group showed.
	/// </description>
	/// </item>
	/// <item><description>A group id that the layout lacks is created empty.</description></item>
	/// <item>
	/// <description>
	/// An arrangement may hold empty groups, which stay until a tab arrives and leaves or the next arrangement
	/// omits them.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// The result is normal: a split of the orientation of its parent joins it, and the main area keeps a group.
	/// The call raises <see cref="Changed"/> once, and <see cref="TabClosed"/> only for a tab that merged into a group
	/// that already showed its document.
	/// </para>
	/// </remarks>
	public void Arrange(EditorArrangement arrangement)
	{
		ArgumentNullException.ThrowIfNull(arrangement);

		ApplyShape(arrangement);

		Publish();
	}

	/// <summary>
	/// Moves the open tabs into the groups, the order and the windows that a saved state names, and recreates no tab.
	/// </summary>
	/// <param name="state">The state that <see cref="Capture"/> wrote.</param>
	/// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The state is one that <see cref="Restore"/> refuses with an <see cref="ArgumentException"/>, and then the layout
	/// stays as it was.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A host that opens its tabs by other means arranges them after it opened them, where <see cref="Restore"/> makes
	/// the tabs itself. Each saved tab takes the first open tab of its document that no earlier
	/// saved tab took, so a document that two saved groups hold keeps its tab in the first one, and a second open
	/// tab of it, such as one made by <see cref="Split"/>, fills the second.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A saved tab with no open tab leaves its place out, and a saved group that takes no tab is omitted. A saved tab
	/// whose file URI names a remote authority (<c>file://server/share/a.lua</c>) names no open tab, because the state is
	/// read under <see cref="FileUriAuthorityPolicy.LocalOnly"/>; an open tab of a document on a network share merges
	/// like any tab that no saved group names.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An open tab that no saved group names merges into the first group of the main area
	/// by the rule of <see cref="Arrange(EditorArrangement)"/>. When the saved main area took no tab, the main area
	/// stays as it stands, without the groups that the windows took, and the tab stays in its group.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The pin of a tab stays as the host set it, and so does its preview state unless a second preview tab lands in
	/// one group, which keeps only the first. The strip order follows the saved one within the rule of
	/// <see cref="Move"/> that the pinned tabs come first.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Each group shows the tab that it showed when the state was written and keeps its order of use. The active group
	/// is the saved one when it took a tab, and the first group that took a tab otherwise.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A group keeps the id of the saved
	/// group unless another group has it. The floating areas keep the ids and the bounds of the state, and an area
	/// that the layout has under the same id keeps its <see cref="EditorArea.Tag"/>. A state that no open tab
	/// matches changes nothing. The call raises <see cref="Changed"/> once, and <see cref="TabClosed"/> only for a tab
	/// that merged into a group that already showed its document.
	/// </para>
	/// </remarks>
	public void Arrange(EditorLayoutState state)
	{
		ArgumentNullException.ThrowIfNull(state);

		_ = ReadState(state);

		IReadOnlyList<EditorGroupPlacement> placements = EditorGroupPlacementPlanner.Plan(
			openTabs: EnumerateGroups().SelectMany(static group => group.TabList),
			state.Groups,
			_documents
		);

		if (placements.Count == 0)
			return;

		string before = DescribeWithTabs();
		Dictionary<string, EditorGroup> placed = PlaceTabs(placements);

		ApplyShape(ShapeOf(state.Arrangement, placed));

		EditorGroup active =
			state.ActiveGroupId is { } activeId && placed.TryGetValue(activeId, out EditorGroup? saved) ? saved : placed[placements[0].SavedGroupId];

		if (active.ActiveTab is { } shown)
			Show(active, shown);

		// The moves flag each tab they touch, so a state that the layout shows already raises nothing.
		_isChanged = DescribeWithTabs() != before;

		Publish();
	}

	/// <summary>
	/// Reads the groups, their tabs and the windows as plain records that the host serializes with its own context.
	/// </summary>
	/// <returns>The state, which <see cref="Restore"/> reads.</returns>
	public EditorLayoutState Capture() => EditorLayoutStateConversion.ToState(this);

	/// <summary>Replaces the layout with a saved state, asking the host about each tab it holds.</summary>
	/// <param name="state">The state that <see cref="Capture"/> wrote.</param>
	/// <param name="restorer">
	/// Answers for each saved tab whether its document remains
	/// and what the host's object for the tab is. It runs synchronously, so the host makes its views first and answers
	/// <see cref="EditorTabRestoreDecision.Drop"/> for a document that is gone.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="state"/> or <paramref name="restorer"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The state is refused when one of these holds, and then the layout stays as it was, the restorer is not asked,
	/// and the host opens its defaults:
	/// <list type="bullet">
	/// <item><description>The version is unknown.</description></item>
	/// <item>
	/// <description>The arrangement cannot be read as <see cref="Arrange(EditorArrangement)"/> says.</description>
	/// </item>
	/// <item>
	/// <description>A group state names an id the arrangement lacks, or two group states name one id.</description>
	/// </item>
	/// <item><description>A group state holds a <see langword="null"/> tab.</description></item>
	/// </list>
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// <paramref name="restorer"/> returned <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A restore creates the groups of the state with their ids, asks the restorer for each tab, removes the groups
	/// that ended empty from the arrangement, and arranges the rest. The areas keep their ids, and the floating areas
	/// open with the saved bounds, which a host fits to the screens that exist with <see cref="WindowFitPlanner"/>.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The active group falls back to the first group that holds a tab, and the main area keeps one group
	/// even when no tab remains.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The restore repairs what it can: missing shares become equal shares, and shares that do not sum to 1 are scaled.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A text that is no document URI, and a second tab of one document in a group, are dropped without asking
	/// the restorer.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A saved tab whose file URI names a remote authority (<c>file://server/share/a.lua</c>) is dropped too, because the
	/// state is read under <see cref="FileUriAuthorityPolicy.LocalOnly"/>. The layout has no option for another policy,
	/// so a document on a network share does not come back.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A restore replaces the old layout without asking about unsaved text: every old tab
	/// closes and <see cref="TabClosed"/> reports it, and <see cref="Changed"/> follows once. A host calls it at start
	/// or after its own close of every tab.
	/// </para>
	/// </remarks>
	public void Restore(EditorLayoutState state, EditorTabRestorer restorer)
	{
		ArgumentNullException.ThrowIfNull(state);
		ArgumentNullException.ThrowIfNull(restorer);

		(IReadOnlyList<string> groupIds, Dictionary<string, EditorGroupState> states) = ReadState(state);

		Dictionary<string, EditorGroup> restored = [];

		foreach (string id in groupIds)
		{
			var group = new EditorGroup(this, id, MainArea) { IsLive = false };

			if (states.TryGetValue(id, out EditorGroupState? groupState))
				FillGroup(group, groupState, restorer);

			restored[id] = group;
		}

		EditorArrangement kept = EditorLayoutStateConversion.Prune(state.Arrangement, id => restored[id].TabList.Count > 0);
		List<EditorTab> old = [.. EnumerateGroups().SelectMany(static group => group.TabList)];

		foreach (EditorGroup group in EnumerateGroups())
			Retire(group);

		foreach (EditorArea area in _floating)
			area.IsLive = false;

		_floating.Clear();
		_recentGroups.Clear();

		ApplyArrangement(kept, restored, existingFloating: []);

		List<EditorGroup> placed = [.. EnumerateGroups()];

		foreach (EditorGroup group in placed)
			group.IsLive = true;

		ActiveGroup =
			(state.ActiveGroupId is { } activeId ? placed.Find(group => group.Id == activeId && group.TabList.Count > 0) : null)
			?? placed.Find(static group => group.TabList.Count > 0)
			?? placed[0];

		_recentGroups.Add(ActiveGroup);
		_recentGroups.AddRange(placed.Where(group => group != ActiveGroup));

		foreach (EditorTab tab in old)
		{
			bool isLast = !EnumerateGroups().Any(group => FindTabIn(group, tab.DocumentUri) is not null);
			_closed.Add(new TabClosedEventArgs(tab, isLast));
		}

		_isChanged = true;

		Publish();
	}

	/// <summary>Takes a tab out of the layout, which asks nothing about unsaved text.</summary>
	/// <param name="tab">The tab to close.</param>
	/// <exception cref="ArgumentNullException"><paramref name="tab"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="tab"/> belongs to another layout.</exception>
	/// <remarks>
	/// A tab that is closed already is ignored. When the tab was the shown one of its group, the group shows the tab
	/// used most recently before it. <see cref="EditorTabCloser"/> asks the host first and is the way to close a tab
	/// that shows unsaved text.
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
	/// Every group that shows <paramref name="oldDocumentUri"/> shows <paramref name="newDocumentUri"/>
	/// in the same place. A store never renames a document onto one that is open, so no group ends with two tabs
	/// of one document.
	/// </remarks>
	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);

		foreach (EditorGroup group in EnumerateGroups())
		{
			foreach (EditorTab tab in group.TabList.Where(tab => _documents.Equals(tab.DocumentUri, oldDocumentUri)))
			{
				tab.DocumentUri = newDocumentUri;
				_isChanged = true;
			}
		}

		Publish();
	}

	// Raised by an area when its bounds or its maximized flag changed.
	internal void NotifyAreaChanged(EditorArea area)
	{
		if (!area.IsLive)
			return;

		_isChanged = true;

		Publish();
	}

	private static void ValidateDirection(EditorSplitDirection direction)
	{
		if (!Enum.IsDefined(direction))
			throw new InvalidEnumArgumentException(nameof(direction), (int)direction, typeof(EditorSplitDirection));
	}

	private static int CountPinned(EditorGroup group) => group.TabList.Count(static tab => tab.IsPinned);

	private EditorArea[] Areas() => [MainArea, .. _floating];

	private IEnumerable<EditorGroup> EnumerateGroups() => Areas().SelectMany(static area => EditorTree.EnumerateGroups(area.Root));

	private EditorTab? FindTabIn(EditorGroup group, DocumentUri documentUri) =>
		group.TabList.FirstOrDefault(tab => _documents.Equals(tab.DocumentUri, documentUri));

	private EditorGroup ValidateGroup(EditorGroup group)
	{
		if (!ReferenceEquals(group.Owner, this) || !group.IsLive)
			throw new ArgumentException("The group is not a group of this layout.", nameof(group));

		return group;
	}

	private EditorGroup RequireTab(EditorTab tab)
	{
		if (tab.Group is { } group && ReferenceEquals(group.Owner, this))
			return group;

		throw new ArgumentException("The tab is not open in this layout.", nameof(tab));
	}

	private bool IsPartOfLayout(EditorSplit split)
	{
		EditorLayoutNode top = split;

		while (top.Parent is { } parent)
			top = parent;

		return Areas().Any(area => ReferenceEquals(area.Root, top));
	}

	// Creates a live group in an area. The caller puts it into the arrangement of that area.
	private EditorGroup NewGroup(EditorArea area, string? id = null)
	{
		var group = new EditorGroup(this, id ?? NewGroupId(), area);

		_recentGroups.Add(group);

		return group;
	}

	private string NewGroupId()
	{
		HashSet<string> taken = [.. EnumerateGroups().Select(static group => group.Id)];
		string id;

		do
		{
			id = "g" + (++_lastId).ToString(CultureInfo.InvariantCulture);
		} while (taken.Contains(id));

		return id;
	}

	private string NewAreaId(ISet<string>? reserved = null)
	{
		HashSet<string> taken = [.. Areas().Select(static area => area.Id)];

		taken.UnionWith(reserved ?? new HashSet<string>());
		string id;

		do
		{
			id = "a" + (++_lastId).ToString(CultureInfo.InvariantCulture);
		} while (taken.Contains(id));

		return id;
	}

	private EditorArea NewFloatingArea(Func<EditorArea, EditorLayoutNode> createRoot, WindowBounds? bounds)
	{
		var area = new EditorArea(owner: this, id: NewAreaId(), isFloating: true, createRoot);

		area.SetPlace(bounds, isMaximized: false);

		_floating.Add(area);
		_isChanged = true;

		return area;
	}

	// Gives a tab its place in a strip: among the pinned tabs when it is pinned and after them otherwise, at the end of its kind by default.
	private static int PlaceIn(EditorGroup group, EditorTab tab, int? index)
	{
		int pinned = CountPinned(group);
		return tab.IsPinned ? Math.Clamp(index ?? pinned, 0, pinned) : Math.Clamp(index ?? group.TabList.Count, pinned, group.TabList.Count);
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

		// A pinned tab is one the user chose to keep.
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

	// Takes a tab out of its group without closing it, so a group that is left empty stays for the caller to remove.
	private void DetachTab(EditorGroup group, EditorTab tab)
	{
		group.TabList.Remove(tab);
		group.RecentList.Remove(tab);

		tab.Group = null;

		if (group.ActiveTab == tab)
			group.ActiveTab = group.RecentList.Count > 0 ? group.RecentList[0] : null;

		_isChanged = true;
	}

	// Takes a tab out of its group without closing it, and closes the group when nothing is left in it.
	private void Detach(EditorGroup group, EditorTab tab)
	{
		DetachTab(group, tab);
		RemoveEmptyGroup(group);
	}

	private void Close(EditorGroup group, EditorTab tab)
	{
		Detach(group, tab);
		QueueClosed(tab);
	}

	private void QueueClosed(EditorTab tab)
	{
		bool isLast = !EnumerateGroups().Any(other => FindTabIn(other, tab.DocumentUri) is not null);
		_closed.Add(new TabClosedEventArgs(tab, isLast));
	}

	// Removes a group that holds no tab. The only group of the main area stays, because the main area always holds one.
	private void RemoveEmptyGroup(EditorGroup group)
	{
		if (!group.IsLive || group.TabList.Count > 0)
			return;

		EditorArea area = group.Area;

		if (group.Parent is not null)
		{
			EditorTree.Remove(area, group);
		}
		else if (area.IsFloating)
		{
			_floating.Remove(area);
			area.IsLive = false;
		}
		else
		{
			return;
		}

		group.IsLive = false;

		_recentGroups.Remove(group);

		if (ActiveGroup == group)
			ActiveGroup = _recentGroups[0];

		_isChanged = true;
	}

	// Takes a live group out of its place in its area and keeps it live: a floating area that held only it closes, and the main area gets a new
	// empty group in its place.
	private void RemoveFromArea(EditorGroup group)
	{
		EditorArea area = group.Area;

		if (group.Parent is not null)
		{
			EditorTree.Remove(area, group);
		}
		else if (area.IsFloating)
		{
			_floating.Remove(area);
			area.IsLive = false;
		}
		else
		{
			area.Root = EditorTree.Adopt(area, NewGroup(area));
		}

		_isChanged = true;
	}

	private EditorArea FloatGroup(EditorGroup group, WindowBounds? bounds)
	{
		EditorArea from = group.Area;

		if (from.IsFloating && group.Parent is null)
		{
			if (bounds is not null && from.Bounds != bounds)
			{
				from.SetPlace(bounds, from.IsMaximized);
				_isChanged = true;
			}

			return from;
		}

		RemoveFromArea(group);

		return NewFloatingArea(area => EditorTree.Adopt(area, group), bounds);
	}

	private void PlaceGroupBeside(EditorGroup group, EditorGroup target, EditorSplitDirection direction)
	{
		RemoveFromArea(group);

		EditorTree.InsertBeside(area: target.Area, target, node: group, direction);

		group.Area = target.Area;
	}

	// Moves the tabs of a group into another by the rule of Move, and returns the tab of the target that stands for the one the source showed.
	private EditorTab? MergeTabs(EditorGroup source, EditorGroup target)
	{
		EditorTab? active = source.ActiveTab;
		EditorTab? shown = null;

		foreach (EditorTab tab in source.TabList.ToArray())
		{
			DetachTab(source, tab);

			if (FindTabIn(target, tab.DocumentUri) is { } existing)
			{
				QueueClosed(tab);

				if (tab == active)
					shown = existing;
			}
			else
			{
				// A group has one preview tab, so the one that arrives is kept.
				if (tab.IsPreview && target.TabList.Exists(static other => other.IsPreview))
					tab.IsPreview = false;

				Attach(target, tab, index: null);

				if (tab == active)
					shown = tab;
			}
		}

		return shown;
	}

	// A group that holds a tab always shows one.
	private void EnsureActive(EditorGroup group)
	{
		if (group.ActiveTab is null && group.RecentList.Count > 0)
		{
			group.ActiveTab = group.RecentList[0];
			_isChanged = true;
		}
	}

	// Builds the nodes of every area from a checked arrangement over the groups it names. An area of the dictionary that the arrangement names by
	// id is kept, and the ones it leaves in the dictionary are the caller's to retire.
	private void ApplyArrangement(
		EditorArrangement arrangement,
		Dictionary<string, EditorGroup> groups,
		Dictionary<string, EditorArea> existingFloating
	)
	{
		MainArea.Root = EditorTree.Adopt(MainArea, EditorTree.Build(arrangement.Main.Root, id => groups[id]));

		if (arrangement.Main.Id is { } mainId)
			MainArea.Id = mainId;

		HashSet<string> reserved = [MainArea.Id, .. arrangement.Floating.Select(static area => area.Id).OfType<string>()];
		List<EditorArea> next = [];

		foreach (EditorAreaArrangement entry in arrangement.Floating)
		{
			EditorLayoutNode root = EditorTree.Build(entry.Root, id => groups[id]);
			EditorArea area;

			if (entry.Id is { } areaId && existingFloating.Remove(areaId, out EditorArea? existing))
			{
				area = existing;
				area.Root = EditorTree.Adopt(area, root);
			}
			else
			{
				area = new EditorArea(
					owner: this,
					id: entry.Id ?? NewAreaId(reserved),
					isFloating: true,
					createRoot: owner => EditorTree.Adopt(owner, root)
				);

				reserved.Add(area.Id);
			}

			area.SetPlace(entry.Bounds, entry.IsMaximized);

			next.Add(area);
		}

		_floating.Clear();
		_floating.AddRange(next);
	}

	// Gives the groups the shape of an arrangement, which stays unpublished for the operation that called it.
	private void ApplyShape(EditorArrangement arrangement)
	{
		IReadOnlyList<string> groupIds = EditorArrangementValidation.Validate(arrangement, MainArea.Id);
		string before = Describe();

		var groups = EnumerateGroups().ToDictionary(static group => group.Id, StringComparer.Ordinal);
		List<EditorGroup> omitted = [.. groups.Values.Where(group => !groupIds.Contains(group.Id, StringComparer.Ordinal))];

		foreach (string id in groupIds)
		{
			if (!groups.ContainsKey(id))
				groups[id] = NewGroup(MainArea, id);
		}

		EditorGroup mergeTarget = groups[groupIds[0]];
		EditorTab? activeShown = null;

		foreach (EditorGroup group in omitted)
		{
			EditorTab? shown = MergeTabs(group, mergeTarget);

			// The active group goes with its tabs, so the group that takes them shows the tab it showed.
			if (ReferenceEquals(group, ActiveGroup))
				activeShown = shown;

			group.IsLive = false;
			_recentGroups.Remove(group);
		}

		EnsureActive(mergeTarget);

		if (activeShown is not null)
			Show(mergeTarget, activeShown);

		var floating = _floating.ToDictionary(static area => area.Id, StringComparer.Ordinal);

		ApplyArrangement(arrangement, groups, floating);

		foreach (EditorArea area in floating.Values)
			area.IsLive = false;

		if (!ActiveGroup.IsLive)
			ActiveGroup = _recentGroups[0];

		if (Describe() != before)
			_isChanged = true;
	}

	// Checks a saved state and reads the ids of the groups of its arrangement and the state of each group, so a state that cannot be read leaves the layout as it was.
	private (IReadOnlyList<string> GroupIds, Dictionary<string, EditorGroupState> States) ReadState(EditorLayoutState state)
	{
		if (state.Version != EditorLayoutState.CurrentVersion)
			throw new ArgumentException($"The layout state has the unknown version {state.Version}.", nameof(state));

		if (state.Arrangement is not { } arrangement || state.Groups is not { } groupStates)
			throw new ArgumentException("The layout state holds no arrangement or no list of groups.", nameof(state));

		IReadOnlyList<string> groupIds = EditorArrangementValidation.Validate(arrangement, MainArea.Id);
		Dictionary<string, EditorGroupState> states = new(StringComparer.Ordinal);

		foreach (EditorGroupState? groupState in groupStates)
		{
			if (groupState is null || !groupIds.Contains(groupState.Id, StringComparer.Ordinal))
				throw new ArgumentException("A group state names a group that the arrangement lacks.", nameof(state));

			// The tabs are checked before the restorer is asked about any of them, so a state that cannot be read leaves no view the layout does not own.
			if (groupState.Tabs?.Any(static tab => tab is null) == true)
				throw new ArgumentException("A group state holds a null tab.", nameof(state));

			if (!states.TryAdd(groupState.Id, groupState))
				throw new ArgumentException($"The group id '{groupState.Id}' is named twice.", nameof(state));
		}

		return (groupIds, states);
	}

	// Takes the tabs of each placement out of their groups and puts them into a group that carries the id of the saved group when no other group has it,
	// and that the arrangement places next. A group that the moves leave empty stays for the arrangement to omit, and a placement takes over an empty
	// group of its id instead of making a second one.
	private Dictionary<string, EditorGroup> PlaceTabs(IReadOnlyList<EditorGroupPlacement> placements)
	{
		foreach (EditorTab tab in placements.SelectMany(static placement => placement.Tabs))
			DetachTab(RequireTab(tab), tab);

		Dictionary<string, EditorGroup> placed = [];

		foreach (EditorGroupPlacement placement in placements)
		{
			EditorGroup? emptyGroup = EnumerateGroups().FirstOrDefault(group => group.Id == placement.SavedGroupId && group.TabList.Count == 0);
			EditorGroup placedGroup = emptyGroup ?? CreateGroupInMainArea(placement.SavedGroupId);

			for (int i = 0; i < placement.Tabs.Count; i++)
			{
				EditorTab tab = placement.Tabs[i];

				// A group has one preview tab, so the one that arrives first is kept.
				if (tab.IsPreview && placedGroup.TabList.Exists(static other => other.IsPreview))
					tab.IsPreview = false;

				Attach(placedGroup, tab, i);
			}

			placedGroup.RecentList.Clear();
			placedGroup.RecentList.AddRange(placement.RecentTabs);
			placedGroup.ActiveTab = placement.RecentTabs[0];

			placed[placement.SavedGroupId] = placedGroup;
		}

		return placed;
	}

	// Makes a group after the last group of the main area, with the preferred id when no group has it.
	private EditorGroup CreateGroupInMainArea(string preferredId)
	{
		bool isTaken = EnumerateGroups().Any(group => group.Id == preferredId);
		EditorGroup created = NewGroup(MainArea, isTaken ? null : preferredId);

		EditorTree.InsertBeside(area: MainArea, target: EditorTree.EnumerateGroups(MainArea.Root).Last(), node: created, direction: EditorSplitDirection.Right);

		return created;
	}

	// Names the placed groups in the arrangement of a saved state by their ids in this layout, and leaves out the groups that took no tab. A main
	// area that kept no tab stays as it stands, without the groups that the windows take.
	private EditorArrangement ShapeOf(EditorArrangement saved, Dictionary<string, EditorGroup> placed)
	{
		string? Rename(string savedId) => placed.TryGetValue(savedId, out EditorGroup? group) ? group.Id : null;

		List<EditorAreaArrangement> floating = [];

		foreach (EditorAreaArrangement area in saved.Floating)
		{
			if (EditorLayoutStateConversion.Remap(area.Root, Rename) is { } root)
				floating.Add(area with { Root = root });
		}

		HashSet<string> taken = [.. floating.SelectMany(static area => EditorLayoutStateConversion.GroupIdsOf(area.Root))];
		Dictionary<string, EditorGroup> live = EnumerateGroups().ToDictionary(static group => group.Id, StringComparer.Ordinal);

		// The groups that the moves emptied are not part of the main area that stays.
		string? Keep(string id) => taken.Contains(id) || live[id].TabList.Count == 0 ? null : id;

		EditorArrangementNode main =
			EditorLayoutStateConversion.Remap(saved.Main.Root, Rename)
			?? EditorLayoutStateConversion.Remap(EditorLayoutStateConversion.ToArrangement(this).Main.Root, Keep)
			?? new EditorArrangementNode { GroupId = NewGroupId() };

		return new EditorArrangement { Main = saved.Main with { Root = main }, Floating = floating };
	}

	// Fills a group that is not part of the layout yet with the tabs of a saved state that the restorer keeps.
	private void FillGroup(EditorGroup group, EditorGroupState state, EditorTabRestorer restorer)
	{
		List<EditorTab> tabs = [];

		foreach (EditorTabState tabState in (state.Tabs ?? []).Select(static tab => tab.FoldLegacy()))
		{
			if (
				!DocumentUri.TryParse(tabState.DocumentUri, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri)
				|| tabs.Exists(other => _documents.Equals(other.DocumentUri, documentUri))
			)
			{
				continue;
			}

			EditorTabRestoreDecision answer = restorer(tabState, group.Id) ?? throw new InvalidOperationException("The restorer returned null.");

			if (answer.IsKept)
				tabs.Add(new EditorTab(documentUri, answer.Tag, tabState.IsPinned) { IsPreview = tabState.IsPreview && !tabState.IsPinned });
		}

		tabs = [.. tabs.Where(static tab => tab.IsPinned), .. tabs.Where(static tab => !tab.IsPinned)];

		// A group has one preview tab, so the first one stays.
		foreach (EditorTab tab in tabs.Where(static tab => tab.IsPreview).Skip(1))
			tab.IsPreview = false;

		foreach (EditorTab tab in tabs)
		{
			tab.Group = group;
			group.TabList.Add(tab);
		}

		List<EditorTab> recent = EditorLayoutStateConversion.OrderByUse(tabs, state, _documents);

		group.RecentList.AddRange(recent);
		group.ActiveTab = recent.FirstOrDefault();
	}

	// Ends a group that a restore replaces, which leaves the tabs of the old layout closed.
	private static void Retire(EditorGroup group)
	{
		foreach (EditorTab tab in group.TabList)
			tab.Group = null;

		group.TabList.Clear();
		group.RecentList.Clear();

		group.ActiveTab = null;
		group.IsLive = false;
	}

	// Describes the places of the groups, so an arrangement that leaves them as they were raises nothing.
	private string Describe()
	{
		var text = new StringBuilder();

		foreach (EditorArea area in Areas())
		{
			text.Append(area.Id).Append(area.IsFloating ? 'F' : 'M').Append(area.Bounds).Append(area.IsMaximized).Append('=');

			AppendNode(text, area.Root);

			text.Append(';');
		}

		return text.ToString();
	}

	// Describes the places of the groups and the tabs in them, so an operation that leaves both as they were raises nothing.
	private string DescribeWithTabs()
	{
		var text = new StringBuilder(Describe());

		foreach (EditorGroup group in EnumerateGroups())
		{
			text.Append('|').Append(group.Id).Append('=');

			foreach (EditorTab tab in group.TabList)
				text.Append(tab.DocumentUri).Append(tab.IsPinned ? '!' : '.').Append(tab.IsPreview ? '?' : '.').Append(',');

			text.Append('#').Append(group.ActiveTab?.DocumentUri);

			foreach (EditorTab tab in group.RecentList)
				text.Append(',').Append(tab.DocumentUri);
		}

		return text.Append("|active=").Append(ActiveGroup.Id).ToString();
	}

	private static void AppendNode(StringBuilder text, EditorLayoutNode node)
	{
		if (node is not EditorSplit split)
		{
			text.Append((node as EditorGroup)?.Id);
			return;
		}

		text.Append(split.Orientation == EditorSplitOrientation.Columns ? 'C' : 'R').Append('(');

		for (int i = 0; i < split.ChildList.Count; i++)
		{
			AppendNode(text, split.ChildList[i]);
			text.Append(':').Append(split.ShareList[i].ToString("0.000000000", CultureInfo.InvariantCulture)).Append(',');
		}

		text.Append(')');
	}

	// Makes a tab the one its group shows and the most recent one of that group.
	private void ShowTab(EditorGroup group, EditorTab tab)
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
	}

	// Shows a tab and makes its group the active group, which is the most recent one.
	private void Show(EditorGroup group, EditorTab tab)
	{
		ShowTab(group, tab);

		if (ActiveGroup != group)
		{
			ActiveGroup = group;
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
