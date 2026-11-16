using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

[STATestClass]
public sealed class SystemDragTests
{
	[TestMethod]
	public void AnAttachedTarget_TakesDropsOfTheSystem()
	{
		Border target = new();

		_ = SystemDrag.AttachTarget(target, over: _ => TransferEffects.Move, leave: () => { }, drop: _ => TransferEffects.Move);

		Assert.IsTrue(target.AllowDrop);
	}

	[TestMethod]
	public void SystemDrag_RejectsMissingArguments()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: null!, over: _ => TransferEffects.None, leave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), over: null!, leave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), over: _ => TransferEffects.None, leave: null!, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), over: _ => TransferEffects.None, leave: () => { }, drop: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = SystemDrag.StartAsync(null!, pressSource: null, null!));
	}
}
