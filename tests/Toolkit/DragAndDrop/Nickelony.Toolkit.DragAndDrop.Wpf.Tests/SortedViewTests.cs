using System.ComponentModel;
using System.Windows.Data;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

/// <summary>
/// Covers the lists that WPF shows through a view: a view that sorts or groups shows the items in an order
/// that the source does not keep, and a view that filters leaves the order of the source alone.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SortedViewTests
{
	[TestMethod]
	public void AReorderInASortedView_IsRefusedWithTheReason()
	{
		using DragAndDropListTestHost host = new(itemCount: 4, name: index => new[] { "d", "b", "a", "c" }[index]);

		ICollectionView view = CollectionViewSource.GetDefaultView(host.Items[0]);

		view.SortDescriptions.Add(new SortDescription(string.Empty, ListSortDirection.Ascending));

		DispatcherTestHelpers.PumpUntilIdle();

		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher list = host.AttacherOf(0);

		Assert.AreEqual(TransferEffects.None, list.HandleDragOver(host.OverItem(0, index: 2, along: 0.75)));
		Assert.AreEqual("A sorted or grouped list cannot be reordered by dragging", host.HintOf(0));
		Assert.IsFalse(host.IsLineShown(0));

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void ADropBesideAnItemOfAFilteredView_LandsBesideItInTheSourceList()
	{
		using DragAndDropListTestHost host = new(itemCount: 5);

		ICollectionView view = CollectionViewSource.GetDefaultView(host.Items[0]);

		view.Filter = item => (string)item != "b";

		DispatcherTestHelpers.PumpUntilIdle();

		// The view shows a, c, d, e, so the second shown item is c, which the source holds at index 2.
		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher list = host.AttacherOf(0);

		Assert.AreEqual(TransferEffects.Move, list.HandleDrop(host.OverItem(0, index: 1, along: 0.75)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("b,c,a,d,e", string.Join(",", host.Items[0]));
	}
}
