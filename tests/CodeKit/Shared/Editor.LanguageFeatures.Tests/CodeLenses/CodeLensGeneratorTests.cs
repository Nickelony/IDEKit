using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;
using Canvas = Avalonia.Controls.Canvas;
using StackPanel = Avalonia.Controls.StackPanel;
using TextBlock = Avalonia.Controls.TextBlock;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using System.Windows.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;
using Canvas = System.Windows.Controls.Canvas;
using LogicalDirection = System.Windows.Documents.LogicalDirection;
using StackPanel = System.Windows.Controls.StackPanel;
using TextBlock = System.Windows.Controls.TextBlock;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the generator draws a row of lenses above a line of a laid-out text view, and that the controller
/// wires it to a text area.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CodeLensGeneratorTests
{
	// The floor of the row, as a multiple of the lens font size.
	private const double MinimumRowToFontSizeRatio = 1.3;

	private const string Source = "local function a() end\nlocal function b() end\nprint(a, b)";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("lens-test.lua");

	private static CodeLens Lens(int offset, string? title = "2 references") => new(new TextRange(offset, 0), title);

	private static (TextEditor Editor, CodeLensGenerator Generator, HostWindow Window) CreateHosted(
		Action<TextEditor>? configureEditor = null,
		double? fontScale = null,
		string? fontFamilySource = null
	)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source, configureEditor);
		var generator = new CodeLensGenerator(editor.TextArea.TextView);

		if (fontScale is { } scale)
			generator.FontScale = scale;

		generator.FontFamilySource = fontFamilySource;

		editor.TextArea.TextView.ElementGenerators.Add(generator);

		return (editor, generator, window);
	}

	private static VisualLine VisualLineOf(TextEditor editor, int lineNumber)
	{
		editor.TextArea.TextView.EnsureVisualLines();
		return editor.TextArea.TextView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException("The visual line is not available.");
	}

	[TestMethod]
	public void SetLenses_AddsARowAboveTheLineWithoutChangingTheText()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			double plain = VisualLineOf(editor, 2).Height;

			generator.SetLenses([Lens(Source.IndexOf("local function b", StringComparison.Ordinal))]);

			Assert.AreEqual(Source, editor.Text, "A lens never enters the document.");
			Assert.AreEqual(plain, VisualLineOf(editor, 1).Height, "A line without a lens keeps its height.");
			Assert.IsGreaterThan(plain * 1.8, VisualLineOf(editor, 2).Height, "The line of the lens grows by a row.");
			Assert.AreEqual(plain, VisualLineOf(editor, 3).Height);
		}
	}

	[TestMethod]
	public void ALensLine_AtAScaleOfOne_IsExactlyOneRowTallerThanAPlainLine_AndItsTextStartsOneRowDown() =>
		AssertTheRowAddsTheRowOfTheRule(configureEditor: null);

#if AVALONIA
	[TestMethod]
	public void ALensLine_OfAFontWithALineGap_AtAScaleOfOne_IsExactlyOneRowTallerThanAPlainLine()
	{
		// Avalonia adds the line gap of the font to a line that holds an inline object, so only a font that has one shows whether the row accounts for it.
		var font = new FontFamily("Consolas");
		var glyphs = new Typeface(font).GlyphTypeface;

		if (glyphs.Metrics.LineGap <= 0)
			Assert.Inconclusive("The system has no Consolas, which is the font with a line gap this test uses.");

		AssertTheRowAddsTheRowOfTheRule(created =>
		{
			created.FontFamily = font;
			created.FontSize = 14.0;
		});
	}
#endif // AVALONIA

	// The row at a scale of one is the taller of one editor line and the floor of 1.3 times the font size, so the line of the lens grows by that much.
	private static void AssertTheRowAddsTheRowOfTheRule(Action<TextEditor>? configureEditor)
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(configureEditor, fontScale: 1.0);

		using (window)
		{
			double plain = VisualLineOf(editor, 1).Height;

			generator.SetLenses([Lens(Source.IndexOf("local function b", StringComparison.Ordinal))]);

			VisualLine line = VisualLineOf(editor, 2);

			double textTop = line.GetTextLineVisualYPosition(line.TextLines[0], VisualYPosition.TextTop) - line.VisualTop;
			double band = Math.Max(plain, editor.FontSize * MinimumRowToFontSizeRatio);

			Assert.AreEqual(
				expected: plain + band,
				actual: line.Height,
				delta: 0.5,
				message: "The row adds its own height to the line, whatever gap the engine puts around a line."
			);

			Assert.AreEqual(expected: band, actual: textTop, delta: 0.5, message: "The text starts where the row ends.");
		}
	}

	[TestMethod]
	public void TheRow_AtTheDefaultScale_IsSmallerThanALine_AndItsTitleIsCenteredInIt()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			Assert.AreEqual(0.9, generator.FontScale);

			RowMeasurement row = MeasureTheRow(editor, generator);

			Assert.AreEqual(
				expected: editor.FontSize * 0.9,
				actual: row.Title.FontSize,
				delta: 0.01,
				message: "The title is drawn at 90 percent of the editor font."
			);

			Assert.AreEqual(
				expected: ExpectedBandHeight(row, editor, scale: 0.9),
				actual: row.BandHeight,
				delta: 0.5,
				message: "The row is as tall as the scaled title, the scaled line, or the floor needs."
			);

			Assert.IsLessThan(row.PlainHeight - 0.5, row.BandHeight, "The row is shorter than a line of the editor.");

			Assert.AreEqual(
				expected: row.BandHeight + row.PlainHeight,
				actual: row.LineHeight,
				delta: 0.5,
				message: "The text keeps its own line below the row."
			);

			Assert.AreEqual(
				expected: row.BandHeight / 2.0,
				actual: row.TitleCenter,
				delta: 0.5,
				message: "The title sits on the vertical middle of its row."
			);
		}
	}

	[TestMethod]
	public void TheRow_AtAScaleOfOne_IsTheTallerOfOneEditorLineAndTheFloor_AndItsTitleIsCenteredInIt()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(fontScale: 1.0);

		using (window)
		{
			RowMeasurement row = MeasureTheRow(editor, generator);

			Assert.AreEqual(expected: editor.FontSize, actual: row.Title.FontSize, delta: 0.01);

			Assert.AreEqual(
				expected: Math.Max(row.PlainHeight, editor.FontSize * MinimumRowToFontSizeRatio),
				actual: row.BandHeight,
				delta: 0.5,
				message: "The row is one editor line tall, or the floor when that is taller."
			);

			Assert.AreEqual(
				expected: row.BandHeight / 2.0,
				actual: row.TitleCenter,
				delta: 0.5,
				message: "The title sits on the vertical middle of its row, whatever height the engine measures its text at."
			);
		}
	}

	[TestMethod]
	public void TheRow_OfACustomFontFamily_DrawsTheTitleInThatFamily_AndCentersIt()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(fontFamilySource: "Consolas");

		using (window)
		{
			RowMeasurement row = MeasureTheRow(editor, generator);

#if AVALONIA
			Assert.AreEqual("Consolas", row.Title.FontFamily.Name);
#else
			Assert.AreEqual("Consolas", row.Title.FontFamily.Source);
#endif
			Assert.AreEqual(expected: ExpectedBandHeight(row, editor, scale: 0.9), actual: row.BandHeight, delta: 0.5);
			Assert.AreEqual(expected: row.BandHeight / 2.0, actual: row.TitleCenter, delta: 0.5);
		}
	}

	[TestMethod]
	[DataRow(0.9)]
	[DataRow(1.0)]
	public void TheRow_OfAnEditorWhoseLineSpacingIsBelowTheFloor_IsTheFloorTall_AndItsTitleIsCenteredInIt(double scale)
	{
		var font = new FontFamily("Lucida Console");

		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(
			created =>
			{
				created.FontFamily = font;
				created.FontSize = 14.0;
			},

			fontScale: scale
		);

		using (window)
		{
			RowMeasurement row = MeasureTheRow(editor, generator);

			if (row.PlainHeight >= editor.FontSize * MinimumRowToFontSizeRatio)
				Assert.Inconclusive("The system has no Lucida Console, or its line spacing is not below 1.3, which is the editor this test needs.");

			double floor = editor.FontSize * scale * MinimumRowToFontSizeRatio;

			Assert.AreEqual(
				expected: floor,
				actual: row.BandHeight,
				delta: 0.5,
				message: "The floor decides the row, because the scaled line is shorter than it."
			);

			Assert.IsGreaterThan(
				(row.PlainHeight * scale) + 0.5,
				row.BandHeight,
				"The row is taller than the editor's line spacing alone would make it."
			);

			Assert.AreEqual(
				expected: row.BandHeight + row.PlainHeight,
				actual: row.LineHeight,
				delta: 0.5,
				message: "The text keeps its own line below the row."
			);

			Assert.AreEqual(
				expected: row.BandHeight / 2.0,
				actual: row.TitleCenter,
				delta: 0.5,
				message: "The title sits on the vertical middle of its row."
			);
		}
	}

	private static double ExpectedBandHeight(RowMeasurement row, TextEditor editor, double scale) =>
		Math.Max(row.TitleHeight, Math.Max(row.PlainHeight * scale, editor.FontSize * scale * MinimumRowToFontSizeRatio));

	[TestMethod]
	public void TheRow_GrowsAndShrinksWithTheScale_AndKeepsItsTitleCentered()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(fontScale: 0.5);

		using (window)
		{
			RowMeasurement small = MeasureTheRow(editor, generator);

			generator.FontScale = 2.0;

			RowMeasurement large = MeasureTheRow(editor, generator);

			Assert.IsGreaterThan(small.BandHeight + 1.0, large.BandHeight, "A larger scale makes a taller row.");
			Assert.AreEqual(expected: large.BandHeight / 2.0, actual: large.TitleCenter, delta: 0.5);
			Assert.AreEqual(expected: small.BandHeight / 2.0, actual: small.TitleCenter, delta: 0.5);
		}
	}

	private static RowMeasurement MeasureTheRow(TextEditor editor, CodeLensGenerator generator)
	{
		double plain = VisualLineOf(editor, 1).Height;

		generator.SetLenses([Lens(Source.IndexOf("local function b", StringComparison.Ordinal))]);

		VisualLine line = VisualLineOf(editor, 2);
		var textLine = line.TextLines[0];

		double textTop = line.GetTextLineVisualYPosition(textLine, VisualYPosition.TextTop) - line.VisualTop;
		double baseline = line.GetTextLineVisualYPosition(textLine, VisualYPosition.Baseline) - line.VisualTop;

		var row = (Canvas)line.Elements.OfType<InlineObjectElement>().Single().Element;
		StackPanel panel = row.Children.OfType<StackPanel>().Single();
		var title = (TextBlock)panel.Children[0];

		// The row stands on the baseline of its line with its own baseline offset, so its top is that many pixels above the baseline.
		double rowTop = baseline - TextBlock.GetBaselineOffset(row);
		double titleTop = rowTop + Canvas.GetTop(panel);

		return new RowMeasurement(
			title,
			TitleHeight: panel.DesiredSize.Height,
			TitleCenter: titleTop + (panel.DesiredSize.Height / 2.0),
			BandHeight: textTop,
			LineHeight: line.Height,
			PlainHeight: plain
		);
	}

	private sealed record RowMeasurement(
		TextBlock Title,
		double TitleHeight,
		double TitleCenter,
		double BandHeight,
		double LineHeight,
		double PlainHeight
	);

	[TestMethod]
	public void CodeLensPresentationOptions_DefaultToANinetyPercentScaleAndTheFontOfTheEditor()
	{
		Assert.AreEqual(0.9, CodeLensPresentationOptions.Default.FontScale);
		Assert.IsNull(CodeLensPresentationOptions.Default.FontFamily);
		Assert.AreEqual(1.0, (CodeLensPresentationOptions.Default with { FontScale = 1.0 }).FontScale);
		Assert.AreEqual(2.0, (CodeLensPresentationOptions.Default with { FontScale = 2.0 }).FontScale);
	}

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-0.5)]
	[DataRow(2.01)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void CodeLensPresentationOptions_RejectAFontScaleOutOfRange(double scale) =>
		Assert.Throws<ArgumentOutOfRangeException>(() => _ = new CodeLensPresentationOptions { FontScale = scale });

	[TestMethod]
	public void Create_PassesTheFontScaleAndFamilyOfThePresentationOptionsToTheGenerator()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			using CodeLensController controller = CodeLensControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider: new ScriptedProvider(),
				tryRunAsync: (_, _) => Task.FromResult(true),
				presentation: new CodeLensPresentationOptions { FontScale = 0.75, FontFamily = "Consolas" },

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = TimeSpan.Zero,
				}
			);

			CodeLensGenerator generator = editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>().Single();

			Assert.AreEqual(0.75, generator.FontScale);
			Assert.AreEqual("Consolas", generator.FontFamilySource);
		}
	}

	[TestMethod]
	[DataRow("    ", 4)]
	[DataRow("\t", 4)]
	[DataRow("\t", 2)]
	[DataRow("  \t ", 8)]
	public void TheRow_OfAnIndentedLine_StartsAboveItsFirstCharacter(string indentation, int tabSize)
	{
		string text = $"first\n{indentation}local function b() end\n";

		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text, created => created.Options.IndentationSize = tabSize);

		using (window)
		{
			var generator = new CodeLensGenerator(editor.TextArea.TextView);

			editor.TextArea.TextView.ElementGenerators.Add(generator);

			VisualLine plain = VisualLineOf(editor, 2);
			double indent = plain.GetTextLineVisualXPosition(plain.TextLines[0], plain.GetVisualColumn(indentation.Length));

			Assert.IsGreaterThan(0.0, indent);

			generator.SetLenses([Lens(text.IndexOf("local", StringComparison.Ordinal))]);

			VisualLine line = VisualLineOf(editor, 2);
			VisualLineElement row = line.Elements.First(element => element.DocumentLength == 0);

			Assert.AreEqual(
				expected: indent,
				actual: line.GetTextLineVisualXPosition(line.TextLines[0], row.VisualColumn),
				delta: 0.5,
				message: "The row starts above the first character, not at the margin."
			);
		}
	}

	[TestMethod]
	public void SetLenses_LensesOfOneLineShareOneRow_AndALensWithoutTextDrawsNothing()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			double plain = VisualLineOf(editor, 1).Height;

			generator.SetLenses([Lens(0), Lens(6, "Run"), Lens(Source.IndexOf("print", StringComparison.Ordinal), title: null)]);

			Assert.HasCount(3, generator.Lenses);
			Assert.IsGreaterThan(plain * 1.8, VisualLineOf(editor, 1).Height);
			Assert.IsLessThan(plain * 2.2, VisualLineOf(editor, 1).Height, "Two lenses share one row.");
			Assert.AreEqual(plain, VisualLineOf(editor, 3).Height, "A lens that has no text yet adds no row.");
		}
	}

	[TestMethod]
	public void TheSelection_OfALensLine_StopsAtTheTextRow()
	{
		var selected = Colors.Magenta;

		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted(created =>
		{
			created.Background = new SolidColorBrush(Colors.White);
			created.TextArea.SelectionBrush = new SolidColorBrush(selected);
			created.TextArea.SelectionBorder = null;
			created.TextArea.SelectionCornerRadius = 0.0;
		});

		using (window)
		{
			double plain = VisualLineOf(editor, 1).Height;
			int second = Source.IndexOf("local function b", StringComparison.Ordinal);

			generator.SetLenses([Lens(second)]);
			editor.Select(second, "local function b() end".Length);

			var bitmap = TestBitmapRendering.PumpAndRender(editor);

			Assert.IsTrue(
				TestBitmapRendering.TryGetColorRowBounds(
					bitmap,
					stripWidth: int.MaxValue,
					target: selected,
					minRow: out int top,
					maxRow: out int bottom
				),

				"The selection draws."
			);

			// The line is two rows tall, and the highlight is the row of the text only.
			Assert.AreEqual(expected: plain, actual: bottom - top + 1, delta: 3.0, message: "The selection leaves the row of the lens uncolored.");
		}
	}

	[TestMethod]
	public void TheCaret_AtTheStartOfALensLine_CrossesTheRowAndTheFirstCharacterInOneStep()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetLenses([Lens(0)]);

			VisualLine line = VisualLineOf(editor, 1);
			VisualLineElement row = line.Elements.First(element => element.DocumentLength == 0);

			Assert.AreEqual(0, row.VisualColumn);

			Assert.AreEqual(
				2,

				line.GetNextCaretPosition(
					visualColumn: 0,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			// The start of the line stays a caret stop of its own, so the caret leaves a line start in one extra step.
			Assert.AreEqual(
				0,

				line.GetNextCaretPosition(
					visualColumn: 1,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);
		}
	}

	[TestMethod]
	public void AnEdit_MovesTheAnchoredLensWithTheText()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			double plain = VisualLineOf(editor, 1).Height;
			int second = Source.IndexOf("local function b", StringComparison.Ordinal);

			generator.SetLenses([Lens(second)]);

			// A line inserted above pushes the lens line from the second to the third.
			editor.Document.Insert(0, "-- note\n");

			Assert.AreEqual(plain, VisualLineOf(editor, 2).Height);
			Assert.IsGreaterThan(plain * 1.8, VisualLineOf(editor, 3).Height);
		}
	}

	[TestMethod]
	public void Create_AsksForTheLenses_DrawsThem_AndResolvesTheOnesListedWithoutText()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Source);

		using (window)
		{
			var unresolved = new CodeLens(new TextRange(0, 0));
			var provider = new ScriptedProvider { Answer = [unresolved] };

			IReadOnlyList<CodeLens> shown = [];

			var style = new TextRunStyle(Foreground: null, IsBold: true, IsItalic: false, TextDecorations: null);

			using CodeLensController controller = CodeLensControllerFactory.Create(
				textArea: editor.TextArea,
				DocumentUri,
				provider,
				tryRunAsync: (_, _) => Task.FromResult(true),
				presentation: new CodeLensPresentationOptions { Style = style, LensesShown = lenses => shown = lenses },

				options: CodeLensControllerOptions.Default with
				{
					DebounceDelay = TimeSpan.Zero,
				}
			);

			DispatcherTestHelpers.PumpUntil(() => shown.Count == 1 && shown[0].Title == "1 reference");

			CodeLensGenerator generator = editor.TextArea.TextView.ElementGenerators.OfType<CodeLensGenerator>().Single();

			Assert.AreEqual(new TextRange(0, 0), shown[0].Range);
			Assert.AreEqual(style, generator.Style);

			Assert.AreSequenceEqual([.. shown], [.. generator.Lenses]);

			Assert.AreEqual(Source, provider.Requests[0].DocumentText);
			Assert.Contains(generator, editor.TextArea.TextView.ElementGenerators);

			controller.Dispose();

			Assert.DoesNotContain(generator, editor.TextArea.TextView.ElementGenerators);
		}
	}

#if !AVALONIA
	[TestMethod]
	public void APressOnALensWithACommand_RaisesLensActivated_AndOneOnALensWithoutACommandDoesNot()
	{
		(TextEditor editor, CodeLensGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			var withCommand = new CodeLens(new TextRange(0, 0), "Run", new CodeActionCommand("Run", "run"));
			var withoutCommand = new CodeLens(new TextRange(0, 0), "Info");
			var activated = new List<CodeLens>();

			generator.LensActivated += (_, e) => activated.Add(e.Lens);
			generator.SetLenses([withCommand, withoutCommand]);

			var row = (System.Windows.Controls.Canvas)VisualLineOf(editor, 1).Elements.OfType<InlineObjectElement>().Single().Element;

			var blocks = row
				.Children.OfType<System.Windows.Controls.StackPanel>()
				.Single()
				.Children.Cast<System.Windows.Controls.TextBlock>()
				.ToList();

			foreach (System.Windows.Controls.TextBlock block in blocks)
			{
				block.RaiseEvent(
					new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
					{
						RoutedEvent = System.Windows.UIElement.MouseLeftButtonDownEvent,
					}
				);
			}

			Assert.AreEqual("Run", blocks[0].Text);
			Assert.AreSame(withCommand, Assert.ContainsSingle(activated));
		}
	}
#endif // !AVALONIA

	[TestMethod]
	public void LensActivatedEventArgs_CarryTheLens()
	{
		CodeLens lens = Lens(0);
		Assert.AreSame(lens, new LensActivatedEventArgs(lens).Lens);
	}

	private sealed class ScriptedProvider : ICodeLensProvider, ICodeLensResolver
	{
		internal List<CodeLensRequest> Requests { get; } = [];

		internal IReadOnlyList<CodeLens>? Answer { get; set; } = [];

		public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}

		public Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default) =>
			Task.FromResult(new CodeLens(lens.Range, "1 reference", new CodeActionCommand("1 reference", "show.references")));
	}
}
