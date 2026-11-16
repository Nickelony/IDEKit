using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#if AVALONIA
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diagnostics;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DiagnosticTagColorizerTests
{
	private const string Text = "using System;\nusing System.Linq;\nObsolete.Call();\n";

	private static readonly TextRange s_firstUsing = new(0, 13);
	private static readonly TextRange s_obsoleteCall = new(Text.IndexOf("Obsolete.Call", StringComparison.Ordinal), "Obsolete.Call".Length);

	private static (TextEditor Editor, DiagnosticTagColorizer Colorizer, HostWindow Window) CreateHosted()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor(Text);
		var colorizer = new DiagnosticTagColorizer(editor.TextArea.TextView);

		editor.TextArea.TextView.LineTransformers.Add(colorizer);

		return (editor, colorizer, window);
	}

	private static DiagnosticSegment Segment(TextRange range, DiagnosticTags tags) => new(range, DiagnosticSeverity.Hint, tags);

	private static VisualLineElementTextRunProperties GetPropertiesAt(TextEditor editor, int offset)
	{
		editor.TextArea.TextView.EnsureVisualLines();

		int lineNumber = editor.Document.GetLineByOffset(offset).LineNumber;

		VisualLine visualLine =
			editor.TextArea.TextView.GetVisualLine(lineNumber) ?? throw new InvalidOperationException($"Visual line {lineNumber} is not available.");

		int relativeOffset = offset - visualLine.FirstDocumentLine.Offset;

		foreach (VisualLineElement element in visualLine.Elements)
		{
			if (relativeOffset < element.DocumentLength)
				return element.TextRunProperties;

			relativeOffset -= element.DocumentLength;
		}

		throw new InvalidOperationException($"No visual line element exists at offset {offset}.");
	}

	private static double OpacityAt(TextEditor editor, int offset) => GetPropertiesAt(editor, offset).ForegroundBrush?.Opacity ?? double.NaN;

	private static bool IsStruckAt(TextEditor editor, int offset)
	{
		var decorations = GetPropertiesAt(editor, offset).TextDecorations;
		return decorations is not null && decorations.Any(decoration => decoration.Location == TextDecorationLocation.Strikethrough);
	}

	[TestMethod]
	public void ANewColorizer_ChangesNothing()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			Assert.AreEqual(1.0, OpacityAt(editor, 2));
			Assert.IsFalse(IsStruckAt(editor, 2));
			Assert.IsNotNull(colorizer);
		}
	}

	[TestMethod]
	public void AnUnnecessarySegment_FadesItsTextAndLeavesTheRestAlone()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(0.5, OpacityAt(editor, 2), 1e-9);
			Assert.AreEqual(0.5, OpacityAt(editor, 8), 1e-9);
			Assert.AreEqual(1.0, OpacityAt(editor, Text.IndexOf("using System.Linq", StringComparison.Ordinal) + 2));
			Assert.IsFalse(IsStruckAt(editor, 2));
		}
	}

	[TestMethod]
	public void ADeprecatedSegment_StrikesItsTextThrough()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_obsoleteCall, DiagnosticTags.Deprecated)]);

			Assert.IsTrue(IsStruckAt(editor, s_obsoleteCall.Offset + 2));
			Assert.AreEqual(1.0, OpacityAt(editor, s_obsoleteCall.Offset + 2));
			Assert.IsFalse(IsStruckAt(editor, 2));
		}
	}

	[TestMethod]
	public void ASegmentWithBothTags_FadesAndStrikesTheSameText()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_obsoleteCall, DiagnosticTags.Unnecessary | DiagnosticTags.Deprecated)]);

			Assert.AreEqual(0.5, OpacityAt(editor, s_obsoleteCall.Offset + 2), 1e-9);
			Assert.IsTrue(IsStruckAt(editor, s_obsoleteCall.Offset + 2));
		}
	}

	[TestMethod]
	public void ASegmentWithoutATag_ChangesNothing()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.None)]);
			Assert.AreEqual(1.0, OpacityAt(editor, 2));
		}
	}

	[TestMethod]
	public void TwoSegmentsOnTheSameText_FadeItOnce()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary), Segment(new TextRange(0, 5), DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(0.5, OpacityAt(editor, 2), 1e-9);
			Assert.AreEqual(0.5, OpacityAt(editor, 8), 1e-9);
		}
	}

	[TestMethod]
	public void OverlappingSegmentsOfDifferentTags_GiveEachRunItsOwnUnion()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([
				Segment(new TextRange(0, 10), DiagnosticTags.Unnecessary),
				Segment(new TextRange(5, 8), DiagnosticTags.Deprecated),
			]);

			Assert.AreEqual(0.5, OpacityAt(editor, 2), 1e-9);
			Assert.IsFalse(IsStruckAt(editor, 2));
			Assert.AreEqual(0.5, OpacityAt(editor, 7), 1e-9);
			Assert.IsTrue(IsStruckAt(editor, 7));
			Assert.AreEqual(1.0, OpacityAt(editor, 11));
			Assert.IsTrue(IsStruckAt(editor, 11));
		}
	}

	[TestMethod]
	public void ANewSet_ReplacesTheTaggedText_AndClearSegmentsRemovesIt()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary)]);
			colorizer.ApplySegments([Segment(s_obsoleteCall, DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(1.0, OpacityAt(editor, 2));
			Assert.AreEqual(0.5, OpacityAt(editor, s_obsoleteCall.Offset + 2), 1e-9);

			colorizer.ClearSegments();

			Assert.AreEqual(1.0, OpacityAt(editor, s_obsoleteCall.Offset + 2));
		}
	}

	[TestMethod]
	public void AnEditBeforeTheSegment_MovesTheFadeWithTheText()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(s_obsoleteCall, DiagnosticTags.Unnecessary)]);

			editor.Document.Insert(0, "// note\n");

			int moved = s_obsoleteCall.Offset + "// note\n".Length;

			Assert.AreEqual(0.5, OpacityAt(editor, moved + 2), 1e-9);
			Assert.AreEqual(1.0, OpacityAt(editor, 2));
		}
	}

	[TestMethod]
	public void ASegmentPastTheEndOfTheText_IsClampedAndFadesNothingBeyondIt()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			colorizer.ApplySegments([Segment(new TextRange(Text.Length - 4, 100), DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(0.5, OpacityAt(editor, Text.Length - 3), 1e-9);
			Assert.AreEqual(1.0, OpacityAt(editor, 2));
		}
	}

	[TestMethod]
	public void TheOpacityResource_OfTheEditor_ChangesTheFade()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			editor.Resources[EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity] = 0.25;

			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(0.25, OpacityAt(editor, 2), 1e-9);
		}
	}

	[TestMethod]
	public void AnOpacityResourceOutsideZeroToOne_FallsBackToTheDefault()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			editor.Resources[EditorResourceKeys.DiagnosticTagColorizerUnnecessaryOpacity] = 3.0;

			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary)]);

			Assert.AreEqual(0.5, OpacityAt(editor, 2), 1e-9);
		}
	}

	[TestMethod]
	public void ApplySegments_MovesTheColorizerBehindATransformerAddedLater()
	{
		(TextEditor editor, DiagnosticTagColorizer colorizer, HostWindow window) = CreateHosted();

		using (window)
		{
			var later = new NoopTransformer();
			editor.TextArea.TextView.LineTransformers.Add(later);

			colorizer.ApplySegments([Segment(s_firstUsing, DiagnosticTags.Unnecessary)]);

			Assert.AreSame(colorizer, editor.TextArea.TextView.LineTransformers[^1]);
		}
	}

	[TestMethod]
	public void ANullArgument_Throws()
	{
		var editor = new TextEditor();

		Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticTagColorizer(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DiagnosticTagColorizer(editor.TextArea.TextView).ApplySegments(null!));
	}

	private sealed class NoopTransformer : IVisualLineTransformer
	{
		public void Transform(ITextRunConstructionContext context, IList<VisualLineElement> elements) { }
	}
}
