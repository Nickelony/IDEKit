using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

[STATestClass]
public sealed class TreeListSeamTests
{
	private static void Raise(TextBox box, RoutedEvent routedEvent, string compositionText)
	{
		FakeComposition composition = new(box, compositionText);
		box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = routedEvent });
	}

	[TestMethod]
	public void ACompositionOfAnInputMethodEditor_IsReportedFromItsFirstTextToTheFinishedText()
	{
		var box = new TextBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputStartEvent, "n");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");

		Assert.AreSequenceEqual([true, true], states);

		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		Assert.AreSequenceEqual([true, true, false], states);
	}

	[TestMethod]
	public void ACompositionThatTheUserEmptiesWithoutFinishing_EndsWithoutAFinishedText()
	{
		var box = new TextBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, string.Empty);

		Assert.AreSequenceEqual([true, false], states);
	}

	[TestMethod]
	public void TheFinishedText_EndsTheCompositionEvenWhenTheBoxMarkedTheEventHandled()
	{
		var box = new TextBox();
		List<bool> states = [];

		box.AddHandler(TextCompositionManager.TextInputEvent, new TextCompositionEventHandler((_, e) => e.Handled = true));
		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		Assert.AreSequenceEqual([true, false], states);
	}

	private sealed class FakeComposition : TextComposition
	{
		public FakeComposition(UIElement source, string compositionText)
			: base(InputManager.Current, source, string.Empty)
		{
			CompositionText = compositionText;
		}
	}
}
