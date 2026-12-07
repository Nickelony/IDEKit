namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>
/// Pins the members a menu or a toolbar reads from a descriptor: the placements, the access key,
/// the icon and the checked state.
/// </summary>
[TestClass]
public sealed class CommandDescriptorSurfaceTests
{
	private static CommandDescriptor Plain() => TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1));

	[TestMethod]
	public void Create_CarriesNoPlacementAccessKeyIconOrCheckedState()
	{
		CommandDescriptor descriptor = Plain();

		Assert.IsNull(descriptor.MenuPlacement);
		Assert.IsNull(descriptor.ToolbarPlacement);
		Assert.IsNull(descriptor.AccessKey);
		Assert.IsNull(descriptor.IconKey);
		Assert.IsFalse(descriptor.IsCheckable);
		Assert.IsFalse(descriptor.IsChecked());
	}

	[TestMethod]
	public void WithMenuPlacement_AndWithToolbarPlacement_ReturnACopyThatKeepsEveryOtherMember()
	{
		CommandDescriptor original = Plain().WithTitle("Reset").WithCategory("View").WithDescription("Resets the view.").WithAccessKey('R');

		CommandDescriptor placed = original
			.WithMenuPlacement("View/Zoom", beginsGroup: true)
			.WithToolbarPlacement("Main")
			.WithIcon("reset")
			.WithChecked(() => true);

		CommandPlacement menu = placed.MenuPlacement!;

		Assert.IsNull(original.MenuPlacement);
		Assert.AreEqual("View/Zoom", menu.Container);
		Assert.IsTrue(menu.BeginsGroup);
		Assert.AreEqual("Main", placed.ToolbarPlacement!.Container);
		Assert.IsFalse(placed.ToolbarPlacement.BeginsGroup);
		Assert.AreEqual(0, placed.ToolbarPlacement.Order, "A toolbar order that nobody gave is the catalog order.");
		Assert.AreEqual(0, menu.Order);
		Assert.AreEqual("reset", placed.IconKey);
		Assert.IsTrue(placed.IsCheckable);
		Assert.IsTrue(placed.IsChecked());
		Assert.AreEqual("Reset", placed.Title);
		Assert.AreEqual("View", placed.Category);
		Assert.AreEqual("Resets the view.", placed.Description);
		Assert.AreEqual('R', placed.AccessKey);
	}

	[TestMethod]
	public void LaterWithMethods_KeepThePresentation()
	{
		CommandDescriptor descriptor = Plain().WithMenuPlacement("File").WithAccessKey('F').WithIcon("i").WithChecked(() => false);

		CommandDescriptor later = descriptor.WithTitle("Title").WithCategory("Category").WithDescription("Description").WithAvailability(() => null);

		Assert.AreEqual("File", later.MenuPlacement!.Container);
		Assert.AreEqual('F', later.AccessKey);
		Assert.AreEqual("i", later.IconKey);
		Assert.IsTrue(later.IsCheckable);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	[DataRow("File//Recent")]
	[DataRow("/File")]
	[DataRow("File/")]
	public void WithMenuPlacement_ABlankPathOrAnEmptyName_Throws(string menu) =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithMenuPlacement(menu));

	[TestMethod]
	public void WithMenuPlacement_ANullPath_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithMenuPlacement(null!));

	[TestMethod]
	public void WithToolbarPlacement_AnOrder_IsKeptOnThePlacementAndNeverOnTheMenu()
	{
		CommandDescriptor placed = Plain().WithMenuPlacement("File").WithToolbarPlacement("Main", order: -3);

		Assert.AreEqual(-3, placed.ToolbarPlacement!.Order);
		Assert.AreEqual(0, placed.MenuPlacement!.Order);
	}

	[TestMethod]
	public void WithMenuPlacement_AnOrder_IsKeptOnThePlacementAndNeverOnTheToolbar()
	{
		CommandDescriptor placed = Plain().WithMenuPlacement("File", order: 7).WithToolbarPlacement("Main");

		Assert.AreEqual(7, placed.MenuPlacement!.Order);
		Assert.AreEqual(0, placed.ToolbarPlacement!.Order);
		Assert.AreEqual(0, Plain().WithMenuPlacement("File").MenuPlacement!.Order, "A menu order that nobody gave is the catalog order.");
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("Main/Tools")]
	public void WithToolbarPlacement_ABlankNameOrAPath_Throws(string toolbar) =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithToolbarPlacement(toolbar));

	[TestMethod]
	public void WithMenuPlacement_ACommandThatNeedsArguments_ThrowsNamingTheCommand()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => TestCommands.Rotate(() => [1]).WithMenuPlacement("Rooms"));

		Assert.Contains("rooms.rotate", exception.Message);
		Assert.ThrowsExactly<ArgumentException>(() => TestCommands.Rotate(() => [1]).WithToolbarPlacement("Rooms"));
	}

	[TestMethod]
	[DataRow(' ')]
	[DataRow('_')]
	[DataRow('&')]
	public void WithAccessKey_ACharacterThatIsNoLetterOrDigit_Throws(char key) =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithAccessKey(key));

	[TestMethod]
	public void WithIcon_ABlankKey_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithIcon(" "));
		Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithIcon(null!));
	}

	[TestMethod]
	public void WithChecked_ANullCheck_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithChecked(null!));

	[TestMethod]
	public void IsChecked_AskTheCheckEachTime()
	{
		bool state = false;
		CommandDescriptor descriptor = Plain().WithChecked(() => state);

		Assert.IsFalse(descriptor.IsChecked());

		state = true;

		Assert.IsTrue(descriptor.IsChecked());
	}
}
