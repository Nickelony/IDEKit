namespace Nickelony.Toolkit.Commands.Tests;

[TestClass]
public sealed class CommandDescriptorTests
{
	private static readonly CommandDescriptor s_rotate = TestCommands.Rotate(() => [1]);

	[TestMethod]
	public void Create_CarriesTheIdAndTheKindAndNoDisplayText()
	{
		CommandDescriptor descriptor = TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1), CommandKind.Interactive);

		Assert.AreEqual("view.reset", descriptor.Id);
		Assert.AreEqual(CommandKind.Interactive, descriptor.Kind);
		Assert.IsNull(descriptor.Title);
		Assert.IsNull(descriptor.Category);
		Assert.IsFalse(descriptor.IsPreset);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Create_ABlankId_Throws(string id)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CommandDescriptor.Create<int>(id, CommandKind.Action, (_, _) => Task.FromResult(1)));

		Assert.AreEqual("id", exception.ParamName);
	}

	[TestMethod]
	public void Create_ANullId_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Create<int>(null!, CommandKind.Action, (_, _) => Task.FromResult(1)));
	}

	[TestMethod]
	public void Create_AnIdWithWhitespace_ThrowsNamingTheId()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int>("rooms rotate", CommandKind.Action, (_, _) => Task.FromResult(1))
		);

		Assert.Contains("rooms rotate", exception.Message);
		Assert.AreEqual("id", exception.ParamName);
	}

	[TestMethod]
	public void Create_AnUndefinedKind_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int>("view.reset", (CommandKind)99, (_, _) => Task.FromResult(1))
		);

		Assert.AreEqual("kind", exception.ParamName);
	}

	[TestMethod]
	public void Create_ANullHandler_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Create<int>("view.reset", CommandKind.Action, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Create<TestCommands.RotateRoomsArguments, int>("view.reset", CommandKind.Action, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.CreateWithoutResult("view.reset", CommandKind.Action, null!));
	}

	[TestMethod]
	public void WithTitleAndWithCategory_ReturnCopiesThatLeaveTheOriginalAlone()
	{
		CommandDescriptor titled = s_rotate.WithTitle("Rotate rooms");
		CommandDescriptor both = titled.WithCategory("Rooms");

		Assert.IsNull(s_rotate.Title);
		Assert.AreEqual("Rotate rooms", titled.Title);
		Assert.IsNull(titled.Category);
		Assert.AreEqual("Rotate rooms", both.Title);
		Assert.AreEqual("Rooms", both.Category);
		Assert.AreEqual(s_rotate.Id, both.Id);
		Assert.AreEqual(s_rotate.Kind, both.Kind);
		Assert.AreNotSame(s_rotate, titled);
	}

	[TestMethod]
	public async Task WithTitle_KeepsTheHandlerOfTheOriginal()
	{
		var runner = new CommandRunner(new CommandCatalog([s_rotate.WithTitle("Rotate rooms")]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(" ")]
	public void WithTitleAndWithCategory_BlankText_Throw(string text)
	{
		Assert.ThrowsExactly<ArgumentException>(() => s_rotate.WithTitle(text));
		Assert.ThrowsExactly<ArgumentException>(() => s_rotate.WithCategory(text));
	}

	[TestMethod]
	public void WithTitleAndWithCategory_NullText_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => s_rotate.WithTitle(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => s_rotate.WithCategory(null!));
	}

	[TestMethod]
	public void Preset_IsAPresetThatHasTheKindOfItsTargetAndNoDisplayText()
	{
		CommandDescriptor preset = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsTrue(preset.IsPreset);
		Assert.AreEqual("rooms.rotateClockwise", preset.Id);
		Assert.AreEqual(s_rotate.Kind, preset.Kind);
		Assert.IsNull(preset.Title);
		Assert.IsFalse(s_rotate.IsPreset);
	}

	[TestMethod]
	public void Preset_AQueryTarget_KeepsTheKind()
	{
		CommandDescriptor read = TestCommands.Rotate(() => [1], CommandKind.Query);

		Assert.AreEqual(CommandKind.Query, CommandDescriptor.Preset("rooms.peek", read, new TestCommands.RotateRoomsArguments(0)).Kind);
	}

	[TestMethod]
	public void Preset_APresetAsTheTarget_Throws()
	{
		CommandDescriptor clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Preset("rooms.again", clockwise, new TestCommands.RotateRoomsArguments(1))
		);

		Assert.AreEqual("target", exception.ParamName);
		Assert.Contains("rooms.rotateClockwise", exception.Message);
		Assert.Contains("is a preset", exception.Message);
	}

	[TestMethod]
	public void Preset_ATargetWithNoArguments_Throws()
	{
		CommandDescriptor reset = TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => CommandDescriptor.Preset("view.again", reset, new TestCommands.RoomList([])));

		Assert.AreEqual("target", exception.ParamName);
	}

	[TestMethod]
	public void Preset_ArgumentsOfAnotherRecord_Throw()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Preset("rooms.wrong", s_rotate, new TestCommands.RoomList([1]))
		);

		Assert.AreEqual("arguments", exception.ParamName);
		Assert.Contains("RotateRoomsArguments", exception.Message);
		Assert.Contains("RoomList", exception.Message);
	}

	[TestMethod]
	public void Preset_NullTargetOrArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Preset("rooms.x", null!, new TestCommands.RotateRoomsArguments(1)));
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Preset<TestCommands.RotateRoomsArguments>("rooms.x", s_rotate, null!));
	}

	[TestMethod]
	public void Preset_ABadId_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CommandDescriptor.Preset("rooms x", s_rotate, new TestCommands.RotateRoomsArguments(1)));
	}

	[TestMethod]
	public void RunsWithoutArguments_IsFalseWhenAMemberIsRequiredWhateverItsType()
	{
		CommandDescriptor required = CommandDescriptor.Create<TestCommands.NullableWithoutDefaultArguments, int>("rooms.count", CommandKind.Action, (_, _, _) => Task.FromResult(1));
		CommandDescriptor requiredProperty = CommandDescriptor.Create<TestCommands.ClassArguments, int>("rooms.title", CommandKind.Action, (_, _, _) => Task.FromResult(1));

		Assert.IsFalse(s_rotate.RunsWithoutArguments);
		Assert.IsFalse(required.RunsWithoutArguments);
		Assert.IsFalse(requiredProperty.RunsWithoutArguments);
	}

	[TestMethod]
	public void RunsWithoutArguments_IsTrueForNoArgumentsForDefaultedArgumentsAndForAPreset()
	{
		CommandDescriptor none = TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1));
		CommandDescriptor withoutResult = CommandDescriptor.CreateWithoutResult("view.close", CommandKind.Action, (_, _) => Task.CompletedTask);
		CommandDescriptor defaulted = CommandDescriptor.Create<TestCommands.AllOptionalArguments, int>("view.margin", CommandKind.Action, (_, _, _) => Task.FromResult(1));
		CommandDescriptor preset = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsTrue(none.RunsWithoutArguments);
		Assert.IsTrue(withoutResult.RunsWithoutArguments);
		Assert.IsTrue(defaulted.RunsWithoutArguments);
		Assert.IsTrue(preset.RunsWithoutArguments);
	}

	[TestMethod]
	public void RunsWithoutArguments_SurvivesACopyWithATitleAndACategory()
	{
		Assert.IsFalse(s_rotate.WithTitle("Rotate").WithCategory("Rooms").RunsWithoutArguments);
		Assert.IsTrue(TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)).WithTitle("Reset").RunsWithoutArguments);
	}

	[TestMethod]
	public async Task RunsWithoutArguments_AgreesWithWhetherARequestWithoutArgumentsBinds()
	{
		CommandDescriptor[] commands =
		[
			s_rotate,
			CommandDescriptor.Create<TestCommands.NullableWithoutDefaultArguments, int>("rooms.count", CommandKind.Action, (_, _, _) => Task.FromResult(1)),
			CommandDescriptor.Create<TestCommands.AllOptionalArguments, int>("view.margin", CommandKind.Action, (_, _, _) => Task.FromResult(1)),
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)),
			CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1)),
		];

		var runner = new CommandRunner(new CommandCatalog(commands));

		foreach (CommandDescriptor command in commands)
		{
			CommandRunResult result = await runner.RunAsync(new CommandRunRequest(command.Id));

			Assert.AreEqual(command.RunsWithoutArguments, result.Outcome != CommandRunOutcome.InvalidArguments, command.Id);
		}
	}
}