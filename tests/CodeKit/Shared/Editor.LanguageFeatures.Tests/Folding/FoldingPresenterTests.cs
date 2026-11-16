#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Folding;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.Text;
using Color = Avalonia.Media.Color;
using SolidColorBrush = Avalonia.Media.SolidColorBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Folding;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the presenter turns the folds of a controller into the sections of the editor's folding manager.
/// </summary>
[STATestClass]
public sealed class FoldingPresenterTests
{
	private const string Text = "a\nb\nc\nd\ne";

	private static FoldingManager? ManagerOf(TextEditor editor) => editor.TextArea.GetService(typeof(FoldingManager)) as FoldingManager;

	[TestMethod]
	public void ShowFolds_CreatesOneSectionPerFold_WithTheCollapsedTextAsItsTitle()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		using var presenter = new FoldingPresenter(editor.TextArea, configureMargin: null);

		presenter.ShowFolds([
			new FoldPlan(TextRange.FromBounds(1, 3), FoldingRangeKind.None, CollapsedText: null),
			new FoldPlan(TextRange.FromBounds(5, 9), FoldingRangeKind.Comment, CollapsedText: "..."),
		]);

		FoldingSection[] sections = [.. ManagerOf(editor)!.AllFoldings];

		Assert.AreEqual(2, sections.Length);
		Assert.AreEqual(1, sections[0].StartOffset);
		Assert.AreEqual(3, sections[0].EndOffset);
		Assert.IsTrue(string.IsNullOrEmpty(sections[0].Title));
		Assert.AreEqual("...", sections[1].Title);
	}

	[TestMethod]
	public void Dispose_StopsFollowingThePlaceholderKeyOfTheTheme()
	{
		TextEditor editor = TestHost.CreateEditor(Text);

		var first = new SolidColorBrush(Color.FromRgb(0x11, 0x22, 0x33));
		var second = new SolidColorBrush(Color.FromRgb(0x44, 0x55, 0x66));

		editor.TextArea.TextView.Resources[EditorResourceKeys.EditorSurfaceFoldingPlaceholderForeground] = first;

		var presenter = new FoldingPresenter(editor.TextArea, configureMargin: null);

		Assert.AreSame(first, FoldingElementGenerator.TextBrush);

		presenter.Dispose();
		editor.TextArea.TextView.Resources[EditorResourceKeys.EditorSurfaceFoldingPlaceholderForeground] = second;

		// The brush belongs to the process, so a disposed presenter must leave it to the presenters that are still alive.
		Assert.AreSame(first, FoldingElementGenerator.TextBrush);
	}

	[TestMethod]
	public void ShowFolds_AFoldThatReachesPastTheEndOfTheDocument_IsSkipped()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		using var presenter = new FoldingPresenter(editor.TextArea, configureMargin: null);

		presenter.ShowFolds([
			new FoldPlan(TextRange.FromBounds(1, 3), FoldingRangeKind.None, CollapsedText: null),
			new FoldPlan(TextRange.FromBounds(5, 40), FoldingRangeKind.None, CollapsedText: null),
		]);

		Assert.AreEqual(1, Assert.ContainsSingle(ManagerOf(editor)!.AllFoldings).StartOffset);
	}

	[TestMethod]
	public void ShowFolds_ASecondSetWithTheSameStart_KeepsTheStateOfTheSection()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		using var presenter = new FoldingPresenter(editor.TextArea, configureMargin: null);

		presenter.ShowFolds([new FoldPlan(TextRange.FromBounds(1, 3), FoldingRangeKind.None, CollapsedText: null)]);

		FoldingSection first = Assert.ContainsSingle(ManagerOf(editor)!.AllFoldings);
		first.IsFolded = true;

		presenter.ShowFolds([new FoldPlan(TextRange.FromBounds(1, 7), FoldingRangeKind.None, CollapsedText: "more")]);

		FoldingSection second = Assert.ContainsSingle(ManagerOf(editor)!.AllFoldings);

		Assert.AreSame(first, second);
		Assert.IsTrue(second.IsFolded);
		Assert.AreEqual(7, second.EndOffset);
		Assert.AreEqual("more", second.Title);
	}

	[TestMethod]
	public void Dispose_UninstallsTheManager_IsIdempotent_AndMakesShowFoldsDoNothing()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var presenter = new FoldingPresenter(editor.TextArea, configureMargin: null);

		presenter.ShowFolds([new FoldPlan(TextRange.FromBounds(1, 3), FoldingRangeKind.None, CollapsedText: null)]);

		presenter.Dispose();
		presenter.Dispose();

		presenter.ShowFolds([new FoldPlan(TextRange.FromBounds(1, 3), FoldingRangeKind.None, CollapsedText: null)]);

		Assert.IsNull(ManagerOf(editor));
	}

	[TestMethod]
	public void Constructor_ATextAreaWithAFoldingManager_Throws()
	{
		TextEditor editor = TestHost.CreateEditor(Text);
		var installed = FoldingManager.Install(editor.TextArea);

		Assert.ThrowsExactly<InvalidOperationException>(() => new FoldingPresenter(editor.TextArea, configureMargin: null));

		Assert.AreSame(installed, ManagerOf(editor));
	}
}
