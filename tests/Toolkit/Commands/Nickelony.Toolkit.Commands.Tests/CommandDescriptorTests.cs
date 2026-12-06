using System.Globalization;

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
		Assert.IsNull(descriptor.Description);
		Assert.IsFalse(descriptor.IsPreset);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Create_ABlankId_Throws(string id)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int>(id, CommandKind.Action, (_, _) => Task.FromResult(1))
		);

		Assert.AreEqual("id", exception.ParamName);
	}

	[TestMethod]
	public void Create_ANullId_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CommandDescriptor.Create<int>(null!, CommandKind.Action, (_, _) => Task.FromResult(1)));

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
	[DataRow("rooms.rotate", true)]
	[DataRow("a", true)]
	[DataRow("r\u00f6\u00f6ms", true)]
	[DataRow("", false)]
	[DataRow(null, false)]
	[DataRow("   ", false)]
	[DataRow("rooms rotate", false)]
	[DataRow("rooms\u0007rotate", false)]
	[DataRow("rooms.rotate\u007f", false)]
	[DataRow("\u0085rooms", false)]
	[DataRow("rooms\u00a0rotate", false)]
	public void IsValidId_ChecksTheCharacters(string? id, bool expected) => Assert.AreEqual(expected, CommandDescriptor.IsValidId(id));

	[TestMethod]
	public void IsValidId_AcceptsTheLongestLengthAndRefusesOneCharacterMore()
	{
		Assert.IsTrue(CommandDescriptor.IsValidId(new string('a', CommandDescriptor.MaxIdCharacters)));
		Assert.IsFalse(CommandDescriptor.IsValidId(new string('a', CommandDescriptor.MaxIdCharacters + 1)));
	}

	[TestMethod]
	public void Create_AnIdOfTheLongestLength_IsAcceptedAndOneCharacterMoreThrows()
	{
		var longest = CommandDescriptor.Create<int>(new string('a', CommandDescriptor.MaxIdCharacters), CommandKind.Action, (_, _) => Task.FromResult(1));

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int>(new string('a', CommandDescriptor.MaxIdCharacters + 1), CommandKind.Action, (_, _) => Task.FromResult(1))
		);

		Assert.AreEqual(CommandDescriptor.MaxIdCharacters, longest.Id.Length);
		Assert.AreEqual("id", exception.ParamName);
		Assert.Contains(CommandDescriptor.MaxIdCharacters.ToString(CultureInfo.InvariantCulture), exception.Message);
	}

	[TestMethod]
	[DataRow("rooms\u0007rotate")]
	[DataRow("rooms.rotate\u007f")]
	[DataRow("\u0085rooms")]
	public void Create_AnIdWithAControlCharacter_Throws(string id)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<int>(id, CommandKind.Action, (_, _) => Task.FromResult(1))
		);

		Assert.AreEqual("id", exception.ParamName);
		Assert.Contains("control character", exception.Message);
	}

	[TestMethod]
	public void Create_AnIdWithNonAsciiLetters_IsAccepted()
	{
		var descriptor = CommandDescriptor.Create<int>("räume.drehen", CommandKind.Action, (_, _) => Task.FromResult(1));
		Assert.AreEqual("räume.drehen", descriptor.Id);
	}

	[TestMethod]
	public void Create_AnArgumentsTypeThatIsNoJsonObject_Throws()
	{
		AssertArgumentsTypeIsRefused<int>();
		AssertArgumentsTypeIsRefused<string>();
		AssertArgumentsTypeIsRefused<int[]>();
		AssertArgumentsTypeIsRefused<Func<int>>();
	}

	[TestMethod]
	public void Create_ArgumentsRecordsAndClasses_AreAccepted()
	{
		var record = CommandDescriptor.Create<TestCommands.RotateRoomsArguments, int>(
			"rooms.rotate",
			CommandKind.Action,
			(_, _, _) => Task.FromResult(1)
		);

		var type = CommandDescriptor.Create<TestCommands.ClassArguments, int>("rooms.title", CommandKind.Action, (_, _, _) => Task.FromResult(1));

		Assert.AreEqual("rooms.rotate", record.Id);
		Assert.AreEqual("rooms.title", type.Id);
	}

	[TestMethod]
	public void CreateWithoutResult_AQuery_ThrowsBecauseAQueryAnswersWithData()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.CreateWithoutResult("view.read", CommandKind.Query, (_, _) => Task.CompletedTask)
		);

		Assert.AreEqual("kind", exception.ParamName);
		Assert.AreEqual(CommandKind.Action, CommandDescriptor.CreateWithoutResult("view.act", CommandKind.Action, (_, _) => Task.CompletedTask).Kind);

		Assert.AreEqual(
			CommandKind.Interactive,
			CommandDescriptor.CreateWithoutResult("view.ask", CommandKind.Interactive, (_, _) => Task.CompletedTask).Kind
		);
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

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			CommandDescriptor.Create<TestCommands.RotateRoomsArguments, int>("view.reset", CommandKind.Action, null!)
		);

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
	public void WithDescription_ReturnsACopyThatKeepsTheOtherTextAndTheHandler()
	{
		CommandDescriptor titled = s_rotate.WithTitle("Rotate rooms").WithCategory("Rooms");
		CommandDescriptor described = titled.WithDescription("Turns rooms by quarter turns.");

		Assert.IsNull(titled.Description);
		Assert.AreEqual("Turns rooms by quarter turns.", described.Description);
		Assert.AreEqual("Rotate rooms", described.Title);
		Assert.AreEqual("Rooms", described.Category);
		Assert.AreEqual("Turns rooms by quarter turns.", described.WithTitle("Other").Description);
		Assert.AreEqual("Turns rooms by quarter turns.", described.WithCategory("Other").Description);
		Assert.AreNotSame(titled, described);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(" ")]
	public void WithDescription_BlankText_Throws(string text) => Assert.ThrowsExactly<ArgumentException>(() => s_rotate.WithDescription(text));

	[TestMethod]
	public void WithDescription_NullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => s_rotate.WithDescription(null!));

	[TestMethod]
	public void Preset_DoesNotInheritTheTitleTheCategoryOrTheDescriptionOfItsTarget()
	{
		CommandDescriptor target = s_rotate.WithTitle("Rotate rooms").WithCategory("Rooms").WithDescription("Turns rooms.");

		var preset = CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsNull(preset.Title);
		Assert.IsNull(preset.Category);
		Assert.IsNull(preset.Description);
	}

	[TestMethod]
	public void GetUnavailableReason_WithNoCheck_IsNull() => Assert.IsNull(s_rotate.GetUnavailableReason());

	[TestMethod]
	public void WithAvailability_ReturnsACopyWhoseCheckIsAskedEachTimeAndWhichKeepsTheText()
	{
		string? reason = "No rooms are selected.";

		CommandDescriptor described = s_rotate.WithTitle("Rotate rooms").WithDescription("Turns rooms.");
		CommandDescriptor checkedDescriptor = described.WithAvailability(() => reason);

		Assert.IsNull(described.GetUnavailableReason(), "The original declares no check.");
		Assert.AreEqual("No rooms are selected.", checkedDescriptor.GetUnavailableReason());

		reason = null;

		Assert.IsNull(checkedDescriptor.GetUnavailableReason());
		Assert.AreEqual("Rotate rooms", checkedDescriptor.Title);
		Assert.AreEqual("Turns rooms.", checkedDescriptor.Description);
	}

	[TestMethod]
	public void WithAvailability_TheCheckSurvivesACopyWithTitleCategoryAndDescription()
	{
		CommandDescriptor checkedDescriptor = s_rotate.WithAvailability(() => "Busy.");

		Assert.AreEqual("Busy.", checkedDescriptor.WithTitle("T").GetUnavailableReason());
		Assert.AreEqual("Busy.", checkedDescriptor.WithCategory("C").GetUnavailableReason());
		Assert.AreEqual("Busy.", checkedDescriptor.WithDescription("D").GetUnavailableReason());
	}

	[TestMethod]
	public void WithAvailability_ANullCheck_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => s_rotate.WithAvailability(null!));

	[TestMethod]
	public void GetUnavailableReason_ACheckThatThrows_ReachesTheCaller()
	{
		CommandDescriptor broken = s_rotate.WithAvailability(() => throw new InvalidOperationException("The selection is gone."));
		Assert.ThrowsExactly<InvalidOperationException>(broken.GetUnavailableReason);
	}

	[TestMethod]
	public void Preset_CopiesTheAvailabilityCheckOfItsTarget()
	{
		string? reason = "No rooms are selected.";
		CommandDescriptor target = s_rotate.WithAvailability(() => reason);

		var preset = CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1));

		Assert.AreEqual("No rooms are selected.", preset.GetUnavailableReason());

		reason = null;

		Assert.IsNull(preset.GetUnavailableReason());
		Assert.IsNull(CommandDescriptor.Preset("rooms.plain", s_rotate, new TestCommands.RotateRoomsArguments(-1)).GetUnavailableReason());
	}

	[TestMethod]
	public void Preset_IsAPresetThatHasTheKindOfItsTargetAndNoDisplayText()
	{
		var preset = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsTrue(preset.IsPreset);
		Assert.AreEqual("rooms.rotateClockwise", preset.Id);
		Assert.AreEqual(s_rotate.Kind, preset.Kind);
		Assert.IsNull(preset.Title);
		Assert.IsFalse(s_rotate.IsPreset);
	}

	[TestMethod]
	public void PresetTargetId_IsTheIdOfTheTargetOfAPresetAndNullOtherwise()
	{
		var preset = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		Assert.AreEqual(s_rotate.Id, preset.PresetTargetId);
		Assert.AreEqual(s_rotate.Id, preset.WithTitle("Rotate clockwise").PresetTargetId, "A copy keeps the target.");
		Assert.IsNull(s_rotate.PresetTargetId);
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
		var clockwise = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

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

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Preset("view.again", reset, new TestCommands.RoomList([]))
		);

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
	public void Preset_ABadId_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => CommandDescriptor.Preset("rooms x", s_rotate, new TestCommands.RotateRoomsArguments(1)));

	[TestMethod]
	public void BindsWithoutArguments_IsFalseWhenAMemberIsRequiredWhateverItsType()
	{
		var required = CommandDescriptor.Create<TestCommands.NullableWithoutDefaultArguments, int>(
			"rooms.count",
			CommandKind.Action,
			(_, _, _) => Task.FromResult(1)
		);

		var requiredProperty = CommandDescriptor.Create<TestCommands.ClassArguments, int>(
			"rooms.title",
			CommandKind.Action,
			(_, _, _) => Task.FromResult(1)
		);

		Assert.IsFalse(s_rotate.BindsWithoutArguments);
		Assert.IsFalse(required.BindsWithoutArguments);
		Assert.IsFalse(requiredProperty.BindsWithoutArguments);
	}

	[TestMethod]
	public void BindsWithoutArguments_IsTrueForNoArgumentsForDefaultedArgumentsAndForAPreset()
	{
		CommandDescriptor none = TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1));
		var withoutResult = CommandDescriptor.CreateWithoutResult("view.close", CommandKind.Action, (_, _) => Task.CompletedTask);

		var defaulted = CommandDescriptor.Create<TestCommands.AllOptionalArguments, int>(
			"view.margin",
			CommandKind.Action,
			(_, _, _) => Task.FromResult(1)
		);

		var preset = CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsTrue(none.BindsWithoutArguments);
		Assert.IsTrue(withoutResult.BindsWithoutArguments);
		Assert.IsTrue(defaulted.BindsWithoutArguments);
		Assert.IsTrue(preset.BindsWithoutArguments);
	}

	[TestMethod]
	public void BindsWithoutArguments_SurvivesACopyWithATitleAndACategory()
	{
		Assert.IsFalse(s_rotate.WithTitle("Rotate").WithCategory("Rooms").BindsWithoutArguments);
		Assert.IsTrue(TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)).WithTitle("Reset").BindsWithoutArguments);
	}

	private static void AssertArgumentsTypeIsRefused<TArguments>()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			CommandDescriptor.Create<TArguments, int>("view.broken", CommandKind.Query, (_, _, _) => Task.FromResult(1))
		);

		Assert.Contains("JSON object", exception.Message);
	}

	[TestMethod]
	public async Task BindsWithoutArguments_AgreesWithWhetherARequestWithoutArgumentsBinds()
	{
		CommandDescriptor[] commands =
		[
			s_rotate,

			CommandDescriptor.Create<TestCommands.NullableWithoutDefaultArguments, int>(
				"rooms.count",
				CommandKind.Action,
				(_, _, _) => Task.FromResult(1)
			),

			CommandDescriptor.Create<TestCommands.AllOptionalArguments, int>("view.margin", CommandKind.Action, (_, _, _) => Task.FromResult(1)),
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1)),
			CommandDescriptor.Preset("rooms.rotateClockwise", s_rotate, new TestCommands.RotateRoomsArguments(-1)),
		];

		var runner = new CommandRunner(new CommandCatalog(commands));

		foreach (CommandDescriptor command in commands)
		{
			CommandRunResult result = await runner.RunAsync(new CommandRunRequest(command.Id));
			Assert.AreEqual(command.BindsWithoutArguments, result.Outcome != CommandRunOutcome.InvalidArguments, command.Id);
		}
	}
}
