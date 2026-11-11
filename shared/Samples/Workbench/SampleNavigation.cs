using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
#else
using Nickelony.CodeKit.Editor.Wpf.Navigation;
#endif

namespace Nickelony.Samples;

/// <summary>Goes to the definition, the references and the problems of a document, and renames the symbol at the caret.</summary>
internal sealed class SampleNavigation
{
	private readonly SampleTabs _tabs;
	private readonly SampleDocuments _documents;
	private readonly SamplePanels _panels;
	private readonly SampleStatusBar _statusBar;
	private readonly SampleQueries _queries;

	/// <param name="tabs">Holds the panes that a navigation opens and moves the caret in.</param>
	/// <param name="documents">The store that applies the edits of a rename.</param>
	/// <param name="panels">Lists the references that a search found.</param>
	/// <param name="statusBar">Receives the outcome of each navigation.</param>
	/// <param name="queries">Reads the selection that a navigation leaves.</param>
	internal SampleNavigation(SampleTabs tabs, SampleDocuments documents, SamplePanels panels, SampleStatusBar statusBar, SampleQueries queries)
	{
		_tabs = tabs;
		_documents = documents;
		_panels = panels;
		_statusBar = statusBar;
		_queries = queries;
	}

	/// <summary>Returns the word at the caret of the pane, which the rename window offers as the new name to edit.</summary>
	internal static string GetSymbolAtCaret(SamplePane pane) => pane.Editor.TextArea.GetWordFromOffset(pane.Editor.CaretOffset) ?? string.Empty;

	/// <summary>Lists the references of the symbol at the caret of the pane in <see cref="SamplePanels.References"/>.</summary>
	internal async Task FindReferencesAsync(SamplePane? pane)
	{
		if (pane is not null)
			await ShowReferencesAsync(pane);
	}

	/// <summary>Selects the first problem of the active pane after the caret, wrapping to the first one.</summary>
	internal bool GoToNextProblem() => _tabs.ActivePane is { } pane && SelectNextProblem(pane);

	/// <summary>Renames the symbol at the caret of the pane in every document the language provider names, open or not.</summary>
	/// <returns>The number of documents the rename changed.</returns>
	/// <exception cref="CommandUnavailableException">The new name is empty, or the caret is on no symbol.</exception>
	internal async Task<int> RenameAsync(SamplePane pane, string newName)
	{
		if (string.IsNullOrWhiteSpace(newName))
			throw new CommandUnavailableException("The new name is empty.");

		if (await pane.Session.Language.Rename.PrepareAsync() is null)
			throw new CommandUnavailableException("There is no symbol to rename at the caret.");

		if (await pane.Session.Language.Rename.RequestEditsAsync(newName.Trim()) is not { } edit)
			throw new CommandUnavailableException("There is no symbol to rename at the caret.");

		int changed = await _documents.ApplyEditAsync(edit);
		_statusBar.Report($"Renamed in {changed} document(s)");

		return changed;
	}

	internal async Task<SelectionReading> GoToDefinitionAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		_tabs.NavigatedPane = null;

		if (!await pane.Session.Language.Definitions.GoToDefinitionAsync())
			throw new CommandUnavailableException($"No definition was found at the caret of {pane.Title}.");

		_statusBar.Report("Moved to the definition");

		// A definition in another document opens or activates its tab, so the caret is in the tab that the navigation reached last.
		return _queries.ReadSelection(new ReadSelectionArguments((_tabs.NavigatedPane ?? pane).FilePath));
	}

	internal async Task<LocationsReading> FindReferencesAsync(FindReferencesArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleQueries.RequireNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(await ShowReferencesAsync(pane), _panels.ReferenceLines, arguments.MaxCount);
	}

	internal SelectionReading GoToNextProblem(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (!SelectNextProblem(pane))
			throw new CommandUnavailableException($"{pane.Title} has no problems.");

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	private async Task<IReadOnlyList<SampleLocation>> ShowReferencesAsync(SamplePane pane)
	{
		IReadOnlyList<ReferenceLocation> references = await pane.Session.Language.References.FindAsync();
		int shown = _panels.ShowReferences(references, _tabs.Panes.ReadText);

		_statusBar.Report(references.Count == 0 ? "No references were found at the caret" : $"{shown} reference(s)");

		return _panels.References;
	}

	// The problems come from the diagnostics of the pane itself, so the pane need not be the one that the lists follow.
	private bool SelectNextProblem(SamplePane pane)
	{
		List<TextRange> problems = [];

		if (pane.Session.Language.Diagnostics is { } diagnostics)
		{
			for (int index = 0; index < diagnostics.Current.Count; index++)
			{
				if (diagnostics.TryGetShownRange(index, out TextRange range))
					problems.Add(range);
			}
		}

		if (problems.Count == 0)
		{
			_statusBar.Report($"{pane.Title} has no problems");
			return false;
		}

		problems = [.. problems.OrderBy(problem => problem.Offset)];

		int caret = pane.Editor.CaretOffset;
		int next = problems.FindIndex(problem => problem.Offset > caret);

		TextRange target = problems[Math.Max(next, 0)];

		pane.Editor.TextArea.ApplyLocation(
			new NavigationLocation(DocumentUri: DocumentUri.FromLocalPath(pane.FilePath), CaretOffset: target.Offset, Selection: target, PreferredDocumentLine: null)
		);

		return true;
	}
}
