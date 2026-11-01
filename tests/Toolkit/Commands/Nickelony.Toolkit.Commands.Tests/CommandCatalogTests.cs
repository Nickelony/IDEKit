namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandCatalogTests
{
	private static CommandDescriptor Command(string id) => TestCommands.Parameterless(id, (_, _) => Task.FromResult(1));

	[TestMethod]
	public void Constructor_ListsTheDescriptorsInTheOrderGiven()
	{
		CommandDescriptor first = Command("b.second");
		CommandDescriptor second = Command("a.first");

		var catalog = new CommandCatalog([first, second]);

		Assert.AreSequenceEqual([first, second], catalog.Descriptors);
	}

	[TestMethod]
	public void Constructor_CopiesTheList()
	{
		List<CommandDescriptor> descriptors = [Command("a.first")];

		var catalog = new CommandCatalog(descriptors);

		descriptors.Add(Command("b.second"));

		Assert.HasCount(1, catalog.Descriptors);
		Assert.IsFalse(catalog.TryGetDescriptor("b.second", out _));
	}

	[TestMethod]
	public void Constructor_AnEmptyList_BuildsAnEmptyCatalog()
	{
		var catalog = new CommandCatalog([]);

		Assert.IsEmpty(catalog.Descriptors);
		Assert.IsFalse(catalog.TryGetDescriptor("a.first", out CommandDescriptor? found));
		Assert.IsNull(found);
	}

	[TestMethod]
	public void Constructor_TwoCommandsWithOneId_ThrowsNamingTheId()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			new CommandCatalog([Command("rooms.rotate"), Command("rooms.move"), Command("rooms.rotate")])
		);

		Assert.Contains("rooms.rotate", exception.Message);
		Assert.AreEqual("descriptors", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_AnIdThatDiffersOnlyInCase_IsADifferentCommand()
	{
		var catalog = new CommandCatalog([Command("rooms.rotate"), Command("Rooms.Rotate")]);

		Assert.HasCount(2, catalog.Descriptors);
	}

	[TestMethod]
	public void Constructor_ANullListOrEntry_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandCatalog(null!));
		Assert.ThrowsExactly<ArgumentException>(() => new CommandCatalog([Command("a.first"), null!]));
	}

	[TestMethod]
	public void TryGetDescriptor_FindsByIdOrdinally()
	{
		CommandDescriptor rotate = Command("rooms.rotate");
		var catalog = new CommandCatalog([rotate, Command("rooms.move")]);

		Assert.IsTrue(catalog.TryGetDescriptor("rooms.rotate", out CommandDescriptor? found));
		Assert.AreSame(rotate, found);
		Assert.IsFalse(catalog.TryGetDescriptor("ROOMS.ROTATE", out _));
	}

	[TestMethod]
	public void TryGetDescriptor_NullId_Throws()
	{
		var catalog = new CommandCatalog([]);

		Assert.ThrowsExactly<ArgumentNullException>(() => catalog.TryGetDescriptor(null!, out _));
	}

	[TestMethod]
	public void Descriptors_CannotBeCastBackToAWritableList()
	{
		var catalog = new CommandCatalog([Command("a.first")]);

		Assert.IsNotInstanceOfType<List<CommandDescriptor>>(catalog.Descriptors);
		Assert.IsNotInstanceOfType<CommandDescriptor[]>(catalog.Descriptors);
	}

	[TestMethod]
	public void ACatalogIsAnICommandCatalog_SoAHostCanReplaceIt()
	{
		ICommandCatalog catalog = new CommandCatalog([Command("a.first")]);

		Assert.IsTrue(catalog.TryGetDescriptor("a.first", out _));
	}
}
