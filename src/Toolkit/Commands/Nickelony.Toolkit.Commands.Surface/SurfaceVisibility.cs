namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>
/// Decides which entries of a menu, a toolbar or a context menu show, once the state of the commands is read.
/// </summary>
internal static class SurfaceVisibility
{
	// Decides each entry of a list, the entries of its submenus included, and adds each entry whose answer changed to the list of changes. A
	// command shows when its context supports it, a submenu when one of its entries shows, and a separator only when a shown entry comes
	// before it and after it with no other separator between, so a hidden command never leaves a separator first, last or doubled.
	// Returns whether anything of the list shows.
	internal static bool Update(IReadOnlyList<SurfaceEntry> entries, List<SurfaceEntry> changes)
	{
		SurfaceSeparator? pending = null;
		bool isAnyShown = false;

		foreach (SurfaceEntry entry in entries)
		{
			if (entry is SurfaceSeparator separator)
			{
				// The first separator after a shown entry waits for the entry that follows it. Any other one is surplus.
				if (isAnyShown && pending is null)
					pending = separator;
				else
					Set(separator, isVisible: false, changes);

				continue;
			}

			bool isVisible = entry is SurfaceMenu menu ? Update(menu.Entries, changes) : entry is not SurfaceCommand { IsSupported: false };

			Set(entry, isVisible, changes);

			if (!isVisible)
				continue;

			isAnyShown = true;

			if (pending is not null)
			{
				Set(pending, isVisible: true, changes);
				pending = null;
			}
		}

		if (pending is not null)
			Set(pending, isVisible: false, changes);

		return isAnyShown;
	}

	private static void Set(SurfaceEntry entry, bool isVisible, List<SurfaceEntry> changes)
	{
		if (entry.SetVisible(isVisible))
			changes.Add(entry);
	}
}
