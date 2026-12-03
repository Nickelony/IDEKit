using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn.Tests;

[TestClass]
public sealed class RoslynClientCommandReaderTests
{
	private static CodeActionCommand Command(string name, params object?[] arguments) => new("1 reference", name, arguments);

	private static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);

	[TestMethod]
	public void TryReadPeekReferences_ReadsThePositionOfTheDeclaration_FromTheArgumentsTheServerSends()
	{
		CodeActionCommand command = Command(
			RoslynClientCommandReader.PeekReferencesCommandName,
			Element("file:///C:/work/Probe.cs"),
			Element(new { line = 2, character = 16 })
		);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, out string? documentUri, out TextPosition position));
		Assert.AreEqual("file:///C:/work/Probe.cs", documentUri);
		Assert.AreEqual(new TextPosition(2, 16), position);
	}

	[TestMethod]
	public void TryReadPeekReferences_ACommandOfAnotherName_IsNotOne()
	{
		CodeActionCommand command = Command(
			"roslyn.client.completionComplexEdit",
			Element("file:///C:/work/Probe.cs"),
			Element(new { line = 2, character = 16 })
		);

		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(command, out string? documentUri, out TextPosition position));
		Assert.IsNull(documentUri);
		Assert.AreEqual(default, position);
	}

	[TestMethod]
	public void TryReadPeekReferences_ArgumentsOtherThanTheDocumentAndThePosition_AreNotRead()
	{
		Assert.IsFalse(RoslynClientCommandReader.TryReadPeekReferences(Command(RoslynClientCommandReader.PeekReferencesCommandName), out _, out _));

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(Command(RoslynClientCommandReader.PeekReferencesCommandName, Element("file:///x.cs")), out _, out _)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, Element(7), Element(new { line = 1, character = 2 })),
				out _,
				out _
			)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, Element("file:///x.cs"), Element(new { line = "1", character = 2 })),
				out _,
				out _
			)
		);

		Assert.IsFalse(
			RoslynClientCommandReader.TryReadPeekReferences(
				Command(RoslynClientCommandReader.PeekReferencesCommandName, "file:///x.cs", new TextPosition(1, 2)),
				out _,
				out _
			)
		);
	}

	[TestMethod]
	public void TryReadPeekReferences_ANullCommand_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynClientCommandReader.TryReadPeekReferences(null!, out _, out _));
}
