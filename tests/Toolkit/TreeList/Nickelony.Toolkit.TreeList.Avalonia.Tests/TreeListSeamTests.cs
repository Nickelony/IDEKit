using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

[TestClass]
public sealed class TreeListSeamTests
{
	[TestMethod]
	public void TheEditBox_ReportsTheComposition_FromThePreeditTextOfItsPresenter()
	{
		TextBox box = new TextBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		using HostWindow window = new() { Width = 200.0, Height = 100.0, Content = box };

		window.Show();

		TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();

		presenter.PreeditText = "ni";
		presenter.PreeditText = "ni hao";
		presenter.PreeditText = string.Empty;

		CollectionAssert.AreEqual(new[] { true, true, false }, states);
	}
}
