using Avalonia.Input;

namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

/// <summary>Covers the choice of the modifier that opens an item to the side, which differs by system.</summary>
[Microsoft.VisualStudio.TestTools.UnitTesting.TestClass]
public sealed class QuickPickSeamTests
{
	[TestMethod]
	[DataRow(KeyModifiers.Control, true)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift, true)]
	[DataRow(KeyModifiers.None, false)]
	[DataRow(KeyModifiers.Meta, false)]
	public void OpensToSide_OnWindowsAndLinux_ReadsControl(KeyModifiers modifiers, bool expected) =>
		Assert.AreEqual(expected, QuickPickSeam.OpensToSide(modifiers, isMacOS: false));

	[TestMethod]
	[DataRow(KeyModifiers.Meta, true)]
	[DataRow(KeyModifiers.Meta | KeyModifiers.Shift, true)]
	[DataRow(KeyModifiers.None, false)]
	[DataRow(KeyModifiers.Control, false)]
	public void OpensToSide_OnMacOS_ReadsCommand(KeyModifiers modifiers, bool expected) =>
		Assert.AreEqual(expected, QuickPickSeam.OpensToSide(modifiers, isMacOS: true));
}
