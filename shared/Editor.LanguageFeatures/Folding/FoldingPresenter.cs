using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;

#endif // AVALONIA

/// <summary>
/// Shows the folds of a folding controller in the folding margin of a text area, over the editor's own folding manager.
/// </summary>
/// <remarks>
/// <para>
/// A new set of folds updates the manager's sections instead of replacing them: a fold that starts where an earlier
/// one started keeps its state, so the folds a user collapsed stay collapsed. The sections are anchored
/// to the document, so they follow edits made before the next set arrives.
/// </para>
/// <para>
/// The presenter owns the manager and the margin it installs. The manager is valid for the document
/// it was installed over, so the owner disposes the presenter before the text area shows another document.
/// </para>
/// <para>
/// The text that stands for a folded block
/// takes its color from <see cref="EditorResourceKeys.EditorSurfaceFoldingPlaceholderForeground"/>. The engine holds
/// that brush in one static member that no style reaches, so the presenter reads the key through the text view
/// and assigns the member when the key changes. The member is shared by every editor of the process.
/// </para>
/// </remarks>
internal sealed class FoldingPresenter : IDisposable
{
	private static readonly Brush s_fallbackPlaceholderBrush = ArgbColor.FromRgb(0x80, 0x80, 0x80).ToBrush();

	private readonly TextArea _textArea;
	private readonly FoldingChevronMargin? _margin;
	private readonly ThemeResourceSource<Brush> _placeholderSource;

	private FoldingManager? _manager;

	/// <param name="textArea">The text area whose margin shows the folds.</param>
	/// <param name="configureMargin">
	/// Configures the folding margin, for example its pen, or <see langword="null"/> to keep its defaults.
	/// </param>
	/// <exception cref="InvalidOperationException">
	/// The text area has no document, or already has a folding manager.
	/// </exception>
	internal FoldingPresenter(TextArea textArea, Action<FoldingChevronMargin>? configureMargin)
	{
		if (textArea.Document is null)
			throw new InvalidOperationException("The text area has no document to fold.");

		if (textArea.GetService(typeof(FoldingManager)) is not null)
			throw new InvalidOperationException("The text area already has a folding manager.");

		_textArea = textArea;
		_manager = FoldingManager.Install(textArea);

		_placeholderSource = new ThemeResourceSource<Brush>(
			textArea.TextView,
			EditorResourceKeys.EditorSurfaceFoldingPlaceholderForeground,
			s_fallbackPlaceholderBrush
		);

		_placeholderSource.Changed += HandlePlaceholderChanged;

		ApplyPlaceholderBrush();

		try
		{
			FoldingChevronMargin margin = ReplaceManagedMargin(textArea, _manager);
			_margin = margin;

			configureMargin?.Invoke(margin);
		}
		catch
		{
			// The caller owns the presenter only once the constructor returns, so a failure here leaves the manager and the margin to this catch.
			Dispose();
			throw;
		}
	}

	/// <summary>
	/// Updates the sections of the folding manager to the folds, in the offsets of the document as it is now.
	/// </summary>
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

	/// <summary>
	/// Uninstalls the folding manager and removes its margin, which expands every fold; the method is idempotent.
	/// </summary>
	public void Dispose()
	{
		if (_manager is not { } manager)
			return;

		_manager = null;

		// A disposed presenter must not write the process-wide brush again when its theme changes.
		_placeholderSource.Changed -= HandlePlaceholderChanged;

		// The manager removes only the margin it installed, which this presenter replaced, so the chevron margin is removed here.
		if (_margin is { } margin)
			_textArea.LeftMargins.Remove(margin);

		FoldingManager.Uninstall(manager);
	}

	private void HandlePlaceholderChanged(object? sender, EventArgs e) => ApplyPlaceholderBrush();

	private void ApplyPlaceholderBrush()
	{
		FoldingElementGenerator.TextBrush = _placeholderSource.Value;
		_textArea.TextView.Redraw();
	}

	/// <summary>
	/// Replaces the margin the folding manager installed with the chevron margin, in the same place in the gutter.
	/// </summary>
	/// <param name="textArea">The text area whose margins are swapped.</param>
	/// <param name="manager">The manager the installed margin reads its folds from.</param>
	/// <returns>The installed chevron margin.</returns>
	private static FoldingChevronMargin ReplaceManagedMargin(TextArea textArea, FoldingManager manager)
	{
		// The install adds exactly one folding margin, which this method replaces.
		FoldingMargin installed = textArea.LeftMargins.OfType<FoldingMargin>().Single();
		int index = textArea.LeftMargins.IndexOf(installed);

		textArea.LeftMargins.RemoveAt(index);

		var margin = new FoldingChevronMargin { FoldingManager = manager };

		// Inserting at the same index keeps the margin where the editor's own margin was.
		textArea.LeftMargins.Insert(index, margin);
		return margin;
	}
}
