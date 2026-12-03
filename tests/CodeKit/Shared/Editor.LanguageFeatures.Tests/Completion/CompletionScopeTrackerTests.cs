using System.Text;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[TestClass]
public sealed class CompletionScopeTrackerTests
{
	private static readonly CommentSyntax s_lua = new(
		"--",
		new BlockCommentSyntax("--[[", "]]", allowNesting: true),
		StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted | StringLiteralStyles.LongBracketQuoted
	);

	[TestMethod]
	[DataRow("local name = pri", CompletionScopeKinds.Code)]
	[DataRow("-- a comment pri", CompletionScopeKinds.Comment)]
	[DataRow("print(\"a string pri", CompletionScopeKinds.StringLiteral)]
	[DataRow("--[[ a block comment\nover two lines pri", CompletionScopeKinds.Comment)]
	[DataRow("--[[ a closed block comment ]]\nlocal name = pri", CompletionScopeKinds.Code)]
	[DataRow("local text = [[a long string\nover two lines pri", CompletionScopeKinds.StringLiteral)]
	[DataRow("local text = [[a long string]] -- and a comment\nlocal name = pri", CompletionScopeKinds.Code)]
	public void GetScopeAt_TheEndOfTheText_TellsTheScope(string text, CompletionScopeKinds expected)
	{
		using CompletionScopeTracker tracker = CreateLua(text, out TextDocument document);
		Assert.AreEqual(expected, tracker.GetScopeAt(document.TextLength));
	}

	[TestMethod]
	public void GetScopeAt_ABlockCommentOpenedFarAbove_IsKnownOnTheLastLine()
	{
		var text = new StringBuilder("--[[ opened here\n");

		for (int line = 0; line < 2000; line++)
			text.Append("still inside the comment\n");

		using CompletionScopeTracker tracker = CreateLua(text + "pri", out TextDocument document);

		Assert.AreEqual(CompletionScopeKinds.Comment, tracker.GetScopeAt(document.TextLength));
	}

	[TestMethod]
	public void GetScopeAt_AfterALongBlockCommentCloses_IsCode()
	{
		var text = new StringBuilder("--[[ opened here\n");

		for (int line = 0; line < 2000; line++)
			text.Append("still inside the comment\n");

		using CompletionScopeTracker tracker = CreateLua(text + "]]\nlocal name = pri", out TextDocument document);

		Assert.AreEqual(CompletionScopeKinds.Code, tracker.GetScopeAt(document.TextLength));
	}

	[TestMethod]
	public void GetScopeAt_AfterAnEditOpensACommentAbove_FollowsTheEdit()
	{
		using CompletionScopeTracker tracker = CreateLua("local a = 1\nlocal b = 2\nlocal name = pri", out TextDocument document);

		Assert.AreEqual(CompletionScopeKinds.Code, tracker.GetScopeAt(document.TextLength));

		document.Insert(0, "--[[ ");

		Assert.AreEqual(CompletionScopeKinds.Comment, tracker.GetScopeAt(document.TextLength));
	}

	[TestMethod]
	public void Constructor_NullDocument_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new CompletionScopeTracker(null!, s_lua));

	private static CompletionScopeTracker CreateLua(string text, out TextDocument document)
	{
		document = new TextDocument(text);
		return new CompletionScopeTracker(document, s_lua);
	}
}
