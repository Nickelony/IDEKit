using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking;

/// <summary>
/// Keeps the layouts that a host saved under a name, so the user saves the current arrangement,
/// switches to another and deletes one by name.
/// </summary>
/// <remarks>
/// <para>
/// A layout is the editor area as the <see cref="EditorLayout"/> captured it plus the state of the panels
/// as the adapter returned it, so a saved layout restores in any host of an adapter and never holds an object
/// of the library. The store is bookkeeping: it finds a layout by name, remembers which is in force and what the host
/// last saved for the default layout, and the host applies the layout <see cref="TrySwitch"/> or
/// <see cref="SwitchToDefault"/> returns. The host keeps the menu of names.
/// </para>
/// <para>
/// A name is unique ignoring case, because the user can mistake one name for the other when the two differ
/// only in case. A store belongs to the thread of its host and raises <see cref="Changed"/> on that thread.
/// </para>
/// </remarks>
public sealed class DockingLayoutStore
{
	private readonly List<DockingNamedLayout> _layouts = [];

	/// <param name="state">What an earlier store captured, or <see langword="null"/> for an empty store.</param>
	/// <remarks>
	/// A saved layout with no name, a second layout of the same name and an active name that no layout has are dropped,
	/// because a file that the user edited by hand must not stop the host from starting. A list, layout,
	/// editor area or panel text that the file leaves out (<see langword="null"/>) is dropped too. A layout whose
	/// editor area a file saved before 1.0 holds under former names takes the current names, so the next save writes
	/// those only.
	/// </remarks>
	public DockingLayoutStore(DockingLayoutStoreState? state = null)
	{
		if (state is null)
			return;

		foreach (DockingNamedLayout? layout in state.Layouts ?? [])
		{
			if (layout is null || layout.Editors is null || layout.Panels is null)
				continue;

			string name = layout.Name?.Trim() ?? string.Empty;

			if (name.Length > 0 && IndexOf(name) < 0)
				_layouts.Add(layout with { Name = name, Editors = layout.Editors.FoldFormerNames() });
		}

		DefaultLayout = (state.Default ?? state.DefaultLayout) is { Editors: not null, Panels: not null } fallback
			? fallback with { Editors = fallback.Editors.FoldFormerNames() }
			: null;

		ActiveName = state.ActiveName is { } active && IndexOf(active.Trim()) is >= 0 and var index ? _layouts[index].Name : null;
	}

	/// <summary>Raised after a layout was saved or deleted, or the layout in force changed.</summary>
	public event EventHandler? Changed;

	/// <summary>The saved layouts, in the order they were first saved.</summary>
	public IReadOnlyList<DockingNamedLayout> Layouts => [.. _layouts];

	/// <summary>
	/// What the host last saved for the default layout, or <see langword="null"/> when it saved none.
	/// </summary>
	public DockingNamedLayout? DefaultLayout { get; private set; }

	/// <summary>
	/// The name of the layout that is in force, or <see langword="null"/> while the default layout is.
	/// </summary>
	public string? ActiveName { get; private set; }

	/// <summary>Finds a layout by name.</summary>
	/// <param name="name">The name, in any case.</param>
	/// <returns>The layout, or <see langword="null"/> when none has the name.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	public DockingNamedLayout? Find(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		return IndexOf(name.Trim()) is >= 0 and var index ? _layouts[index] : null;
	}

	/// <summary>
	/// Saves a layout under a name, which replaces the layout that has the name already, and makes it the layout
	/// in force.
	/// </summary>
	/// <param name="name">The name; surrounding white space is removed.</param>
	/// <param name="editors">The editor area, as <see cref="EditorLayout.Capture"/> returned it.</param>
	/// <param name="panels">The state of the panels, as the adapter of the library returned it.</param>
	/// <returns>The saved layout, whose name keeps the case of <paramref name="name"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="name"/>, <paramref name="editors"/> or <paramref name="panels"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> holds no character other than white space.
	/// </exception>
	public DockingNamedLayout Save(string name, EditorLayoutState editors, string panels)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(editors);
		ArgumentNullException.ThrowIfNull(panels);

		string trimmed = name.Trim();

		if (trimmed.Length == 0)
			throw new ArgumentException("A layout has a name.", nameof(name));

		var layout = new DockingNamedLayout
		{
			Name = trimmed,
			Editors = editors.FoldFormerNames(),
			Panels = panels,
		};

		int index = IndexOf(trimmed);

		if (index >= 0)
			_layouts[index] = layout;
		else
			_layouts.Add(layout);

		ActiveName = trimmed;

		RaiseChanged();

		return layout;
	}

	/// <summary>
	/// Saves the state of the layout in force: into the layout that is active, or into the default layout
	/// while none is.
	/// </summary>
	/// <param name="editors">The editor area, as <see cref="EditorLayout.Capture"/> returned it.</param>
	/// <param name="panels">The state of the panels, as the adapter of the library returned it.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editors"/> or <paramref name="panels"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A host calls it before it switches, so what the user arranged after the last switch is kept,
	/// and again when it closes.
	/// </remarks>
	public void SaveActive(EditorLayoutState editors, string panels)
	{
		ArgumentNullException.ThrowIfNull(editors);
		ArgumentNullException.ThrowIfNull(panels);

		if (ActiveName is { } active && IndexOf(active) is >= 0 and var index)
			_layouts[index] = _layouts[index] with { Editors = editors.FoldFormerNames(), Panels = panels };
		else
			DefaultLayout = new DockingNamedLayout { Editors = editors.FoldFormerNames(), Panels = panels };

		RaiseChanged();
	}

	/// <summary>Makes a saved layout the one in force.</summary>
	/// <param name="name">The name in any case.</param>
	/// <param name="layout">The layout that has the name, for the host to apply.</param>
	/// <returns>
	/// <see langword="true"/> when a layout has the name, and <paramref name="layout"/> holds it; otherwise,
	/// <see langword="false"/>, <paramref name="layout"/> is <see langword="null"/>, and nothing changes.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <remarks>To make the default layout the one in force, call <see cref="SwitchToDefault"/>.</remarks>
	public bool TrySwitch(string name, [NotNullWhen(true)] out DockingNamedLayout? layout)
	{
		ArgumentNullException.ThrowIfNull(name);

		int index = IndexOf(name.Trim());

		if (index < 0)
		{
			layout = null;
			return false;
		}

		ActiveName = _layouts[index].Name;
		layout = _layouts[index];

		RaiseChanged();

		return true;
	}

	/// <summary>Makes the default layout the one in force, and raises <see cref="Changed"/>.</summary>
	/// <returns>
	/// What was last saved for the default layout, for the host to apply, or <see langword="null"/> when the host
	/// saved none and then opens its defaults.
	/// </returns>
	public DockingNamedLayout? SwitchToDefault()
	{
		ActiveName = null;

		RaiseChanged();

		return DefaultLayout;
	}

	/// <summary>
	/// Deletes a layout, and makes the default layout the one in force when it was the layout in force.
	/// </summary>
	/// <param name="name">The name, in any case.</param>
	/// <returns><see langword="true"/> when a layout had the name; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// When the deleted layout was in force, the store marks the default layout in force and changes nothing on
	/// screen: the host applies <see cref="DefaultLayout"/>, or the layout <see cref="SwitchToDefault"/> returns.
	/// </remarks>
	public bool Delete(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		int index = IndexOf(name.Trim());

		if (index < 0)
			return false;

		if (string.Equals(ActiveName, _layouts[index].Name, StringComparison.OrdinalIgnoreCase))
			ActiveName = null;

		_layouts.RemoveAt(index);

		RaiseChanged();

		return true;
	}

	/// <summary>
	/// Reads what the store holds as plain records, which a host saves with its own serializer and hands
	/// to the constructor at its next start.
	/// </summary>
	/// <returns>The saved layouts, the default layout and the name of the layout in force.</returns>
	public DockingLayoutStoreState Capture()
	{
		return new DockingLayoutStoreState
		{
			Layouts = [.. _layouts],
			DefaultLayout = DefaultLayout,
			ActiveName = ActiveName,
		};
	}

	private int IndexOf(string name) => _layouts.FindIndex(layout => string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase));

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
