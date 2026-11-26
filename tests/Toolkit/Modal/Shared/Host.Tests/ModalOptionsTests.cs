#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.Modal.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.Modal.Wpf.Tests;

#endif // AVALONIA

/// <summary>Verifies the options of a modal: the default of each, the copy by a <c>with</c> expression and the validation.</summary>
[STATestClass]
public sealed class ModalOptionsTests
{
	[TestMethod]
	public void Default_HoldsTheDefaultOfEveryOption()
	{
		ModalOptions options = ModalOptions.Default;

		Assert.AreEqual(ModalPresentationMode.Automatic, options.Presentation);
		Assert.IsTrue(options.IsModal);
		Assert.IsNull(options.Opened);
		Assert.AreEqual(WindowStartupLocation.CenterOwner, options.WindowStartupLocation);
		Assert.IsFalse(options.ShowInTaskbar);
		Assert.IsFalse(options.Topmost);
		Assert.IsNull(options.WindowStyleOverrideKey);

#if AVALONIA
		Assert.IsTrue(options.ShowTitleBarIcon);
#else
		Assert.IsFalse(options.ShowTitleBarIcon);
		Assert.AreEqual((nint)0, options.OwnerHandle);
#endif // AVALONIA

		Assert.AreEqual(new ModalOptions(), options);
	}

	[TestMethod]
	public void AWithExpression_CopiesTheOptions_AndLeavesTheDefaultAlone()
	{
		ModalOptions changed = ModalOptions.Default with
		{
			Presentation = ModalPresentationMode.Overlay,
			IsModal = false,
			Topmost = true,
		};

		Assert.AreEqual(ModalPresentationMode.Overlay, changed.Presentation);
		Assert.IsFalse(changed.IsModal);
		Assert.IsTrue(changed.Topmost);

		Assert.AreEqual(ModalPresentationMode.Automatic, ModalOptions.Default.Presentation);
		Assert.IsTrue(ModalOptions.Default.IsModal);
	}

	[TestMethod]
	public void AnUndefinedValue_FailsAtTheInitializer()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ModalOptions.Default with { Presentation = (ModalPresentationMode)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ModalOptions.Default with { WindowStartupLocation = (WindowStartupLocation)99 });
	}
}
