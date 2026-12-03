namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class EnterActionTests
{
	[TestMethod]
	public void Default_KeepsTheIndentationAndAppendsNothing()
	{
		EnterAction action = default;

		Assert.AreEqual(EnterActionKind.None, action.Kind);
		Assert.IsNull(action.AppendText);
		Assert.AreEqual(EnterAction.None, action);
	}

	[TestMethod]
	public void AWithExpression_SetsTheTextAndKeepsTheKindOfThePreset()
	{
		EnterAction action = EnterAction.IndentOutdent with { AppendText = "// " };

		Assert.AreEqual(EnterActionKind.IndentOutdent, action.Kind);
		Assert.AreEqual("// ", action.AppendText);
	}

	[TestMethod]
	public void Factories_CarryTheirKindAndNoText()
	{
		Assert.AreEqual(new EnterAction { Kind = EnterActionKind.Indent }, EnterAction.Indent);
		Assert.AreEqual(new EnterAction { Kind = EnterActionKind.Outdent }, EnterAction.Outdent);
		Assert.AreEqual(new EnterAction { Kind = EnterActionKind.IndentOutdent }, EnterAction.IndentOutdent);
		Assert.AreEqual(new EnterAction { Kind = EnterActionKind.LeaveUnchanged }, EnterAction.LeaveUnchanged);
	}

	[TestMethod]
	[DataRow(EnterActionKind.None, "  ", "  ", DisplayName = "None")]
	[DataRow(EnterActionKind.Indent, "  ", "      ", DisplayName = "Indent")]
	[DataRow(EnterActionKind.IndentOutdent, "  ", "      ", DisplayName = "IndentOutdentIndentsTheNewLine")]
	[DataRow(EnterActionKind.Outdent, "      ", "  ", DisplayName = "Outdent")]
	[DataRow(EnterActionKind.Outdent, "", "", DisplayName = "OutdentFromColumnZero")]
	public void ApplyEnterIndent_ReturnsTheIndentationOfTheNewLine(EnterActionKind kind, string previous, string expected) =>
		Assert.AreEqual(expected, IndentationOperations.ApplyEnterIndent(previous, "    ", kind));

	[TestMethod]
	public void ApplyEnterIndent_TabUnit_AddsAndRemovesOneTab()
	{
		Assert.AreEqual("\t\t", IndentationOperations.ApplyEnterIndent("\t", "\t", EnterActionKind.Indent));
		Assert.AreEqual("\t", IndentationOperations.ApplyEnterIndent("\t\t", "\t", EnterActionKind.Outdent));
	}

	[TestMethod]
	public void ApplyEnterIndent_UndefinedKind_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.ApplyEnterIndent("", "    ", (EnterActionKind)99));

	[TestMethod]
	public void ApplyEnterIndent_LeaveUnchanged_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IndentationOperations.ApplyEnterIndent("  ", "    ", EnterActionKind.LeaveUnchanged));

	[TestMethod]
	public void ApplyEnterIndent_NullArgument_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationOperations.ApplyEnterIndent(null!, "    ", EnterActionKind.None));
		Assert.ThrowsExactly<ArgumentNullException>(() => IndentationOperations.ApplyEnterIndent("", null!, EnterActionKind.None));
	}
}
