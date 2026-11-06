using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
#if AVALONIAEDIT
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
#else
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;

#endif

/// <summary>Shows the folds of a folding controller in the folding margin of a text area, over the editor's own folding manager.</summary>
/// <remarks>
/// <para>
/// A new set of folds updates the manager's sections instead of replacing them: a fold that starts where an earlier one started keeps its state,
/// so the folds a user collapsed stay collapsed. The sections are anchored to the document, so they follow edits made before the next set arrives.
/// </para>
/// <para>
/// The presenter owns the manager and the margin it installs. The manager is valid for the document it was installed over, so the owner disposes
/// the presenter before the text area shows another document.
/// </para>
/// </remarks>
internal sealed class FoldingPresenter : IDisposable
{
	private readonly TextArea _textArea;

	private FoldingManager? _manager;

	/// <param name="textArea">The text area whose margin shows the folds.</param>
	/// <param name="configureMargin">Configures the folding margin, for example its brushes, or <see langword="null"/> to keep its defaults.</param>
	/// <exception cref="InvalidOperationException">The text area has no document, or already has a folding manager.</exception>
	internal FoldingPresenter(TextArea textArea, Action<FoldingMargin>? configureMargin)
	{
		if (textArea.Document is null)
			throw new InvalidOperationException("The text area has no document to fold.");

		if (textArea.GetService(typeof(FoldingManager)) is not null)
			throw new InvalidOperationException("The text area already has a folding manager.");

		_textArea = textArea;
		_manager = FoldingManager.Install(textArea);

		if (configureMargin is null)
			return;

		try
		{
			foreach (FoldingMargin margin in textArea.LeftMargins.OfType<FoldingMargin>())
				configureMargin(margin);
		}
		catch
		{
			// The caller owns the presenter only once the constructor returns, so a callback that throws leaves the manager to this catch.
			Dispose();
			throw;
		}
	}

	/// <summary>Updates the sections of the folding manager to the folds, in the offsets of the document as it is now.</summary>
	/// <param name="folds">The folds in start order, whose offsets address the current document.</param>
	/// <remarks>
	/// A fold that reaches past the end of the document is skipped. A call after <see cref="Dispose"/> does nothing.
	/// </remarks>
	internal void ShowFolds(IReadOnlyList<FoldPlan> folds)
	{
		if (_manager is not { } manager)
			return;

		int textLength = _textArea.Document?.TextLength ?? 0;
		List<NewFolding> newFoldings = new(folds.Count);

		foreach (FoldPlan fold in folds)
		{
			if (fold.Range.EndOffset > textLength)
				continue;

			newFoldings.Add(new NewFolding(fold.Range.Offset, fold.Range.EndOffset) { Name = fold.CollapsedText });
		}

		manager.UpdateFoldings(newFoldings, firstErrorOffset: -1);
	}

	/// <summary>Uninstalls the folding manager and removes its margin, which expands every fold; the method is idempotent.</summary>
	public void Dispose()
	{
		if (_manager is not { } manager)
			return;

		_manager = null;

		FoldingManager.Uninstall(manager);
	}
}
