using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Diagnostics;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.CharacterMarks;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="CharacterMarkRendererTestsBase"/> renderer scenarios;
/// it supplies the draw capture.
/// </summary>
[AvaloniaTestClass]
public sealed class CharacterMarkRendererTests : CharacterMarkRendererTestsBase
{
	protected override DrawingGroup? Render(CharacterMarkRenderer renderer, TextView textView)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			renderer.Draw(textView, drawingContext);

		return drawing.Children.Count == 0 ? null : drawing;
	}

	[TestMethod]
	public void ShowTooltip_Closed_PutsBackTheTipTheDelayAndThePlacementOfTheHost()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("a");

		using (window)
		{
			TextView textView = editor.TextArea.TextView;

			ToolTip.SetTip(textView, "host tip");
			ToolTip.SetShowDelay(textView, 700);
			ToolTip.SetPlacement(textView, PlacementMode.Top);

			using (CharacterMarkSeam.ShowTooltip(textView, "mark"))
			{
				Assert.AreEqual("mark", ToolTip.GetTip(textView));
				Assert.AreEqual(0, ToolTip.GetShowDelay(textView));
				Assert.AreEqual(PlacementMode.Pointer, ToolTip.GetPlacement(textView));
			}

			Assert.AreEqual("host tip", ToolTip.GetTip(textView));
			Assert.AreEqual(700, ToolTip.GetShowDelay(textView));
			Assert.AreEqual(PlacementMode.Top, ToolTip.GetPlacement(textView));
		}
	}

	[TestMethod]
	public void ShowTooltip_Closed_LeavesAValueThatAStyleSetAsAStyleValue()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("a");

		using (window)
		{
			TextView textView = editor.TextArea.TextView;

			var style = new Style(selector => selector.OfType<TextView>());

			style.Setters.Add(new Setter(ToolTip.ShowDelayProperty, 700));
			window.Styles.Add(style);

			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

			Assert.AreEqual(700, ToolTip.GetShowDelay(textView));
			Assert.AreNotEqual(BindingPriority.LocalValue, textView.GetDiagnostic(ToolTip.ShowDelayProperty).Priority);

			CharacterMarkSeam.ShowTooltip(textView, "mark").Dispose();

			Assert.AreEqual(700, ToolTip.GetShowDelay(textView));

			Assert.AreNotEqual(
				BindingPriority.LocalValue,
				textView.GetDiagnostic(ToolTip.ShowDelayProperty).Priority,
				"The restore pinned the value of the style as a local value, which a later style change no longer reaches."
			);
		}
	}

	[TestMethod]
	public void ShowTooltip_ClosedOnAViewWithoutATooltip_LeavesNoneOfItsValuesSet()
	{
		(TextEditor editor, HostWindow window) = TestHost.ShowHostedEditor("a");

		using (window)
		{
			TextView textView = editor.TextArea.TextView;

			CharacterMarkSeam.ShowTooltip(textView, "mark").Dispose();

			Assert.IsFalse(textView.IsSet(ToolTip.TipProperty));
			Assert.IsFalse(textView.IsSet(ToolTip.ShowDelayProperty));
			Assert.IsFalse(textView.IsSet(ToolTip.PlacementProperty));
		}
	}
}
