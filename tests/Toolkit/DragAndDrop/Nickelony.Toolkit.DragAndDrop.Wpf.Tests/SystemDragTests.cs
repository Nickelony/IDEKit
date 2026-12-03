using System.Windows.Controls;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

[STATestClass]
public sealed class SystemDragTests
{
	[TestMethod]
	public void AnAttachedTarget_TakesDropsOfTheSystem()
	{
		Border target = new();

		_ = SystemDrag.AttachTarget(target, dragOver: _ => TransferEffects.Move, dragLeave: () => { }, drop: _ => TransferEffects.Move);

		Assert.IsTrue(target.AllowDrop);
	}

	[TestMethod]
	public void SystemDrag_RejectsMissingArguments()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: null!, dragOver: _ => TransferEffects.None, dragLeave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: null!, dragLeave: () => { }, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: _ => TransferEffects.None, dragLeave: null!, drop: _ => TransferEffects.None)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			SystemDrag.AttachTarget(target: new Border(), dragOver: _ => TransferEffects.None, dragLeave: () => { }, drop: null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = SystemDrag.StartAsync(null!, triggerEvent: null, null!));
	}
}
