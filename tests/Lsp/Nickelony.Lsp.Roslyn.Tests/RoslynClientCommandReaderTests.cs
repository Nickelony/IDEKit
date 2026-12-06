using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Roslyn.Tests;

[TestClass]
public sealed class RoslynClientCommandReaderTests
{
	private static readonly DocumentUri s_document = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "Probe.cs"));

	private static CodeActionCommand Command(string name, params object?[] arguments) => new("1 reference", name, arguments);

	private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);

	private static CodeActionCommand PeekCommand(string uri, int line, int character) =>
		Command(RoslynClientCommandReader.PeekReferencesCommandName, Element(uri), Element(new { line, character }));

	[TestMethod]
	public void TryReadPeekReferences_ReadsTheDocumentAndThePositionOfTheDeclaration_FromTheArgumentsTheServerSends()
	{
		CodeActionCommand command = PeekCommand(s_document.ToString(), line: 2, character: 16);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri, out TextPosition position));
		Assert.AreEqual(s_document, documentUri);
		Assert.AreEqual(new TextPosition(2, 16), position);
	}

	[TestMethod]
	public void TryReadPeekReferences_ACommandOfAnotherName_IsNotOne()
	{
		CodeActionCommand command = Command(
			"roslyn.client.completionComplexEdit",
			Element(s_document.ToString()),
			Element(new { line = 2, character = 16 })
		);

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri, out TextPosition position));
		Assert.IsNull(documentUri);
		Assert.AreEqual(default, position);
	}

	[TestMethod]
	public void TryReadPeekReferences_ArgumentsOtherThanTheDocumentAndThePosition_AreNotRead()
	{
		const FileUriAuthorityPolicy Authority = FileUriAuthorityPolicy.LocalOnly;

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(Command(RoslynClientCommandReader.PeekReferencesCommandName), Authority, out _, out _));

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, Element(s_document.ToString())),
				Authority,
				out _,
				out _
			)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, Element(7), Element(new { line = 1, character = 2 })),
				Authority,
				out _,
				out _
			)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, Element(s_document.ToString()), Element(new { line = "1", character = 2 })),
				Authority,
				out _,
				out _
			)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, s_document.ToString(), new TextPosition(1, 2)),
				Authority,
				out _,
				out _
			)
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("not a uri")]
	public void TryReadPeekReferences_ADocumentThatIsNoUri_IsNotRead(string text)
	{
		CodeActionCommand command = PeekCommand(text, line: 2, character: 16);

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri, out TextPosition position));
		Assert.IsNull(documentUri);
		Assert.AreEqual(default, position);
	}

	[TestMethod]
	public void TryReadPeekReferences_ADocumentOfAnotherMachine_IsReadOnlyWhereTheAuthorityPolicyAllowsIt()
	{
		CodeActionCommand command = PeekCommand("file://server/share/Probe.cs", line: 1, character: 4);

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? refused, out _));
		Assert.IsNull(refused);

		// A remote authority becomes a UNC path only on Windows, so another platform refuses it under either policy.
		bool read = RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? documentUri, out TextPosition position);

		Assert.AreEqual(OperatingSystem.IsWindows(), read);

		if (read)
		{
			Assert.IsNotNull(documentUri);
			Assert.AreEqual(new TextPosition(1, 4), position);
		}
	}

	[TestMethod]
	public void TryReadPeekReferences_ANullCommand_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynClientCommandReader.TryReadPeekReferences(null!, FileUriAuthorityPolicy.LocalOnly, out _, out TextPosition _));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynClientCommandReader.TryReadPeekReferences(null!, "text", FileUriAuthorityPolicy.LocalOnly, out _, out int _));
	}

	[TestMethod]
	public void TryReadPeekReferences_WithTheText_ReadsTheOffsetOfTheDeclaration()
	{
		const string text = "class A\r\n{\r\n    void Helper() { }\r\n}";

		// Line 2 is the third line of the text, and the declaration starts at its fifth character.
		CodeActionCommand command = PeekCommand(s_document.ToString(), line: 2, character: 9);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri, out int offset));
		Assert.AreEqual(s_document, documentUri);
		Assert.AreEqual(text.IndexOf("Helper", StringComparison.Ordinal), offset);
	}

	[TestMethod]
	[DataRow('\u0085')]
	[DataRow('\u2028')]
	[DataRow('\u2029')]
	public void TryReadPeekReferences_WithTheText_CountsTheLinesTheWayTheRoslynServerDoes(char terminator)
	{
		// The server ends a line at this character, so it numbers the declaration on line 2, while a text that ends lines at line feeds only
		// reads the same position as line 1.
		string text = $"class A{terminator}{{{terminator}    void Helper() {{ }}{terminator}}}";

		CodeActionCommand command = PeekCommand(s_document.ToString(), line: 2, character: 9);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, text, FileUriAuthorityPolicy.LocalOnly, out _, out int offset));
		Assert.AreEqual(text.IndexOf("Helper", StringComparison.Ordinal), offset);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, FileUriAuthorityPolicy.LocalOnly, out _, out TextPosition position));
		Assert.AreEqual(new TextPosition(2, 9), position, "The raw position stays in the numbering of the server.");
	}

	[TestMethod]
	public void TryReadPeekReferences_WithTheText_ClampsAPositionBeyondTheTextToItsEnd()
	{
		CodeActionCommand command = PeekCommand(s_document.ToString(), line: 40, character: 5);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, "one\ntwo", FileUriAuthorityPolicy.LocalOnly, out _, out int offset));
		Assert.AreEqual("one\ntwo".Length, offset);
	}

	[TestMethod]
	public void TryReadPeekReferences_WithTheText_ACommandOfAnotherNameOrANullText_IsRefusedOrThrows()
	{
		CodeActionCommand other = Command("roslyn.client.completionComplexEdit", Element(s_document.ToString()), Element(new { line = 0, character = 0 }));

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(other, "text", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? documentUri, out int offset));
		Assert.IsNull(documentUri);
		Assert.AreEqual(0, offset);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			RoslynClientCommandReader.TryReadPeekReferences(PeekCommand(s_document.ToString(), 0, 0), null!, FileUriAuthorityPolicy.LocalOnly, out _, out int _)
		);
	}
}
