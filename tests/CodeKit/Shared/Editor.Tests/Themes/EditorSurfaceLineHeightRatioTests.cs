#if AVALONIAEDIT
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Themes;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Themes;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the line height ratio of the editor surface: the height of a line follows the ratio and the font family, and clearing it gives the engine's height back.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class EditorSurfaceLineHeightRatioTests
{
	private const double FontSize = 14.0;
	private const double Ratio = 1.8;

	private static (TextEditor Editor, HostWindow HostWindow) ShowEditor(Action<TextEditor>? configure = null)
	{
		return TestHost.ShowHostedEditor(
			"first\nsecond\nthird",

			editor =>
			{
				editor.FontSize = FontSize;
				editor.FontFamily = new FontFamily("Consolas");

				configure?.Invoke(editor);
			}
		);
	}

	private static double HeightOf(TextEditor editor, HostWindow hostWindow)
	{
		hostWindow.UpdateLayout();
		TestHost.PumpDispatcher(editor.Dispatcher, DispatcherPriority.Background);

		return editor.TextArea.TextView.DefaultLineHeight;
	}

	[TestMethod]
	public void SetLineHeightRatio_GivesALineTheRatioTimesTheFontSize()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();
		using HostWindow _ = hostWindow;

		double engine = HeightOf(editor, hostWindow);

		EditorSurface.SetLineHeightRatio(editor, Ratio);

		Assert.IsLessThan(Ratio * FontSize - 0.5, engine, "The test needs a font whose own line is shorter than the ratio asks.");
		Assert.AreEqual(Ratio * FontSize, HeightOf(editor, hostWindow), 0.05);
	}

	[TestMethod]
	public void SetLineHeightRatio_BeforeTheEditorIsShown_GivesTheLinesTheirHeightOnceItIs()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor(editor => EditorSurface.SetLineHeightRatio(editor, Ratio));
		using HostWindow _ = hostWindow;

		Assert.AreEqual(Ratio * FontSize, HeightOf(editor, hostWindow), 0.05);
	}

	[TestMethod]
	public void SetLineHeightRatioToZero_GivesTheHeightTheEngineDrewBack()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();
		using HostWindow _ = hostWindow;

		double engine = HeightOf(editor, hostWindow);

		EditorSurface.SetLineHeightRatio(editor, Ratio);
		HeightOf(editor, hostWindow);

		EditorSurface.SetLineHeightRatio(editor, 0.0);

		Assert.AreEqual(engine, HeightOf(editor, hostWindow), 0.01);
	}

	[TestMethod]
	public void SetLineHeightRatio_BelowTheHeightOfTheFont_KeepsTheHeightOfTheFont()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();
		using HostWindow _ = hostWindow;

		double engine = HeightOf(editor, hostWindow);

		EditorSurface.SetLineHeightRatio(editor, 0.5);

		Assert.AreEqual(engine, HeightOf(editor, hostWindow), 0.01);
	}

	[TestMethod]
	public void SetLineHeightRatio_ThenAnotherFontFamily_KeepsTheRatio()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor(editor => EditorSurface.SetLineHeightRatio(editor, Ratio));
		using HostWindow _ = hostWindow;

		HeightOf(editor, hostWindow);

		var family = new FontFamily("Courier New");
		editor.FontFamily = family;

		Assert.AreEqual(Ratio * FontSize, HeightOf(editor, hostWindow), 0.05);
		Assert.AreSame(family, editor.FontFamily);
	}

	[TestMethod]
	public void SetLineHeightRatio_ThenAnotherFontSize_KeepsTheRatio()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor(editor => EditorSurface.SetLineHeightRatio(editor, Ratio));
		using HostWindow _ = hostWindow;

		HeightOf(editor, hostWindow);

		editor.FontSize = 20.0;

		Assert.AreEqual(Ratio * 20.0, HeightOf(editor, hostWindow), 0.05);
	}

	[TestMethod]
	public void GetLineHeightRatio_WithoutASetting_IsZero()
	{
		TextEditor editor = TestHost.CreateEditor("a");
		Assert.AreEqual(0.0, EditorSurface.GetLineHeightRatio(editor));
	}

	[TestMethod]
	public void GetLineHeightRatio_AfterASetting_IsTheSetting()
	{
		TextEditor editor = TestHost.CreateEditor("a");

		EditorSurface.SetLineHeightRatio(editor, 1.35);

		Assert.AreEqual(1.35, EditorSurface.GetLineHeightRatio(editor));
	}

	[TestMethod]
	public void SetLineHeightRatio_WithANegativeOrNonFiniteNumber_Throws()
	{
		TextEditor editor = TestHost.CreateEditor("a");

		Assert.ThrowsExactly<ArgumentException>(() => EditorSurface.SetLineHeightRatio(editor, -1.0));
		Assert.ThrowsExactly<ArgumentException>(() => EditorSurface.SetLineHeightRatio(editor, double.NaN));
		Assert.ThrowsExactly<ArgumentException>(() => EditorSurface.SetLineHeightRatio(editor, double.PositiveInfinity));
	}

	[TestMethod]
	public void LineHeightRatio_WithANullEditor_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorSurface.SetLineHeightRatio(null!, 1.0));
		Assert.ThrowsExactly<ArgumentNullException>(() => EditorSurface.GetLineHeightRatio(null!));
	}

#if !AVALONIAEDIT
	// The extra height lands half above the text and half below, so the text keeps the middle of its line.
	[TestMethod]
	public void SetLineHeightRatio_CentersTheTextInItsLine()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();
		using HostWindow _ = hostWindow;

		double height = HeightOf(editor, hostWindow);
		double baseline = editor.TextArea.TextView.DefaultBaseline;

		EditorSurface.SetLineHeightRatio(editor, Ratio);

		double added = HeightOf(editor, hostWindow) - height;

		Assert.AreEqual(baseline + (added / 2.0), editor.TextArea.TextView.DefaultBaseline, 0.05);
	}

	// The family the host sets is the family the host reads back, and the line number margin, which reads the family of the text area, shares the height.
	[TestMethod]
	public void SetLineHeightRatio_LeavesTheFontFamilyOfTheEditorAlone()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();
		using HostWindow _ = hostWindow;

		FontFamily family = editor.FontFamily;

		EditorSurface.SetLineHeightRatio(editor, Ratio);
		HeightOf(editor, hostWindow);

		Assert.AreSame(family, editor.FontFamily);
		Assert.AreEqual("Consolas", editor.FontFamily.Source);
	}

	[TestMethod]
	public void SetLineHeightRatio_WithACompositeFamilyOfTheHost_KeepsTheHeightThatFamilyGives()
	{
		var composite = new FontFamily { LineSpacing = 1.1 };
		composite.FamilyMaps.Add(new FontFamilyMap { Target = "Consolas" });

		(TextEditor editor, HostWindow hostWindow) = ShowEditor(editor => editor.FontFamily = composite);
		using HostWindow _ = hostWindow;

		double engine = HeightOf(editor, hostWindow);

		EditorSurface.SetLineHeightRatio(editor, Ratio);

		Assert.AreEqual(engine, HeightOf(editor, hostWindow), 0.01);
	}
#endif // !AVALONIAEDIT
}
