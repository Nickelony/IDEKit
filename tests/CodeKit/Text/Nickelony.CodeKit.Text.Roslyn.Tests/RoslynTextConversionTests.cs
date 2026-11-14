using Microsoft.CodeAnalysis.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.CodeKit.Text.Roslyn;
using RoslynTextChange = Microsoft.CodeAnalysis.Text.TextChange;

namespace Nickelony.CodeKit.Text.Roslyn.Tests;

[TestClass]
public sealed class RoslynTextConversionTests
{
	// A next-line character ends a line for Roslyn, and a host that counts only the line feed, the carriage return and their pair does not.
	private const string TextWithANextLine = "one\u0085two\nthree";

	[TestMethod]
	public void ASpan_ConvertsToTheRangeOfTheSameOffsetsAndBack()
	{
		var span = new TextSpan(4, 3);

		TextRange range = RoslynTextConversion.ToTextRange(span);

		Assert.AreEqual(new TextRange(4, 3), range);
		Assert.AreEqual(span, RoslynTextConversion.ToTextSpan(range));
	}

	[TestMethod]
	public void AChange_ConvertsToTheEditOfTheSameSpanAndBack()
	{
		var change = new RoslynTextChange(new TextSpan(2, 5), "abc");

		TextIncrementalEdit edit = RoslynTextConversion.ToTextEdit(change);

		Assert.AreEqual(new TextIncrementalEdit(new TextRange(2, 5), "abc"), edit);
		Assert.AreEqual(change, RoslynTextConversion.ToTextChange(edit));
	}

	[TestMethod]
	public void ADefaultChangeOrEdit_ConvertsWithEmptyText()
	{
		// A default change and a default edit carry no text, which both conversions read as the empty text of a deletion.
		TextIncrementalEdit edit = RoslynTextConversion.ToTextEdit(default);

		Assert.AreEqual(string.Empty, edit.NewText);
		Assert.AreEqual(string.Empty, RoslynTextConversion.ToTextChange(default).NewText);
	}

	[TestMethod]
	public void ALinePosition_ConvertsToThePositionOfTheSameOffsetInTheHostsNumbering()
	{
		SourceText source = SourceText.From(TextWithANextLine);
		TextLineMap hostLines = TextLineMap.Build(TextWithANextLine);

		// Roslyn numbers "two" as line 1, and the host, which counts one line break fewer, numbers it as line 0.
		var roslynPosition = new LinePosition(1, 2);
		TextPosition hostPosition = RoslynTextConversion.ToTextPosition(roslynPosition, source, hostLines);

		Assert.AreEqual(new TextPosition(0, 6), hostPosition);
		Assert.AreEqual(roslynPosition, RoslynTextConversion.ToLinePosition(hostPosition, hostLines, source));
	}

	[TestMethod]
	public void ALinePositionSpan_ConvertsToTheRangeOfTheSameOffsetsInTheHostsNumbering()
	{
		SourceText source = SourceText.From(TextWithANextLine);
		TextLineMap hostLines = TextLineMap.Build(TextWithANextLine);

		var roslynSpan = new LinePositionSpan(new LinePosition(1, 0), new LinePosition(2, 2));
		TextPositionRange hostRange = RoslynTextConversion.ToTextPositionRange(roslynSpan, source, hostLines);

		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 4), new TextPosition(1, 2)), hostRange);
		Assert.AreEqual(roslynSpan, RoslynTextConversion.ToLinePositionSpan(hostRange, hostLines, source));
	}

	[TestMethod]
	public void ALinePositionOutsideTheText_ThrowsAsRoslynDoes()
	{
		SourceText source = SourceText.From("one");
		TextLineMap hostLines = TextLineMap.Build("one");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RoslynTextConversion.ToTextPosition(new LinePosition(5, 0), source, hostLines));
	}

	[TestMethod]
	[DataRow(0, 5)]
	[DataRow(1, 50)]
	[DataRow(0, 4)]
	public void ACharacterPastTheEndOfItsLine_Throws(int line, int character)
	{
		const string text = "one\ntwo";

		SourceText source = SourceText.From(text);
		TextLineMap hostLines = TextLineMap.Build(text);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RoslynTextConversion.ToTextPosition(new LinePosition(line, character), source, hostLines));

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			RoslynTextConversion.ToTextPositionRange(new LinePositionSpan(new LinePosition(0, 0), new LinePosition(line, character)), source, hostLines)
		);
	}

	[TestMethod]
	[DataRow("one\ntwo", 0, 3, 0, 3)]
	[DataRow("one\ntwo", 1, 3, 1, 3)]
	[DataRow("one\r\ntwo", 0, 4, 0, 3)]
	[DataRow("one\ntwo\n", 2, 0, 2, 0)]
	public void TheEndOfALine_ConvertsAndAPositionInsideItsBreakConverts(string text, int line, int character, int expectedLine, int expectedCharacter)
	{
		SourceText source = SourceText.From(text);
		TextLineMap hostLines = TextLineMap.Build(text);

		TextPosition position = RoslynTextConversion.ToTextPosition(new LinePosition(line, character), source, hostLines);

		Assert.AreEqual(new TextPosition(expectedLine, expectedCharacter), position);
	}

	[TestMethod]
	public void ANullSourceOrLineMap_Throws()
	{
		SourceText source = SourceText.From("one");
		TextLineMap hostLines = TextLineMap.Build("one");

		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToTextPosition(default, null!, hostLines));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToTextPosition(default, source, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToLinePosition(default, null!, source));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToLinePosition(default, hostLines, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToTextPositionRange(default, null!, hostLines));
		Assert.ThrowsExactly<ArgumentNullException>(() => RoslynTextConversion.ToLinePositionSpan(default, hostLines, null!));
	}
}
