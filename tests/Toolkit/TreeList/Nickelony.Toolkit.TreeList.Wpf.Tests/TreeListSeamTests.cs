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
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputStartEvent, "n");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");

		CollectionAssert.AreEqual(new[] { true, true }, states);

		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, true, false }, states);
	}

	[TestMethod]
	public void ACompositionThatTheUserEmptiesWithoutFinishing_EndsWithoutAFinishedText()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, false }, states);
	}

	[TestMethod]
	public void TheFinishedText_EndsTheCompositionEvenWhenTheBoxMarkedTheEventHandled()
	{
		TextBox box = TreeListSeam.CreateEditBox();
		List<bool> states = [];

		box.AddHandler(TextCompositionManager.TextInputEvent, new TextCompositionEventHandler((_, e) => e.Handled = true));
		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		Raise(box, TextCompositionManager.PreviewTextInputUpdateEvent, "ni");
		Raise(box, TextCompositionManager.TextInputEvent, string.Empty);

		CollectionAssert.AreEqual(new[] { true, false }, states);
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
