using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Pins, without a shown window, that the frame of a feature popup handles the preview of a focus change inside it, which
/// cancels the change, so the text area keeps the focus that closes the popup when it loses it.
/// </summary>
[STATestClass]
public sealed class FeaturePopupFocusRefusalTests
{
	[TestMethod]
	public void FocusMovingIntoTheContentOfTheFrame_IsHandledSoItIsCanceled()
	{
		TextEditor editor = TestHost.CreateEditor("first line");

		using var popup = new FeaturePopupPresenter(editor.TextArea, FeaturePopupDismissalKinds.PointerPress);

		var button = new Button();

		popup.Chrome.Content = button;

		var gotFocus = new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, oldFocus: null!, newFocus: button)
		{
			RoutedEvent = Keyboard.PreviewGotKeyboardFocusEvent,
			Source = button,
		};

		button.RaiseEvent(gotFocus);

		Assert.IsTrue(gotFocus.Handled, "The frame let a focus change into its content through, which closes the popup that shows it.");
	}
}
