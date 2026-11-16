using Nickelony.CodeKit.Markdown;
using Nickelony.CodeKit.Markdown.Transcripts;
using Nickelony.Toolkit.Commands;

namespace Nickelony.Samples;

/// <summary>
/// Streams a scripted answer into a chat transcript, so the sample shows how the transcript view behaves
/// while an answer grows.
/// </summary>
/// <remarks>
/// No model is called. The script is a fixed Markdown answer that arrives in small chunks
/// with a pause between them, asks to run a tool that the person approves or denies, and goes on with the decision.
/// Stopping the answer cancels the script and keeps the text that arrived.
/// </remarks>
internal sealed class SampleChat : IDisposable
{
	private const string Question = "What does the sample do with the file I have open?";

	private static readonly string[] s_beforeTool =
	[
		"The sample reads **three things** of the open file and shows them in the panels:\n\n",
		"1. the *selection* and the caret\n2. the *diagnostics* of the language session\n3. the *outline* of the symbols\n\n",
		"To print a greeting from a script, add this function to `sample.lua`:\n\n",
		"```lua\nlocal function greet(name)\n  return \"hello \" .. name\nend\n\nprint(greet(\"world\"))\n```\n\n",
		"I want to read the file once more before I say how it ends.\n\n",
	];

	private static readonly string[] s_afterApproval =
	[
		"I read it: the file has no more than a handful of lines, and the function above fits its style.\n\n",
		"## Summary\n\n- the answer is Markdown that streams\n- a closed block never renders again\n- a code block offers copy, insert and propose\n",
	];

	private static readonly string[] s_afterDenial =
	[
		"Understood, I will not read the file again.\n\n",
		"## Summary\n\n- the answer stops where it is\n- the tool did not run\n",
	];

	private readonly SampleTabs _tabs;
	private readonly SampleReviews _reviews;
	private readonly SampleStatusBar _statusBar;

	private CancellationTokenSource? _cancellation;

	/// <param name="tabs">Holds the document that a code block is inserted into.</param>
	/// <param name="reviews">Reviews a code block as a change to the active document.</param>
	/// <param name="statusBar">Receives what an action on a code block did.</param>
	internal SampleChat(SampleTabs tabs, SampleReviews reviews, SampleStatusBar statusBar)
	{
		_tabs = tabs;
		_reviews = reviews;
		_statusBar = statusBar;

		Hooks = new ChatCodeBlockHooks { Insert = InsertAtCaret, Propose = block => _ = ProposeAsync(block) };
		Transcript.CancelRequested += (_, _) => _cancellation?.Cancel();
	}

	/// <summary>Raised on the UI thread when a scripted answer starts, so the window shows the transcript.</summary>
	internal event EventHandler? Started;

	/// <summary>The conversation that the panel shows.</summary>
	internal ChatTranscript Transcript { get; } = new();

	/// <summary>
	/// The actions of a code block: it inserts at the caret of the active document and proposes itself as a change.
	/// </summary>
	internal ChatCodeBlockHooks Hooks { get; }

	/// <summary>Whether a scripted answer streams now.</summary>
	internal bool IsStreaming => _cancellation is not null;

	/// <summary>The Markdown theme of the sample, widened so an answer fills the panel.</summary>
	internal static MarkdownRenderTheme ThemeFor(SampleTheme theme)
	{
		return theme.MarkdownTheme with { MaxWidth = double.PositiveInfinity, MaxHeight = double.PositiveInfinity, MaxVisibleCodeBlockLines = 40 };
	}

	/// <summary>Starts the scripted answer unless one streams, and returns at once.</summary>
	internal void Start()
	{
		if (IsStreaming)
		{
			_statusBar.Report("An answer is already streaming");
			return;
		}

		_cancellation = new CancellationTokenSource();

		Started?.Invoke(this, EventArgs.Empty);

		_ = RunAsync(_cancellation.Token);
	}

	public void Dispose()
	{
		_cancellation?.Cancel();
		_cancellation?.Dispose();
		_cancellation = null;
	}

	private async Task RunAsync(CancellationToken cancellationToken)
	{
		Transcript.AddMessage(ChatRole.User, Question);

		ChatMessage answer = Transcript.BeginAnswer();

		try
		{
			foreach (string part in s_beforeTool)
				await StreamAsync(answer, part, cancellationToken);

			ChatToolCall call = Transcript.AddToolCall(
				message: answer,
				id: "call-1",
				name: "read_file",
				arguments: "{\"path\":\"sample.lua\"}",
				requiresApproval: true
			);

			bool approved = await WaitForDecisionAsync(call, cancellationToken);

			if (approved)
			{
				Transcript.SetToolCallState(call, ChatToolCallState.Running);
				await Task.Delay(500, cancellationToken);
				Transcript.SetToolCallState(call, ChatToolCallState.Completed, "12 lines");
			}

			foreach (string part in approved ? s_afterApproval : s_afterDenial)
				await StreamAsync(answer, part, cancellationToken);

			Transcript.Complete(answer);
		}
		catch (OperationCanceledException)
		{
			Transcript.Cancel(answer);
		}
		catch (Exception exception)
		{
			Transcript.Fail(answer, exception.Message);
		}
		finally
		{
			_cancellation?.Dispose();
			_cancellation = null;
		}
	}

	// The chunks are a few characters long, as the pieces of a model's stream are, and the pause between them lets the person see the answer grow.
	private async Task StreamAsync(ChatMessage answer, string text, CancellationToken cancellationToken)
	{
		const int ChunkLength = 6;

		for (int index = 0; index < text.Length; index += ChunkLength)
		{
			await Task.Delay(15, cancellationToken);
			Transcript.Append(answer, text.Substring(index, Math.Min(ChunkLength, text.Length - index)));
		}
	}

	private async Task<bool> WaitForDecisionAsync(ChatToolCall call, CancellationToken cancellationToken)
	{
		var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		void Handle(object? sender, ToolCallDecidedEventArgs e)
		{
			if (e.ToolCall == call)
				decision.TrySetResult(e.ToolCall.State == ChatToolCallState.Approved);
		}

		Transcript.ToolCallDecided += Handle;

		try
		{
			return await decision.Task.WaitAsync(cancellationToken);
		}
		finally
		{
			Transcript.ToolCallDecided -= Handle;
		}
	}

	private void InsertAtCaret(ChatCodeBlock block)
	{
		if (_tabs.ActivePane is not { } pane)
		{
			_statusBar.Report(SampleTabs.NoDocumentReason);
			return;
		}

		pane.Editor.Document.Insert(Math.Clamp(pane.Editor.CaretOffset, 0, pane.Editor.Document.TextLength), block.Code);
		_statusBar.Report($"Inserted the code block into {pane.Title}");
	}

	private async Task ProposeAsync(ChatCodeBlock block)
	{
		try
		{
			await _reviews.ProposeInsertionAsync(block.Code);
		}
		catch (Exception exception) when (exception is CommandUnavailableException)
		{
			_statusBar.Report(exception.Message);
		}
	}
}
