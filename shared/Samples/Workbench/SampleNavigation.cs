using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.Samples;

/// <summary>
/// Goes to the definition, the references and the problems of a document, and renames the symbol at the caret.
/// </summary>
internal sealed class SampleNavigation
{
	private const string NoSymbolToRename = "There is no symbol to rename at the caret.";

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

	/// <summary>
	/// Returns the word at the caret of the pane, which the rename window offers as the new name to edit.
	/// </summary>
	internal static string GetSymbolAtCaret(SamplePane pane) => pane.CodeEditor.GetWordAt(pane.Editor.CaretOffset) ?? string.Empty;

	/// <summary>
	/// Asks the language provider whether the symbol at the caret can be renamed, before the rename window opens.
	/// </summary>
	/// <param name="pane">The pane whose caret names the symbol.</param>
	/// <remarks>
	/// The name is the placeholder that the provider prepared, or the word at the caret when the provider cannot prepare a rename.
	/// The window does not open when the symbol cannot be renamed, which the status bar says with the explanation of the provider,
	/// or when the request was canceled.
	/// </remarks>
	/// <returns>The name that the rename window offers for editing, or <see langword="null"/> when the window does not open.</returns>
	internal async Task<string?> PrepareRenameAsync(SamplePane pane)
	{
		RenamePreparationResult result = await pane.Session.Language.Rename.PrepareAsync();

		switch (result.Outcome)
		{
			case RenamePreparationOutcome.Renameable when result.Preparation is { } preparation:
				return preparation.Placeholder;

			case RenamePreparationOutcome.NotRenameable:
				_statusBar.Report(result.Message ?? NoSymbolToRename);
				return null;

			case RenamePreparationOutcome.Canceled:
				return null;

			default:
				return GetSymbolAtCaret(pane);
		}
	}

	/// <summary>
	/// Lists the references of the symbol at the caret of the pane in <see cref="SamplePanels.References"/>.
	/// </summary>
	internal async Task FindReferencesAsync(SamplePane? pane)
	{
		if (pane is not null)
			await ShowReferencesAsync(pane);
	}

	/// <summary>
	/// Opens the call hierarchy of the function at the caret of a document in <see cref="SamplePanels.Hierarchy"/>,
	/// with its first level listed.
	/// </summary>
	/// <exception cref="CommandUnavailableException">
	/// The language has no call hierarchy, or the caret names no function.
	/// </exception>
	internal async Task<HierarchyReading> ShowCallHierarchyAsync(DocumentArguments arguments, HierarchyDirection direction)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleHierarchy hierarchy = pane.Session.Language.Hierarchy;

		if (!hierarchy.HasCalls)
			throw new CommandUnavailableException($"No language provider answers a call hierarchy for {pane.Title}.");

		HierarchyTree tree = await hierarchy.OpenCallsAsync(direction);

		if (tree.Roots.Count == 0)
			throw new CommandUnavailableException($"No function was found at the caret of {pane.Title}.");

		_panels.ShowHierarchy(tree, _tabs.Panes.ReadText);

		// The root opens at once, so the panel lists the callers or the callees of the function that was asked about; a root with no answer stays closed.
		await tree.ExpandAsync(tree.Roots[0]);

		int count = tree.Roots[0].Children?.Count ?? 0;
		string side = direction == HierarchyDirection.IncomingCalls ? "Incoming" : "Outgoing";

		_statusBar.Report($"{side} calls of {tree.Roots[0].Item.Name}: {count}");

		return _panels.HierarchyReading;
	}

	/// <summary>
	/// Expands or collapses one row of <see cref="SamplePanels.Hierarchy"/>; an expansion asks the language provider
	/// for the next level once.
	/// </summary>
	/// <exception cref="CommandUnavailableException">
	/// No hierarchy is open, the row does not exist, or the provider has no answer.
	/// </exception>
	internal async Task<HierarchyReading> ToggleHierarchyAsync(ToggleHierarchyArguments arguments)
	{
		if (_panels.HierarchyTree is not { } tree)
			throw new CommandUnavailableException("No hierarchy is open. Show the incoming or the outgoing calls of a function first.");

		IReadOnlyList<HierarchyNode> nodes = _panels.HierarchyNodes;

		if (arguments.Index < 0 || arguments.Index >= nodes.Count)
			throw new CommandUnavailableException($"The hierarchy panel has {nodes.Count} row(s), so it has no row {arguments.Index}.");

		HierarchyNode node = nodes[arguments.Index];

		if (node.IsExpanded)
			tree.Collapse(node);
		else if (!await tree.ExpandAsync(node))
			throw new CommandUnavailableException($"The language provider has no answer for {node.Item.Name}.");

		return _panels.HierarchyReading;
	}

	/// <summary>
	/// Toggles a row for a pointer or a key of the window; a row the provider has no answer for reports
	/// it in the status bar.
	/// </summary>
	internal async Task ToggleHierarchyRowAsync(int index)
	{
		try
		{
			await ToggleHierarchyAsync(new ToggleHierarchyArguments(index));
		}
		catch (CommandUnavailableException exception)
		{
			_statusBar.Report(exception.Message);
		}
	}

	/// <summary>Moves the caret to the place before the one it is at, in this document or another.</summary>
	/// <exception cref="CommandUnavailableException">The navigation history holds no place to go back to.</exception>
	internal Task GoBackAsync() => GoToPlaceAsync(_tabs.History.BeginBack, "There is no place to go back to.", "Went back");

	/// <summary>Moves the caret to the place that Back came from.</summary>
	/// <exception cref="CommandUnavailableException">
	/// The navigation history holds no place to go forward to.
	/// </exception>
	internal Task GoForwardAsync() => GoToPlaceAsync(_tabs.History.BeginForward, "There is no place to go forward to.", "Went forward");

	/// <summary>Moves the caret to the last place that was edited, and to older ones when it is called again.</summary>
	/// <exception cref="CommandUnavailableException">The navigation history holds no older edit place.</exception>
	internal Task GoToPreviousEditAsync() => GoToPlaceAsync(_tabs.History.BeginPreviousEdit, "There is no earlier edit place.", "Went to the last edit");

	/// <summary>Moves the caret to the edit place after the one that the last edit step reached.</summary>
	/// <exception cref="CommandUnavailableException">The navigation history holds no newer edit place.</exception>
	internal Task GoToNextEditAsync() => GoToPlaceAsync(_tabs.History.BeginNextEdit, "There is no later edit place.", "Went to the next edit");

	/// <summary>Selects the first problem of the active pane after the caret, wrapping to the first one.</summary>
	internal bool GoToNextProblem() => _tabs.ActivePane is { } pane && SelectNextProblem(pane);

	/// <summary>
	/// Renames the symbol at the caret of the pane in every document the language provider names, open or not.
	/// </summary>
	/// <returns>The number of documents the rename changed.</returns>
	/// <exception cref="CommandUnavailableException">
	/// The new name is empty, the caret is on no symbol, or the language provider refused the rename.
	/// </exception>
	internal async Task<int> RenameAsync(SamplePane pane, string newName)
	{
		if (string.IsNullOrWhiteSpace(newName))
			throw new CommandUnavailableException("The new name is empty.");

		RenamePreparationResult preparation = await pane.Session.Language.Rename.PrepareAsync();

		if (preparation.Outcome == RenamePreparationOutcome.NotRenameable)
			throw new CommandUnavailableException(preparation.Message ?? NoSymbolToRename);

		RenameResult renamed = await pane.Session.Language.Rename.RequestEditsAsync(newName.Trim());

		if (renamed.Edit is not { } edit)
			throw new CommandUnavailableException(DescribeRefusal(renamed));

		int changed;

		// The step names the new name, so Edit > Undo says which rename it takes back.
		using (_documents.Undo.UndoTracker.BeginGroup($"Rename symbol to {newName.Trim()}"))
			changed = await _documents.ApplyEditAsync(edit);

		_statusBar.Report($"Renamed in {changed} document(s)");

		return changed;
	}

	// The server's own explanation of a refusal reaches the user, as the one of the preparation does.
	internal static string DescribeRefusal(RenameResult result) =>
		result.Outcome switch
		{
			RenameOutcome.Rejected => result.Message ?? "The language server refused the rename.",
			RenameOutcome.FileOperationsWithheld => "The rename changes files, which this sample does not apply.",
			RenameOutcome.Failed => "The language server did not answer the rename.",
			_ => NoSymbolToRename,
		};

	internal Task<SelectionReading> GoToDefinitionAsync(DocumentArguments arguments) =>
		GoToAsync(arguments, "definition", static definitions => definitions.GoToDefinitionAsync());

	internal Task<SelectionReading> GoToTypeDefinitionAsync(DocumentArguments arguments) =>
		GoToAsync(arguments, "type definition", static definitions => definitions.GoToTypeDefinitionAsync());

	internal Task<SelectionReading> GoToDeclarationAsync(DocumentArguments arguments) =>
		GoToAsync(arguments, "declaration", static definitions => definitions.GoToDeclarationAsync());

	/// <summary>
	/// Lists the implementations of the symbol at the caret in the references panel, and moves the caret
	/// when there is one.
	/// </summary>
	/// <exception cref="CommandUnavailableException">The language provider finds no implementation.</exception>
	internal async Task<LocationsReading> FindImplementationsAsync(FindReferencesArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleQueries.ValidateNonNegative(arguments.MaxCount, "maxCount");

		_tabs.NavigatedPane = null;

		ImplementationNavigationResult? found = await pane.Session.Language.Definitions.GoToImplementationAsync();

		if (found is not { Locations.Count: > 0 })
			throw new CommandUnavailableException($"No implementation was found at the caret of {pane.Title}.");

		IReadOnlyList<DefinitionLocation> implementations = found.Locations;

		DocumentUri paneUri = SampleDocuments.UriOf(pane.FilePath);

		// A location in the requested document names no URI.
		IReadOnlyList<ReferenceLocation> locations =
		[
			.. implementations.Select(location => new ReferenceLocation(
				location.DocumentUri ?? paneUri,
				location.SelectionRange ?? location.TargetRange
			)),
		];

		_panels.ShowReferences(locations, _tabs.Panes.ReadText);
		_statusBar.Report(found.Navigated ? "Moved to the implementation" : $"{implementations.Count} implementation(s)");

		return SampleQueries.ReadLocations(_panels.References, _panels.ReferenceLines, arguments.MaxCount);
	}

	/// <summary>Opens the target of the link that holds the caret of a document.</summary>
	/// <exception cref="CommandUnavailableException">
	/// The language has no link provider, or no link that can be opened holds the caret.
	/// </exception>
	internal async Task<SelectionReading> OpenLinkAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (pane.Session.Language.Links is not { } links)
			throw new CommandUnavailableException($"No link provider answers links for {pane.Title}.");

		_tabs.NavigatedPane = null;

		if (!await links.OpenAtCaretAsync())
			throw new CommandUnavailableException($"No link that can be opened holds the caret of {pane.Title}.");

		_statusBar.Report("Opened the link");

		// The target opens or activates its tab, so the caret is in the tab that the link reached.
		return _queries.ReadSelection(new ReadSelectionArguments((_tabs.NavigatedPane ?? pane).FilePath));
	}

	private async Task<SelectionReading> GoToAsync(DocumentArguments arguments, string target, Func<SampleDefinitionNavigation, Task<bool>> goToAsync)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		_tabs.NavigatedPane = null;

		// The history that the pane's observer attached records the jump once the caret moved, so a symbol with no definition leaves it as it was.
		if (!await goToAsync(pane.Session.Language.Definitions))
			throw new CommandUnavailableException($"No {target} was found at the caret of {pane.Title}.");

		_statusBar.Report($"Moved to the {target}");

		// A target in another document opens or activates its tab, so the caret is in the tab that the navigation reached last.
		return _queries.ReadSelection(new ReadSelectionArguments((_tabs.NavigatedPane ?? pane).FilePath));
	}

	internal async Task<LocationsReading> FindReferencesAsync(FindReferencesArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);
		SampleQueries.ValidateNonNegative(arguments.MaxCount, "maxCount");

		return SampleQueries.ReadLocations(await ShowReferencesAsync(pane), _panels.ReferenceLines, arguments.MaxCount);
	}

	/// <summary>
	/// Grows the selection of a document to the next enclosing syntax range of the language provider.
	/// </summary>
	/// <exception cref="CommandUnavailableException">
	/// The language has no selection range provider, or no larger range encloses the selection.
	/// </exception>
	internal async Task<SelectionReading> ExpandSelectionAsync(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (pane.Session.Language.Selection is not { } selection)
			throw new CommandUnavailableException($"No language server answers selection ranges for {pane.Title}.");

		if (!await selection.ExpandAsync())
			throw new CommandUnavailableException($"No larger syntax range encloses the selection of {pane.Title}.");

		_statusBar.Report("Expanded the selection");

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	/// <summary>Restores the selection of a document before its last expansion.</summary>
	/// <exception cref="CommandUnavailableException">
	/// The language has no selection range provider, or the selection did not grow by a step.
	/// </exception>
	internal SelectionReading ShrinkSelection(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (pane.Session.Language.Selection is not { } selection)
			throw new CommandUnavailableException($"No language server answers selection ranges for {pane.Title}.");

		if (!selection.Shrink())
			throw new CommandUnavailableException($"The selection of {pane.Title} has no expansion to undo.");

		_statusBar.Report("Shrank the selection");

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
	}

	/// <summary>Moves the caret of a document to the partner of the bracket it touches.</summary>
	/// <exception cref="CommandUnavailableException">
	/// The caret touches no bracket, or the bracket it touches has no partner.
	/// </exception>
	internal SelectionReading GoToMatchingBracket(DocumentArguments arguments)
	{
		SamplePane pane = _tabs.RequireDocument(arguments.Path);

		if (!pane.Session.Editing.MoveToMatchingBracket())
			throw new CommandUnavailableException($"The caret of {pane.Title} does not touch a bracket that has a partner.");

		return _queries.ReadSelection(new ReadSelectionArguments(pane.FilePath));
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

		using NavigationStep? jump = _tabs.History.BeginJump(pane);

		pane.CodeEditor.ApplyLocation(
			new NavigationLocation(
				DocumentUri: SampleDocuments.UriOf(pane.FilePath),
				CaretOffset: target.Offset,
				Selection: target,
				PreferredLineNumber: null
			)
		);

		jump?.Complete();

		return true;
	}

	// A place that cannot be shown belongs to a document that is gone or unreadable, so the places of that document go and the step tries the
	// next place. The step changes the history only when it completes.
	private async Task GoToPlaceAsync(Func<SamplePane, NavigationStep?> begin, string noPlaceReason, string shownMessage)
	{
		SamplePane pane = _tabs.RequirePane();

		while (true)
		{
			using NavigationStep? step = begin(pane);

			if (step?.Target is not { } place)
				throw new CommandUnavailableException(noPlaceReason);

			if (await _tabs.ShowPlaceAsync(place))
			{
				step.Complete();
				_statusBar.Report(shownMessage);

				return;
			}

			if (place.DocumentUri is { } gone)
				_tabs.History.Forget(gone);
		}
	}
}
