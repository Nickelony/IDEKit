namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the <see cref="BindingsChangedEventArgs"/> contract: a single-command change must name its command, while a whole-catalog change carries
/// no command id.
/// </summary>
[TestClass]
public sealed class BindingsChangedEventArgsTests
{
	[TestMethod]
	public void Constructor_NullCommandForASingleCommandChange_Throws()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new BindingsChangedEventArgs(null));
		Assert.AreEqual("commandId", exception.ParamName);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	public void Constructor_EmptyCommandForASingleCommandChange_Throws(string commandId)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new BindingsChangedEventArgs(commandId));
		Assert.AreEqual("commandId", exception.ParamName);
	}

	[TestMethod]
	public void Constructor_NamedCommand_ExposesTheCommand()
	{
		var args = new BindingsChangedEventArgs("Save");

		Assert.AreEqual("Save", args.CommandId);
		Assert.IsFalse(args.AffectsAllCommands);
	}

	[TestMethod]
	public void Constructor_NullCommandForAllCommands_IsAccepted()
	{
		var args = new BindingsChangedEventArgs(null, affectsAllCommands: true);

		Assert.IsNull(args.CommandId);
		Assert.IsTrue(args.AffectsAllCommands);
	}
}
