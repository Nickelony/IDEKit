using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers where the drawn surfaces of the language features get their colors: the keys of the text
/// view they draw on, the Dark variant, a key overridden in the resources of the window, and the style or brush
/// that a host assigns.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DrawnSurfaceKeyTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void SwitchToDark(HostWindow hostWindow)
	{
#if AVALONIA
		hostWindow.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		hostWindow.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
#endif
	}

	[TestMethod]
	public void DocumentHighlightRenderer_FollowsTheKeysOfItsKinds_AndAssignedBrushesOutrankThem()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var renderer = new DocumentHighlightRenderer(editor.TextArea.TextView);

		Assert.AreEqual(Color.FromArgb(a: 0x38, r: 0x80, g: 0x80, b: 0x80), ColorOf(renderer.TextBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x48, r: 0x58, g: 0xAA, b: 0xFF), ColorOf(renderer.ReadBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x58, r: 0xE2, g: 0xA5, b: 0x2C), ColorOf(renderer.WriteBrush));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromArgb(a: 0x58, r: 0x37, g: 0x94, b: 0xFF), ColorOf(renderer.ReadBrush));
		Assert.AreEqual(Color.FromArgb(a: 0x70, r: 0xCC, g: 0xA7, b: 0x00), ColorOf(renderer.WriteBrush));

		Brush themed = renderer.ReadBrush;
		Brush assigned = new SolidColorBrush(Colors.Red);

		renderer.ReadBrush = assigned;

		Assert.AreSame(assigned, renderer.ReadBrush);

		renderer.ReadBrush = null;

		Assert.AreSame(themed, renderer.ReadBrush);
	}

	[TestMethod]
	public void InlayHintGenerator_DrawsItalicTextInTheKeyColor_UntilAStyleIsAssigned()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var generator = new InlayHintGenerator(editor.TextArea.TextView);

		Assert.IsNull(generator.Style);
		Assert.IsTrue(generator.EffectiveStyle.IsItalic);
		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(generator.EffectiveStyle.Foreground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x96, 0x96, 0x96), ColorOf(generator.EffectiveStyle.Foreground));

		var assigned = new TextRunStyle(Foreground: new SolidColorBrush(Colors.Red), IsBold: false, IsItalic: false, TextDecorations: null);

		generator.Style = assigned;

		Assert.AreEqual(assigned, generator.EffectiveStyle);

		generator.Style = null;

		Assert.AreEqual(Color.FromRgb(0x96, 0x96, 0x96), ColorOf(generator.EffectiveStyle.Foreground));
	}

	[TestMethod]
	public void InlayHintGenerator_WithAKeyOverriddenOnTheWindow_TakesTheOverride()
	{
		Brush overridden = new SolidColorBrush(Color.FromRgb(1, 2, 3));
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");

		using HostWindow _ = hostWindow;

		hostWindow.Resources[LanguageFeaturesResourceKeys.InlayHintGeneratorForeground] = overridden;

		Assert.AreSame(overridden, new InlayHintGenerator(editor.TextArea.TextView).EffectiveStyle.Foreground);
	}

	[TestMethod]
	public void InlineValueGenerator_DrawsItalicTextInTheKeyColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var generator = new InlineValueGenerator(editor.TextArea.TextView);

		Assert.IsTrue(generator.EffectiveStyle.IsItalic);
		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(generator.EffectiveStyle.Foreground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x96, 0x96, 0x96), ColorOf(generator.EffectiveStyle.Foreground));
	}

	[TestMethod]
	public void InlineCompletionGenerator_DrawsUprightTextInTheKeyColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var generator = new InlineCompletionGenerator(editor.TextArea.TextView);

		Assert.IsFalse(generator.EffectiveStyle.IsItalic);
		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(generator.EffectiveStyle.Foreground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x8C, 0x8C, 0x8C), ColorOf(generator.EffectiveStyle.Foreground));
	}

	[TestMethod]
	public void CodeLensGenerator_DrawsTheRowInTheKeyColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var generator = new CodeLensGenerator(editor.TextArea.TextView);

		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(generator.EffectiveStyle.Foreground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x91, 0x91, 0x91), ColorOf(generator.EffectiveStyle.Foreground));
	}

	[TestMethod]
	public void DocumentLinkColorizer_UnderlinesInTheKeyColor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("one\n");
		using HostWindow _ = hostWindow;

		var colorizer = new DocumentLinkColorizer(editor.TextArea.TextView);

		Assert.IsNotNull(colorizer.EffectiveStyle.TextDecorations);
		Assert.AreEqual(Color.FromRgb(0x00, 0x66, 0xCC), ColorOf(colorizer.EffectiveStyle.Foreground));

		SwitchToDark(hostWindow);

		Assert.AreEqual(Color.FromRgb(0x4D, 0xA3, 0xFF), ColorOf(colorizer.EffectiveStyle.Foreground));
	}

	[TestMethod]
	public void DocumentColorGenerator_GivesTheSwatchTheBorderOfItsKey()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("local c = \"#ff8000\"\n");
		using HostWindow _ = hostWindow;

		var generator = new DocumentColorGenerator(editor.TextArea.TextView);

		editor.TextArea.TextView.ElementGenerators.Add(generator);
		generator.SetColors([new DocumentColor(new TextRange(11, 7), RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)))]);

		Assert.AreEqual(Color.FromRgb(0x80, 0x80, 0x80), ColorOf(SwatchBorderOf(editor)));

		SwitchToDark(hostWindow);
		editor.TextArea.TextView.InvalidateVisual();

		Assert.AreEqual(Color.FromRgb(0xA0, 0xA0, 0xA0), ColorOf(SwatchBorderOf(editor)));
	}

	[TestMethod]
	public void CodeActionMargin_ColorsTheBulbAmber_InTheLightVariantAndTheDarkVariant()
	{
		using var host = new CodeActionPresenterTestHost();

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionMargin margin = presenter.Margin;

		host.Editor.TextArea.LeftMargins.Add(margin);

		// A deeper amber on the light surface, where the yellow of the dark variant would fade into the background.
		Assert.AreEqual(Color.FromRgb(0xD4, 0x9A, 0x00), ColorOf(margin.IconBrush));

		SwitchToDark(host.HostWindow);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xCC, 0x00), ColorOf(margin.IconBrush));
	}
	[TestMethod]
	public void CodeActionMargin_TakesTheKeyOfItsOwn_AndAnAssignedBrushOutranksIt()
	{
		using var host = new CodeActionPresenterTestHost();

		host.HostWindow.Resources[LanguageFeaturesResourceKeys.CodeActionMarginIconBrush] = new SolidColorBrush(Color.FromRgb(1, 2, 3));

		using CodeActionController controller = host.CreateController();
		using CodeActionPresenter presenter = host.CreatePresenter(controller);

		CodeActionMargin margin = presenter.Margin;

		host.Editor.TextArea.LeftMargins.Add(margin);

		Assert.AreEqual(Color.FromRgb(1, 2, 3), ColorOf(margin.IconBrush));

		Brush assigned = new SolidColorBrush(Colors.Red);

		margin.IconBrush = assigned;

		Assert.AreSame(assigned, margin.IconBrush);

		margin.IconBrush = null;

		Assert.AreEqual(Color.FromRgb(1, 2, 3), ColorOf(margin.IconBrush));
	}

	// The swatch is the one inline object of the first visual line, and its border is the brush it was built with.
	private static Brush? SwatchBorderOf(TextEditor editor)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		VisualLine line = editor.TextArea.TextView.GetVisualLine(1) ?? throw new InvalidOperationException("The visual line is not available.");
		InlineObjectElement swatch = line.Elements.OfType<InlineObjectElement>().Single();

		return ((Border)swatch.Element).BorderBrush;
	}
}
