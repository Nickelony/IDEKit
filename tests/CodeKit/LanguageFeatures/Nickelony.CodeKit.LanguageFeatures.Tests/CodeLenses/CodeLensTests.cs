using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class CodeLensTests
{
	[TestMethod]
	public void Constructor_StoresTheRangeTheTitleAndTheCommand()
	{
		var command = new CodeActionCommand("3 references", "show.references");
		var lens = new CodeLens(new TextRange(4, 0), "3 references", command);

		Assert.AreEqual(new TextRange(4, 0), lens.Range);
		Assert.AreEqual("3 references", lens.Title);
		Assert.AreSame(command, lens.Command);
		Assert.IsNull(lens.Data);
	}

	[TestMethod]
	public void Constructor_AllowsAnEmptyRange_AndALensWithoutTextOrCommand()
	{
		var lens = new CodeLens(new TextRange(3, 0));

		Assert.IsTrue(lens.Range.IsEmpty);
		Assert.IsNull(lens.Title);
		Assert.IsNull(lens.Command);
	}

	[TestMethod]
	[DataRow("  Run  ", "Run")]
	[DataRow("   ", null)]
	[DataRow("", null)]
	[DataRow(null, null)]
	public void Title_IsTrimmedAndABlankOneIsAbsent(string? title, string? expected) =>
		Assert.AreEqual(expected, new CodeLens(new TextRange(0, 0), title).Title);

	[TestMethod]
	public void Title_WhenNoTextIsGiven_IsTheTitleOfTheCommand()
	{
		var command = new CodeActionCommand("3 references", "show.references");

		Assert.AreEqual("3 references", new CodeLens(new TextRange(4, 0), command: command).Title);
		Assert.AreEqual("3 references", new CodeLens(new TextRange(4, 0), "   ", command).Title);
	}

	[TestMethod]
	public void Title_AGivenTextWinsOverTheTitleOfTheCommand()
	{
		var command = new CodeActionCommand("Show references", "show.references");

		Assert.AreEqual("3 references", new CodeLens(new TextRange(4, 0), "3 references", command).Title);
	}

	[TestMethod]
	public void Title_TheTitleOfTheCommandIsTrimmed_AsAGivenOneIs()
	{
		var command = new CodeActionCommand("  Show  ", "show.references");

		Assert.AreEqual("Show", new CodeLens(new TextRange(4, 0), command: command).Title);
		Assert.AreEqual("  Show  ", command.Title);
	}

	[TestMethod]
	public void Title_ALensWithNeitherATitleNorACommand_AwaitsItsResolution()
	{
		Assert.IsNull(new CodeLens(new TextRange(4, 0), title: " ").Title);
		Assert.IsNull(new CodeLens(new TextRange(4, 0), command: null).Title);
	}

	[TestMethod]
	public void Instances_UseReferenceEquality() => Assert.AreNotEqual(new CodeLens(new TextRange(0, 0)), new CodeLens(new TextRange(0, 0)));

	[TestMethod]
	public void Request_RejectsAMissingArgument()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new CodeLensRequest(null!, "text"));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new CodeLensRequest(documentUri, null!));
		Assert.AreEqual("text", new CodeLensRequest(documentUri, "text").DocumentText);
	}
}
