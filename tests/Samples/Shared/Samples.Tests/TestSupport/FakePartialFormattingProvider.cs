using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Answers a range request with one edit per line of the range that removes the trailing spaces of the line, and an on-type request with one
/// edit that removes the trailing spaces of the caret line.
/// </summary>
/// <param name="triggerCharacters">The characters that trigger on-type formatting.</param>
internal sealed class FakePartialFormattingProvider(IReadOnlyList<string>? triggerCharacters = null)
	: IRangeFormattingProvider,
		IOnTypeFormattingProvider,
		IOnTypeFormattingTriggerCharacters
{
	public RangeFormattingRequest? LastRangeRequest { get; private set; }

	public IReadOnlyList<string> TriggerCharacters => triggerCharacters ?? [];

	public Task<WorkspaceEdit?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		LastRangeRequest = request;

		string[] lines = request.DocumentText.Split('\n');
		int offset = 0;
		List<TextEdit> edits = [];

		for (int line = 0; line < lines.Length; line++)
		{
			int end = offset + lines[line].Length;

			if (offset <= request.Range.EndOffset && end >= request.Range.Offset)
				AddTrim(edits, lines[line], line);

			offset = end + 1;
		}

		return Task.FromResult<WorkspaceEdit?>(new WorkspaceEdit([new TextDocumentEdit(request.DocumentUri, edits)]));
	}

	public Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		string[] lines = request.DocumentText.Split('\n');
		int line = request.DocumentText[..request.CaretOffset].Count(character => character == '\n');
		List<TextEdit> edits = [];

		AddTrim(edits, lines[line], line);

		return Task.FromResult<WorkspaceEdit?>(new WorkspaceEdit([new TextDocumentEdit(request.DocumentUri, edits)]));
	}

	private static void AddTrim(List<TextEdit> edits, string text, int line)
	{
		string content = text.TrimEnd(' ', '\r');

		if (content.Length < text.TrimEnd('\r').Length)
			edits.Add(new TextEdit(new(new(line, content.Length), new(line, text.TrimEnd('\r').Length)), string.Empty));
	}
}
