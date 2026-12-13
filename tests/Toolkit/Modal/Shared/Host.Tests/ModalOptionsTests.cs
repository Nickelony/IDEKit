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
		Assert.IsTrue(options.ShowActivated);
		Assert.IsFalse(options.ShowInTaskbar);
		Assert.IsFalse(options.Topmost);

#if AVALONIA
		Assert.IsNull(options.WindowStyleClasses);
#else
		Assert.IsNull(options.WindowStyleKey);
#endif // AVALONIA

		Assert.IsFalse(options.CanResize);
		Assert.AreEqual(0.0, options.MinWidth);
		Assert.AreEqual(0.0, options.MinHeight);
		Assert.IsNull(options.CanClose);

#if AVALONIA
		Assert.IsTrue(options.ShowTitleBarIcon);
#else
		Assert.IsFalse(options.ShowTitleBarIcon);
		Assert.IsNull(options.NativeOwner);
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

	[TestMethod]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void AMinimumSizeThatIsNegativeOrNotFinite_FailsAtTheInitializer(double size)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ModalOptions.Default with { MinWidth = size });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = ModalOptions.Default with { MinHeight = size });
	}

	[TestMethod]
	public void TheResizeOptions_CopyThroughAWithExpression()
	{
		ModalOptions changed = ModalOptions.Default with
		{
			CanResize = true,
			MinWidth = 320.0,
			MinHeight = 200.5,
		};

		Assert.IsTrue(changed.CanResize);
		Assert.AreEqual(320.0, changed.MinWidth);
		Assert.AreEqual(200.5, changed.MinHeight);
		Assert.IsFalse(ModalOptions.Default.CanResize);
	}
}
