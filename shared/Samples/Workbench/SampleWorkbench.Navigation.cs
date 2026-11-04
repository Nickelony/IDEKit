using System.IO;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Toolkit.Commands;
using Nickelony.CodeKit.Documents.FileSystem;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
#else
using Nickelony.CodeKit.Editor.Wpf.Navigation;
#endif

namespace Nickelony.Samples;

// Moving the caret to a definition, to a row of a list or to a problem, and renaming the symbol at the caret.
internal sealed partial class SampleWorkbench
{
	/// <summary>Shows a row of a list: it opens the file of the row when no tab shows it, activates its pane and selects the row's range.</summary>
	/// <returns><see langword="true"/> when the file could be shown; otherwise, <see langword="false"/>.</returns>
	internal async Task<bool> NavigateToAsync(SampleLocation location)
	{
		if (!File.Exists(location.DocumentId) && FindPane(location.DocumentId) is null)
		{
			Report($"{Path.GetFileName(location.DocumentId)} does not exist");
			return false;
		}

		SamplePane pane = await OpenAsync(location.DocumentId);

		// The pane may have become visible only now, so its layout runs before the location scrolls it.
		pane.Editor.UpdateLayout();

		int length = pane.Editor.Document.TextLength;
		int start = Math.Clamp(location.Range.Offset, 0, length);

		var selection = new TextRange(start, Math.Clamp(location.Range.Length, 0, length - start));

		pane.Editor.TextArea.ApplyLocation(
			new NavigationLocation(DocumentId: pane.FilePath, CaretOffset: start, selection, PreferredDocumentLine: null)
		);

		_navigatedPane = pane;

		return true;
	}

	/// <summary>Lists the references of the symbol at the caret of the pane in <see cref="SamplePanels.References"/>.</summary>
	internal async Task FindReferencesAsync(SamplePane? pane)
	{
		if (pane is not null)
			await ShowReferencesAsync(pane);
	}

	/// <summary>Selects the first problem of the active pane after the caret, wrapping to the first one.</summary>
	internal bool GoToNextProblem() => ActivePane is { } pane && SelectNextProblem(pane);

	private async Task<SelectionReading> GoToDefinitionAsync(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		_navigatedPane = null;

		if (!await pane.Session.Language.Definitions.GoToDefinitionAsync())
			throw new CommandUnavailableException($"No definition was found at the caret of {pane.Title}.");

		Report("Moved to the definition");

		// A definition in another document opens or activates its tab, so the caret is in the tab that the navigation reached last.
		return ReadSelection(new ReadSelectionArguments((_navigatedPane ?? pane).FilePath));
	}

	private async Task<LocationsReading> FindReferencesAsync(FindReferencesArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);
		RequireNonNegative(arguments.MaxCount, "maxCount");

		return ReadLocations(await ShowReferencesAsync(pane), arguments.MaxCount);
	}

	private async Task<IReadOnlyList<SampleLocation>> ShowReferencesAsync(SamplePane pane)
	{
		IReadOnlyList<ReferenceLocation> references = await pane.Session.Language.References.FindAsync();
		int shown = Panels.ShowReferences(references);

		Report(references.Count == 0 ? "No references were found at the caret" : $"{shown} reference(s)");

		return Panels.References;
	}

	private SelectionReading GoToNextProblem(DocumentArguments arguments)
	{
		SamplePane pane = RequireDocument(arguments.Path);

		if (!SelectNextProblem(pane))
			throw new CommandUnavailableException($"{pane.Title} has no problems.");

		return ReadSelection(new ReadSelectionArguments(pane.FilePath));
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
			Report($"{pane.Title} has no problems");
			return false;
		}

		problems = [.. problems.OrderBy(problem => problem.Offset)];

		int caret = pane.Editor.CaretOffset;
		int next = problems.FindIndex(problem => problem.Offset > caret);
		TextRange target = problems[Math.Max(next, 0)];

		pane.Editor.TextArea.ApplyLocation(
			new NavigationLocation(DocumentId: pane.FilePath, CaretOffset: target.Offset, Selection: target, PreferredDocumentLine: null)
		);

		return true;
	}

	/// <summary>Returns the word at the caret of the pane, which the rename window offers as the new name to edit.</summary>
	internal static string GetSymbolAtCaret(SamplePane pane) => pane.Editor.TextArea.GetWordFromOffset(pane.Editor.CaretOffset) ?? string.Empty;

	/// <summary>Renames the symbol at the caret of the pane in every document the language provider names, open or not.</summary>
	/// <returns>The number of documents the rename changed.</returns>
	/// <exception cref="CommandUnavailableException">The new name is empty, or the caret is on no symbol.</exception>
	internal async Task<int> RenameAsync(SamplePane pane, string newName)
	{
		if (string.IsNullOrWhiteSpace(newName))
			throw new CommandUnavailableException("The new name is empty.");

		if (await pane.Session.Language.Rename.RequestEditsAsync(newName.Trim()) is not { } edit)
			throw new CommandUnavailableException("There is no symbol to rename at the caret.");

		int changed = await _documents.ApplyEditAsync(edit);
		Report($"Renamed in {changed} document(s)");

		return changed;
	}

	/// <summary>Runs the command that renames the symbol at the caret, which the rename window does once it has collected the new name.</summary>
	internal Task RenameSymbolAsync(string newName) => Runner.RunAsync(CommandRunRequest.Create(SampleCommandIds.RenameTo, new RenameToArguments(newName)));

	private async Task<bool> NavigateToDefinitionAsync(DefinitionLocation location, CancellationToken cancellationToken)
	{
		// A location in the requesting document moves its caret in the binding, so this callback serves the other documents only.
		if (location.DocumentId is not { } documentId)
			return false;

		SamplePane pane = await OpenAsync(documentId);
		int offset = TextLineMap.Build(pane.Editor.Text).GetOffset(location.NavigationStart);

		return await NavigateToAsync(new SampleLocation(string.Empty, pane.FilePath, new TextRange(offset, 0)));
	}
}
