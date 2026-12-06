using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

[TestClass]
public sealed class TreeListSeamTests
{
	[TestMethod]
	[DataRow(KeyModifiers.Control, false, InputModifiers.Primary)]
	[DataRow(KeyModifiers.Meta, true, InputModifiers.Primary)]
	[DataRow(KeyModifiers.Control, true, InputModifiers.Secondary)]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Shift, true, InputModifiers.Alt | InputModifiers.Shift)]
	public void ReadModifiers_ReportsTheCommandKeyOfThePlatformAsControl(KeyModifiers keys, bool isMacOS, InputModifiers expected) =>
		Assert.AreEqual(expected, TreeListSeam.ReadModifiers(keys, isMacOS));

	[TestMethod]
	public void TheEditBox_ReportsTheComposition_FromThePreeditTextOfItsPresenter()
	{
		var box = new TextBox();
		List<bool> states = [];

		TreeListSeam.AttachEditBox(box, changed: _ => { }, key: _ => true, lostFocus: () => { }, compositionChanged: states.Add);

		using HostWindow window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = box,
		};

		window.Show();

		TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().Single();

		presenter.PreeditText = "ni";
		presenter.PreeditText = "ni hao";
		presenter.PreeditText = string.Empty;

		Assert.AreSequenceEqual([true, true, false], states);
	}
}
