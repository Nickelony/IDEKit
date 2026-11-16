using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the generator draws a swatch in front of each color of a laid-out text view, and that the caret
/// crosses it.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DocumentColorGeneratorTests
{
	// The color `#ff8000` stands at offsets 11 to 18 of the first line, so the visual line reads `local c = "` + swatch + `#ff8000"`.
	private const string Source = "local c = \"#ff8000\"\nlocal d = 1";

	private static readonly DocumentColor s_orange = new(new TextRange(11, 7), RgbColor.FromArgb(ArgbColor.FromRgb(255, 128, 0)));

	private static (TextEditor Editor, DocumentColorGenerator Generator, HostWindow Window) CreateHosted(string text = Source)
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(text);
		var generator = new DocumentColorGenerator(editor.TextArea.TextView);

		editor.TextArea.TextView.ElementGenerators.Add(generator);

		return (editor, generator, window);
	}

	private static VisualLine VisualLineOf(TextEditor editor, int lineNumber)
	{
		editor.TextArea.TextView.EnsureVisualLines();
		return editor.TextArea.TextView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException("The visual line is not available.");
	}

	private static InlineObjectElement SwatchOf(VisualLine line) => line.Elements.OfType<InlineObjectElement>().Single();

	[TestMethod]
	public void SetColors_DrawsASwatchInFrontOfTheColorWithoutChangingTheText()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			int plainLength = VisualLineOf(editor, 1).VisualLength;
			int secondLength = VisualLineOf(editor, 2).VisualLength;

			generator.SetColors([s_orange]);

			VisualLine line = VisualLineOf(editor, 1);

			Assert.AreEqual(Source, editor.Text, "A swatch never enters the document.");
			Assert.AreEqual(plainLength + 1, line.VisualLength, "The swatch takes one visual column of its own.");
			Assert.AreEqual(0, SwatchOf(line).DocumentLength);
			Assert.AreEqual(11, SwatchOf(line).RelativeTextOffset);
			Assert.AreEqual(secondLength, VisualLineOf(editor, 2).VisualLength, "A line without a color is not changed.");
		}
	}

	[TestMethod]
	public void SetColors_ReplacesTheColors_AndAnEmptyListDrawsNothing()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetColors([s_orange]);
			Assert.AreEqual(s_orange, Assert.ContainsSingle(generator.Colors));

			generator.SetColors([]);

			Assert.IsEmpty(generator.Colors);
			Assert.IsEmpty(VisualLineOf(editor, 1).Elements.OfType<InlineObjectElement>());
		}
	}

	[TestMethod]
	public void SetColors_LeavesOutAColorBeyondTheText_ButKeepsItInTheList()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			var beyond = new DocumentColor(new TextRange(Source.Length + 5, 3), RgbColor.FromArgb(ArgbColor.FromRgb(0, 0, 0)));

			generator.SetColors([beyond]);

			Assert.AreEqual(beyond, Assert.ContainsSingle(generator.Colors));
			Assert.IsEmpty(VisualLineOf(editor, 1).Elements.OfType<InlineObjectElement>());
		}
	}

	[TestMethod]
	public void TheCaret_CrossesASwatchAndTheNextCharacterInOneStep_InBothDirections()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetColors([s_orange]);

			VisualLine line = VisualLineOf(editor, 1);

			int beforeSwatch = SwatchOf(line).VisualColumn;
			int afterSwatch = beforeSwatch + 1;

			Assert.AreEqual(
				afterSwatch + 1,

				line.GetNextCaretPosition(
					visualColumn: beforeSwatch,
					direction: LogicalDirection.Forward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			Assert.AreEqual(
				beforeSwatch - 1,

				line.GetNextCaretPosition(
					visualColumn: afterSwatch,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);

			Assert.AreEqual(
				afterSwatch,

				line.GetNextCaretPosition(
					visualColumn: afterSwatch + 1,
					direction: LogicalDirection.Backward,
					mode: CaretPositioningMode.Normal,
					allowVirtualSpace: false
				)
			);
		}
	}

	[TestMethod]
	public void AnEdit_MovesTheAnchoredSwatchWithTheText()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetColors([s_orange]);
			editor.Document.Insert(0, "xx");

			Assert.AreEqual(13, SwatchOf(VisualLineOf(editor, 1)).RelativeTextOffset);
		}
	}

#if !AVALONIA
	[TestMethod]
	public void AClickOnASwatch_RaisesColorActivated_WhenTheButtonIsReleased_AndAReleaseAloneDoesNot()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			var activated = new List<DocumentColor>();

			generator.ColorActivated += (_, e) => activated.Add(e.Color);
			generator.SetColors([s_orange]);

			var swatch = (System.Windows.Controls.Border)SwatchOf(VisualLineOf(editor, 1)).Element;

			void Raise(System.Windows.RoutedEvent routedEvent)
			{
				swatch.RaiseEvent(
					new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
					{
						RoutedEvent = routedEvent,
					}
				);
			}

			Raise(System.Windows.UIElement.MouseLeftButtonUpEvent);
			Assert.IsEmpty(activated, "A release with no press on the swatch is no click.");

			Raise(System.Windows.UIElement.MouseLeftButtonDownEvent);
			Assert.IsEmpty(activated, "The press alone raises nothing.");

			Raise(System.Windows.UIElement.MouseLeftButtonUpEvent);
			Assert.AreEqual(s_orange, Assert.ContainsSingle(activated));

			Raise(System.Windows.UIElement.MouseLeftButtonUpEvent);
			Assert.HasCount(1, activated);
		}
	}

	[TestMethod]
	public void TheSwatch_IsFilledWithTheColor()
	{
		(TextEditor editor, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
		{
			generator.SetColors([s_orange]);

			var swatch = (System.Windows.Controls.Border)SwatchOf(VisualLineOf(editor, 1)).Element;
			var brush = (System.Windows.Media.SolidColorBrush)swatch.Background;

			Assert.AreEqual(System.Windows.Media.Color.FromArgb(a: 255, r: 255, g: 128, b: 0), brush.Color);
		}
	}
#endif // !AVALONIA

	[TestMethod]
	public void ColorActivatedEventArgs_CarryTheColor() => Assert.AreEqual(s_orange, new ColorActivatedEventArgs(s_orange).Color);

	[TestMethod]
	public void SetColors_WithANullList_Throws()
	{
		(TextEditor _, DocumentColorGenerator generator, HostWindow window) = CreateHosted();

		using (window)
			Assert.ThrowsExactly<ArgumentNullException>(() => generator.SetColors(null!));
	}

	[TestMethod]
	public void Constructor_RejectsAMissingTextView() => Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentColorGenerator(null!));
}
