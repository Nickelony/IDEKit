#if AVALONIA
using System.Windows.Input;
using Avalonia;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Input;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies the properties and the states of the lookless dialog frame, from one source for both toolkits.</summary>
[STATestClass]
public sealed class DialogFrameTests
{
	[TestMethod]
	public void ANewFrame_HasNoButtonNoContentAndNoCornerRadius()
	{
		var frame = new DialogFrame();

		Assert.IsNull(frame.Content);
		Assert.IsNull(frame.AcceptCommand);
		Assert.IsNull(frame.CancelCommand);
		Assert.AreEqual(DialogLabels.Default.Accept, frame.AcceptText);
		Assert.AreEqual(DialogLabels.Default.Cancel, frame.CancelText);
		Assert.IsFalse(frame.IsBusy);
		Assert.IsFalse(frame.HasAcceptButton);
		Assert.IsFalse(frame.HasCancelButton);
		Assert.AreEqual(new CornerRadius(0.0), frame.CornerRadius);
	}

	[TestMethod]
	public void TheCommands_DecideWhichButtonsTheFrameHas()
	{
		var frame = new DialogFrame();
		var dialog = new TestDialogViewModel();

		frame.AcceptCommand = dialog.AcceptCommand;

		Assert.IsTrue(frame.HasAcceptButton);
		Assert.IsFalse(frame.HasCancelButton);

		frame.CancelCommand = dialog.CancelCommand;

		Assert.IsTrue(frame.HasCancelButton);

		frame.AcceptCommand = null;

		Assert.IsFalse(frame.HasAcceptButton);
		Assert.IsTrue(frame.HasCancelButton);
	}

	[TestMethod]
	public void TheTexts_RejectNull()
	{
		var frame = new DialogFrame();

		Assert.Throws<ArgumentException>(() => frame.AcceptText = null!);
		Assert.Throws<ArgumentException>(() => frame.CancelText = null!);
	}

	[TestMethod]
	public void AFrameWithNoContentThatTakesTheFocus_ReportsThatItHasNone()
	{
		ICommand? command = new TestDialogViewModel().AcceptCommand;
		var frame = new DialogFrame { AcceptCommand = command };

		Assert.IsFalse(((IModalContent)frame).TryFocusInitial());
	}
}
