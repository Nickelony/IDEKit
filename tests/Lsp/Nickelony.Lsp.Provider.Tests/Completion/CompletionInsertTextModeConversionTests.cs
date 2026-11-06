using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class CompletionInsertTextModeConversionTests
{
	private static readonly (Protocol.InsertTextMode Protocol, CompletionInsertTextMode Model)[] s_pairs =
	[
		(Protocol.InsertTextMode.AsIs, CompletionInsertTextMode.AsIs),
		(Protocol.InsertTextMode.AdjustIndentation, CompletionInsertTextMode.AdjustIndentation),
	];

	[TestMethod]
	public void FromProtocol_MapsEveryMemberOfBothEnums()
	{
		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Protocol)],
			actual: Enum.GetValues<Protocol.InsertTextMode>(),
			order: SequenceOrder.InAnyOrder,
			message: "A protocol member without a row is unmapped."
		);

		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Model)],
			actual: Enum.GetValues<CompletionInsertTextMode>(),
			order: SequenceOrder.InAnyOrder,
			message: "A model member without a row is never produced."
		);

		foreach ((Protocol.InsertTextMode protocol, CompletionInsertTextMode model) in s_pairs)
			Assert.AreEqual(model, CompletionInsertTextModeConversion.FromProtocol(protocol), $"{protocol} must map to {model}.");
	}

	[TestMethod]
	public void FromProtocol_OmittedMode_ReadsAsAdjustIndentation() =>
		Assert.AreEqual(CompletionInsertTextMode.AdjustIndentation, CompletionInsertTextModeConversion.FromProtocol(null));

	[TestMethod]
	public void FromProtocol_UndefinedValue_ReadsAsAdjustIndentation() =>
		Assert.AreEqual(CompletionInsertTextMode.AdjustIndentation, CompletionInsertTextModeConversion.FromProtocol((Protocol.InsertTextMode)99));
}
