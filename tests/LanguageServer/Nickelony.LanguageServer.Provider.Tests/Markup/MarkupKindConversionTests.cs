namespace Nickelony.LanguageServer.Provider.Tests;

[TestClass]
public sealed class MarkupKindConversionTests
{
	private static readonly (Protocol.MarkupKind Protocol, MarkupKind Model)[] s_pairs =
	[
		(Protocol.MarkupKind.PlainText, MarkupKind.PlainText),
		(Protocol.MarkupKind.Markdown, MarkupKind.Markdown),
	];

	[TestMethod]
	public void FromProtocol_MapsEveryMemberOfBothEnums()
	{
		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Protocol)],
			actual: Enum.GetValues<Protocol.MarkupKind>(),
			order: Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder,
			message: "A protocol member without a row is unmapped."
		);

		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Model)],
			actual: Enum.GetValues<MarkupKind>(),
			order: Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder,
			message: "A model member without a row is never produced."
		);

		foreach ((Protocol.MarkupKind protocol, MarkupKind model) in s_pairs)
			Assert.AreEqual(model, MarkupKindConversion.FromProtocol(protocol), $"{protocol} must map to {model}.");
	}

	[TestMethod]
	public void ToProtocol_MapsEveryMemberOfTheModel()
	{
		foreach ((Protocol.MarkupKind protocol, MarkupKind model) in s_pairs)
			Assert.AreEqual(protocol, MarkupKindConversion.ToProtocol(model), $"{model} must map to {protocol}.");
	}

	[TestMethod]
	public void ToProtocol_UndefinedValue_ReadsAsPlainText() =>
		Assert.AreEqual(Protocol.MarkupKind.PlainText, MarkupKindConversion.ToProtocol((MarkupKind)99));

	[TestMethod]
	public void FromProtocol_UndefinedValue_ReadsAsPlainText() =>
		Assert.AreEqual(MarkupKind.PlainText, MarkupKindConversion.FromProtocol((Protocol.MarkupKind)99));
}
