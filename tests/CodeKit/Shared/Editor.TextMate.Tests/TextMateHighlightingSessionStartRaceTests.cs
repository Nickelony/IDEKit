using System.Diagnostics;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using static Nickelony.CodeKit.TextMate.Avalonia.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using static Nickelony.CodeKit.TextMate.Wpf.Tests.TextMateRunStyleTestHelpers;

namespace Nickelony.CodeKit.TextMate.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Starts a session on an empty document and replaces its text at once, many times over, because the tokenizer thread
/// reads the empty first line while the text arrives in only some of the runs.
/// </summary>
[STATestClass]
public sealed class TextMateHighlightingSessionStartRaceTests
{
	private const int Rounds = 100;

	private static readonly TimeSpan s_settleTimeout = TimeSpan.FromSeconds(2.0);

	[TestMethod]
	public void Start_OnAnEmptyDocumentThenReplaceTheText_TokenizesEveryLineEveryTime()
	{
		for (int round = 0; round < Rounds; round++)
		{
			var editor = new TextEditor { Document = new TextDocument() };
			var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

			try
			{
				editor.Document.Text = "local value = 1\nlocal other = 2";

				Assert.IsTrue(WaitUntilEveryLineHasTokens(session), $"A line stayed without its tokens in round {round}.");
			}
			finally
			{
				session.Dispose();
			}
		}
	}

	[TestMethod]
	public void Start_OnAnEmptyDocumentThenInsertTheText_TokenizesTheFirstLineEveryTime()
	{
		for (int round = 0; round < Rounds; round++)
		{
			var editor = new TextEditor { Document = new TextDocument() };
			var session = TextMateHighlightingSession.Start(editor.TextArea.TextView, CreateGrammar("lua"), new TextMateTokenTheme());

			try
			{
				editor.Document.Insert(0, "local value = 1");

				Assert.IsTrue(WaitUntilEveryLineHasTokens(session), $"The first line stayed without its tokens in round {round}.");
			}
			finally
			{
				session.Dispose();
			}
		}
	}

	// A line that the tokenizer never reaches again stays invalid or keeps the tokens of the empty text, so the wait is bounded.
	private static bool WaitUntilEveryLineHasTokens(TextMateHighlightingSession session)
	{
		var stopwatch = Stopwatch.StartNew();

		while (stopwatch.Elapsed < s_settleTimeout)
		{
			if (IsEveryLineTokenized(session))
				return true;

			Thread.Sleep(1);
		}

		return IsEveryLineTokenized(session);
	}

	// A line with text has more than the one token that the empty line gets.
	private static bool IsEveryLineTokenized(TextMateHighlightingSession session)
	{
		for (int i = 0; i < session.LineList.GetNumberOfLines(); i++)
		{
			if (session.Model.GetLineTokens(i) is not { Count: > 1 } || session.Model.IsLineInvalid(i))
				return false;
		}

		return true;
	}
}
