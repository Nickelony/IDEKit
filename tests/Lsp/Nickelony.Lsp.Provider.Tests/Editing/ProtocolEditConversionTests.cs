using Nickelony.CodeKit.Text.Editing;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how a host converts an LSP position, range and text edit to the text model
/// and back through the public helpers.
/// </summary>
[TestClass]
public sealed class ProtocolEditConversionTests
{
	private const string Text = "let total = 1;\nlet count = 2;\n";

	private static readonly TextLineMap s_lines = TextLineMap.Build(Text);

	private static TextEditPayload Edit(int startLine, int startCharacter, int endLine, int endCharacter, string? newText) =>
		new(new RangePayload(new PositionPayload(startLine, startCharacter), new PositionPayload(endLine, endCharacter)), newText);

	[TestMethod]
	public void APosition_ConvertsToTheTextModelAndBack()
	{
		Assert.IsTrue(ProtocolPositionConversion.TryGetTextPosition(new PositionPayload(1, 4), out TextPosition position));
		Assert.AreEqual(new TextPosition(1, 4), position);
		Assert.AreEqual(new PositionPayload(1, 4), ProtocolPositionConversion.ToProtocolPosition(position));
	}

	[TestMethod]
	public void ARange_ConvertsToOffsetsOfTheDocumentAndBack()
	{
		var range = new RangePayload(new PositionPayload(1, 4), new PositionPayload(1, 9));

		Assert.IsTrue(ProtocolRangeConversion.TryGetOffsetRange(range, s_lines, out TextRange offsets));
		Assert.AreEqual("count", Text.Substring(offsets.Offset, offsets.Length));
		Assert.AreEqual(range, ProtocolRangeConversion.ToProtocolRange(offsets, s_lines));
	}

	[TestMethod]
	public void AnEdit_ConvertsToAnEditOfLinesAndCharactersAndBack()
	{
		TextEditPayload payload = Edit(startLine: 0, startCharacter: 4, endLine: 0, endCharacter: 9, newText: "sum");

		Assert.IsTrue(ProtocolEditConversion.TryGetTextEdit(payload, out TextEdit? edit));
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 4), new TextPosition(0, 9)), edit.Range);
		Assert.AreEqual("sum", edit.NewText);
		Assert.AreEqual(payload, ProtocolEditConversion.ToProtocolEdit(edit));
	}

	[TestMethod]
	public void AnEdit_ConvertsToAnEditOfOffsetsAndBack()
	{
		TextEditPayload payload = Edit(startLine: 1, startCharacter: 4, endLine: 1, endCharacter: 9, newText: "n");

		Assert.IsTrue(ProtocolEditConversion.TryGetIncrementalEdit(payload, s_lines, out TextIncrementalEdit edit));
		Assert.AreEqual("count", Text.Substring(edit.Range.Offset, edit.Range.Length));
		Assert.AreEqual("n", edit.NewText);
		Assert.AreEqual(payload, ProtocolEditConversion.ToProtocolEdit(edit, s_lines));
	}

	[TestMethod]
	public void AnEditWithoutARangeOrText_IsRefusedInsteadOfBecomingARealEdit()
	{
		Assert.IsFalse(
			ProtocolEditConversion.TryGetTextEdit(Edit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, newText: null), out _)
		);

		Assert.IsFalse(ProtocolEditConversion.TryGetTextEdit(new TextEditPayload(null, "x"), out _));

		Assert.IsFalse(
			ProtocolEditConversion.TryGetIncrementalEdit(
				Edit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, newText: null),
				s_lines,
				out _
			)
		);

		Assert.IsFalse(ProtocolEditConversion.TryGetIncrementalEdit(new TextEditPayload(null, "x"), s_lines, out _));
	}

	[TestMethod]
	public void AnEditWithAnInvertedRange_IsRefused()
	{
		Assert.IsFalse(
			ProtocolEditConversion.TryGetTextEdit(Edit(startLine: 1, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x"), out _)
		);

		Assert.IsFalse(
			ProtocolEditConversion.TryGetIncrementalEdit(
				Edit(startLine: 1, startCharacter: 0, endLine: 0, endCharacter: 0, newText: "x"),
				s_lines,
				out _
			)
		);
	}

	[TestMethod]
	public void AnEditThatReachesPastTheDocument_IsClampedToItWhenItAddressesOffsets()
	{
		Assert.IsTrue(
			ProtocolEditConversion.TryGetIncrementalEdit(
				Edit(startLine: 1, startCharacter: 4, endLine: 9, endCharacter: 9, newText: "x"),
				s_lines,
				out TextIncrementalEdit edit
			)
		);

		Assert.AreEqual(Text.Length, edit.Range.EndOffset);
	}

	[TestMethod]
	public void ANullLineMapOrEdit_Throws()
	{
		var range = new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1));

		Assert.ThrowsExactly<ArgumentNullException>(() => ProtocolRangeConversion.TryGetOffsetRange(range, null!, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => ProtocolRangeConversion.ToProtocolRange(new TextRange(0, 1), null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			ProtocolEditConversion.TryGetIncrementalEdit(
				Edit(startLine: 0, startCharacter: 0, endLine: 0, endCharacter: 1, newText: "x"),
				null!,
				out _
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			ProtocolEditConversion.ToProtocolEdit(new TextIncrementalEdit(new TextRange(0, 1), "x"), null!)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => ProtocolEditConversion.ToProtocolEdit((CodeKit.LanguageFeatures.Editing.TextEdit)null!));
	}
}
