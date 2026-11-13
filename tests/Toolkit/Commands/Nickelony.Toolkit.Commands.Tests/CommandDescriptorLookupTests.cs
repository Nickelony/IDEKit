namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>Pins the members that decide how a command is found and offered: its former ids, search aliases, context title and single-run flag.</summary>
[TestClass]
public sealed class CommandDescriptorLookupTests
{
	private static CommandDescriptor Plain(string id = "view.reset") => TestCommands.Parameterless(id, (_, _) => Task.FromResult(1));

	[TestMethod]
	public void Create_CarriesNoFormerIdSearchAliasContextTitleOrSingleRun()
	{
		CommandDescriptor descriptor = Plain();

		Assert.IsEmpty(descriptor.FormerIds);
		Assert.IsEmpty(descriptor.SearchAliases);
		Assert.IsFalse(descriptor.IsSingleRun);
		Assert.IsNull(descriptor.GetContextTitle());
	}

	[TestMethod]
	public void WithFormerIds_ReturnsACopyThatKeepsEveryOtherMember()
	{
		CommandDescriptor original = Plain().WithTitle("Reset").WithCategory("View").WithChecked(() => true).WithAvailability(() => "Busy.");

		CommandDescriptor renamed = original.WithFormerIds("view.resetCamera", "camera.reset");

		Assert.IsEmpty(original.FormerIds);
		Assert.AreSequenceEqual(["view.resetCamera", "camera.reset"], renamed.FormerIds);
		Assert.AreEqual("Reset", renamed.Title);
		Assert.AreEqual("View", renamed.Category);
		Assert.IsTrue(renamed.GetIsChecked());
		Assert.AreEqual("Busy.", renamed.GetUnavailableReason());
	}

	[TestMethod]
	public void WithFormerIds_ReplacesTheEarlierList()
	{
		CommandDescriptor descriptor = Plain().WithFormerIds("a.one").WithFormerIds("b.two");
		Assert.AreSequenceEqual(["b.two"], descriptor.FormerIds);
	}

	[TestMethod]
	public void WithFormerIds_CopiesTheArray()
	{
		string[] ids = ["a.one"];

		CommandDescriptor descriptor = Plain().WithFormerIds(ids);

		ids[0] = "changed";

		Assert.AreSequenceEqual(["a.one"], descriptor.FormerIds);
	}

	[TestMethod]
	public void WithFormerIds_NullArray_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithFormerIds(null!));

	[TestMethod]
	[DataRow("")]
	[DataRow("has space")]
	[DataRow("line\nbreak")]
	public void WithFormerIds_AnIdThatIsNoValidId_Throws(string formerId)
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => Plain().WithFormerIds(formerId));
		Assert.AreEqual("formerIds", exception.ParamName);
	}

	[TestMethod]
	public void WithFormerIds_TheIdItself_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain("view.reset").WithFormerIds("view.reset"));

	[TestMethod]
	public void WithFormerIds_ARepeatedId_Throws() =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithFormerIds("a.one", "a.one"));

	[TestMethod]
	public void WithSearchAliases_ReturnsACopyAndDropsRepeatsThatDifferOnlyInCase()
	{
		CommandDescriptor original = Plain().WithTitle("Reset");

		CommandDescriptor aliased = original.WithSearchAliases("home view", "Home View", "recenter");

		Assert.IsEmpty(original.SearchAliases);
		Assert.AreSequenceEqual(["home view", "recenter"], aliased.SearchAliases);
		Assert.AreEqual("Reset", aliased.Title);
	}

	[TestMethod]
	public void WithSearchAliases_NullArray_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithSearchAliases(null!));

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow(null)]
	public void WithSearchAliases_AnEmptyAlias_Throws(string? alias) =>
		Assert.ThrowsExactly<ArgumentException>(() => Plain().WithSearchAliases("fine", alias!));

	[TestMethod]
	public void WithContextTitle_GetContextTitle_AsksTheFunctionEachTime()
	{
		bool pinned = false;

		CommandDescriptor descriptor = Plain().WithTitle("Pin tab").WithContextTitle(() => pinned ? "Unpin tab" : null);

		Assert.IsNull(descriptor.GetContextTitle());
		Assert.AreEqual("Pin tab", descriptor.Title);

		pinned = true;

		Assert.AreEqual("Unpin tab", descriptor.GetContextTitle());
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void GetContextTitle_AnEmptyAnswer_IsNull(string answer) =>
		Assert.IsNull(Plain().WithContextTitle(() => answer).GetContextTitle());

	[TestMethod]
	public void GetContextTitle_AFunctionThatThrows_ReachesTheCaller()
	{
		CommandDescriptor descriptor = Plain().WithContextTitle(() => throw new InvalidOperationException("No tab."));
		Assert.ThrowsExactly<InvalidOperationException>(() => descriptor.GetContextTitle());
	}

	[TestMethod]
	public void WithContextTitle_NullFunction_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => Plain().WithContextTitle(null!));

	[TestMethod]
	public void WithSingleRun_ReturnsACopyThatKeepsEveryOtherMember()
	{
		CommandDescriptor original = Plain().WithTitle("Build").WithFormerIds("old.build");

		CommandDescriptor single = original.WithSingleRun();

		Assert.IsFalse(original.IsSingleRun);
		Assert.IsTrue(single.IsSingleRun);
		Assert.AreEqual("Build", single.Title);
		Assert.AreSequenceEqual(["old.build"], single.FormerIds);
	}

	[TestMethod]
	public void Preset_DoesNotTakeTheFormerIdsTheSearchAliasesOrTheSingleRunOfItsTarget()
	{
		CommandDescriptor target = TestCommands
			.Rotate(() => [1])
			.WithFormerIds("rooms.turn")
			.WithSearchAliases("spin")
			.WithSingleRun();

		CommandDescriptor preset = CommandDescriptor.Preset("rooms.rotateClockwise", target, new TestCommands.RotateRoomsArguments(-1));

		Assert.IsEmpty(preset.FormerIds);
		Assert.IsEmpty(preset.SearchAliases);
		Assert.IsFalse(preset.IsSingleRun);
	}
}
