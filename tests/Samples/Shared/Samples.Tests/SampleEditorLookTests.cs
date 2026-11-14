#if AVALONIAEDIT
using Avalonia.Controls;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
#else
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Folding;
#endif

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the modern look of the sample editors: what it changes on an editor, and that turning it off puts the engine's look back.</summary>
[STATestClass]
public sealed class SampleEditorLookTests
{
	[TestMethod]
	public async Task AnEditorThatOpens_HasTheModernLook_WithoutTheDottedLineOfTheEngine()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				var margins = pane.Editor.TextArea.LeftMargins;

				Assert.IsTrue(workbench.Tabs.ModernLookEnabled);
				Assert.IsTrue(pane.Session.Look.IsModern);
				Assert.HasCount(1, margins.OfType<LineNumberMargin>().ToArray());
				Assert.AreNotEqual(typeof(LineNumberMargin), margins.OfType<LineNumberMargin>().Single().GetType());
				Assert.IsFalse(margins.Any(margin => DottedLineMargin.IsDottedLineMargin(margin)));
				Assert.IsTrue(pane.Editor.Options.HighlightCurrentLine);
				Assert.IsNull(pane.Editor.TextArea.SelectionBorder);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task ToggleModernLook_PutsTheEnginesMarginsAndOptionsBack_AndTakesThemAwayAgain()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				var margins = pane.Editor.TextArea.LeftMargins;

				workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);

				Assert.IsFalse(workbench.Tabs.ModernLookEnabled);
				Assert.IsFalse(pane.Session.Look.IsModern);
				Assert.HasCount(1, margins.OfType<LineNumberMargin>().ToArray());
				Assert.AreEqual(typeof(LineNumberMargin), margins.OfType<LineNumberMargin>().Single().GetType());
				Assert.HasCount(1, margins.Where(margin => DottedLineMargin.IsDottedLineMargin(margin)).ToArray());
				Assert.IsFalse(pane.Editor.Options.HighlightCurrentLine);

				workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);

				Assert.IsTrue(pane.Session.Look.IsModern);
				Assert.AreNotEqual(typeof(LineNumberMargin), margins.OfType<LineNumberMargin>().Single().GetType());
				Assert.IsFalse(margins.Any(margin => DottedLineMargin.IsDottedLineMargin(margin)));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheModernLook_KeepsTheTextPaddingLastInTheGutter_WhenAMarginJoinsLater()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();
				var margins = pane.Editor.TextArea.LeftMargins;

				Assert.IsInstanceOfType<Border>(margins[^1]);

				// A new language session installs its folding margin at the end of the gutter, behind the padding.
				pane.Session.ReplaceLanguage(pane.Session.Features);

				await SampleTestHost.WaitUntilAsync(() => margins[^1] is Border, "The padding did not move back to the end of the gutter.");

				Assert.HasCount(1, margins.OfType<Border>().ToArray());
			}
		);
	}

	[TestMethod]
	public async Task TheModernLook_ReplacesTheChevronMarginOfTheLibrary_AndSwitchingItOffBringsItBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(workbench.Files.ReadmePath);
				var margins = pane.Editor.TextArea.LeftMargins;

				// Only a document with folds has a folding margin, and the headings of a Markdown file fold.
				await SampleTestHost.WaitUntilAsync(() => margins.OfType<FoldingChevronMargin>().Any(), "The folding margin did not join the gutter.");

				FoldingChevronMargin library = margins.OfType<FoldingChevronMargin>().Single();

				Assert.IsFalse(IsShown(library));
				Assert.AreEqual(1, margins.Count(IsFadingChevronMargin));

				workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);

				Assert.IsTrue(IsShown(library));
				Assert.AreEqual(0, margins.Count(IsFadingChevronMargin));
			}
		);
	}

	[TestMethod]
	public async Task AFoldingMarginThatJoinsAfterTheLook_GetsItsReplacement_WithoutAChangeDuringTheGutterEvent()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = await workbench.Tabs.OpenAsync(workbench.Files.ReadmePath);
				var margins = pane.Editor.TextArea.LeftMargins;

				await SampleTestHost.WaitUntilAsync(() => margins.Count(IsFadingChevronMargin) == 1, "The chevron margin was not replaced.");

				// A new language session removes the folding margin and installs another one, each change inside the event of the gutter.
				pane.Session.ReplaceLanguage(pane.Session.Features);

				await SampleTestHost.WaitUntilAsync(
					() => margins.Count(IsFadingChevronMargin) == 1 && margins.OfType<FoldingChevronMargin>().Count(margin => !IsShown(margin)) == 1,
					"The new chevron margin was not replaced."
				);

				Assert.HasCount(1, margins.OfType<FoldingChevronMargin>().ToArray());
			}
		);
	}

	// The text view reads its font from the template of the editor, so the height is only real in an editor that sits in a window.
	[TestMethod]
#if !AVALONIAEDIT
	[TestCategory(TestCategories.InteractiveWindow)]
#endif
	public async Task TheModernLook_GivesALineAtLeastTheHeightOfMonaco_AndSwitchingItOffLeavesTheHeightTheEngineDrawsByItself()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				SamplePane pane = window.Workbench.LuaPane();
				var textView = pane.Editor.TextArea.TextView;

				window.UpdateLayout();

				double modern = textView.DefaultLineHeight;

				window.Workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);
				window.UpdateLayout();

				double classic = textView.DefaultLineHeight;

				Assert.IsGreaterThanOrEqualTo(1.35 * pane.Editor.FontSize - 0.5, modern);
				Assert.IsLessThanOrEqualTo(modern, classic);

				window.Workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);
				window.UpdateLayout();

				Assert.AreEqual(modern, textView.DefaultLineHeight, 0.01);

				return Task.CompletedTask;
			}
		);
	}

#if !AVALONIAEDIT
	// The vertical scroll bar floats over the text only in the modern look; the engine's template gives it a column of its own.
	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public async Task TheModernLook_LetsTheScrollBarsFloatOverTheText_AndSwitchingItOffGivesThemAColumn()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				TextEditor editor = window.Workbench.LuaPane().Editor;

				window.UpdateLayout();

				(double viewerWidth, double presenterWidth) = ScrollAreaWidths(editor);

				Assert.AreEqual(viewerWidth, presenterWidth, 0.5);

				window.Workbench.Commands.RunCommand(SampleCommandIds.ToggleModernLook);
				window.UpdateLayout();

				(viewerWidth, presenterWidth) = ScrollAreaWidths(editor);

				Assert.IsLessThan(viewerWidth - 8.0, presenterWidth);

				return Task.CompletedTask;
			}
		);
	}

	private static (double ViewerWidth, double PresenterWidth) ScrollAreaWidths(TextEditor editor)
	{
		var viewer = (ScrollViewer)editor.Template.FindName("PART_ScrollViewer", editor);
		var presenter = (FrameworkElement)viewer.Template.FindName("PART_ScrollContentPresenter", viewer);

		return (viewer.ActualWidth, presenter.ActualWidth);
	}
#endif // !AVALONIAEDIT

	private static bool IsFadingChevronMargin(object margin) => margin.GetType().Name == "FadingChevronMargin";

#if AVALONIAEDIT
	private static bool IsShown(FoldingChevronMargin margin) => margin.IsVisible;
#else
	private static bool IsShown(FoldingChevronMargin margin) => margin.Visibility == Visibility.Visible;
#endif
}
