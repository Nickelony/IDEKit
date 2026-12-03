using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.EditorGroups;

/// <summary>Chooses which open tab fills each place that a saved state names.</summary>
internal static class EditorGroupPlacementPlanner
{
	// A saved tab takes the first open tab of its document that no earlier place took, so a document that two saved groups hold keeps its tab in
	// the first one while a second open tab of it, such as one made by a split, fills the second. A group of the state that takes no tab is omitted.
	internal static IReadOnlyList<EditorGroupPlacement> Plan(
		IEnumerable<EditorTab> openTabs,
		IReadOnlyList<EditorGroupState> groups,
		DocumentUriComparer documents
	)
	{
		List<EditorTab> unplaced = [.. openTabs];
		List<EditorGroupPlacement> placements = [];

		foreach (EditorGroupState group in groups)
		{
			List<EditorTab> tabs = [];

			foreach (EditorTabState saved in (group.Tabs ?? []).Select(static tab => tab.FoldLegacy()))
			{
				if (!DocumentUri.TryParse(saved.DocumentUri, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri))
					continue;

				if (tabs.Exists(other => documents.Equals(other.DocumentUri, documentUri)))
					continue;

				if (unplaced.Find(candidate => documents.Equals(candidate.DocumentUri, documentUri)) is not { } tab)
					continue;

				_ = unplaced.Remove(tab);

				tabs.Add(tab);
			}

			if (tabs.Count > 0)
				placements.Add(new EditorGroupPlacement(group.Id, tabs, EditorLayoutStateConversion.OrderByUse(tabs, group, documents)));
		}

		return placements;
	}
}
