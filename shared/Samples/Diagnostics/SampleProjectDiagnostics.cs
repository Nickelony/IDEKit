using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Marks the TODO and FIXME markers of every Markdown and text file of the sample folder as information diagnostics,
/// in each editor that shows such a file.
/// </summary>
/// <remarks>
/// No language server covers those files, so this source competes with none. The check reads the text of an open
/// editor and the file on disk otherwise, and the tabs report each change of an editor and the workbench each change
/// of the folder.
/// </remarks>
internal sealed partial class SampleProjectDiagnostics : IDisposable
{
	// A file this long is not a note, so the check skips it instead of reading it on every change.
	private const long MaxFileBytes = 1_000_000;

	// The check waits this long after the last change, so typing runs it once.
	private static readonly TimeSpan s_debounceDelay = TimeSpan.FromMilliseconds(300.0);

	private readonly string _rootFolderPath;
	private readonly Func<IReadOnlyDictionary<string, string>> _captureEditorTexts;
	private readonly ProjectDiagnosticsSource _source;

	/// <param name="rootFolderPath">The sample folder, whose Markdown and text files the check reads.</param>
	/// <param name="captureEditorTexts">
	/// Returns the text of each open editor of a covered file, keyed by path; it runs on the UI thread,
	/// which an editor requires.
	/// </param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	/// <param name="logger">Receives the failures of the source, or <see langword="null"/> to log nothing.</param>
	internal SampleProjectDiagnostics(
		string rootFolderPath,
		Func<IReadOnlyDictionary<string, string>> captureEditorTexts,
		IUiDispatcher dispatcher,
		ILogger? logger = null
	)
	{
		_rootFolderPath = rootFolderPath;
		_captureEditorTexts = captureEditorTexts;

		_source = new ProjectDiagnosticsSource(
			hooks: new ProjectDiagnosticsSourceHooks(AnalyzeAsync),
			identityPolicy: SampleDocuments.IdentityPolicy,
			dispatcher,

			options: ProjectDiagnosticsSourceOptions.Default with
			{
				DebounceDelay = s_debounceDelay,
			},

			logger
		);
	}

	/// <summary>The source that the editors of covered files take their diagnostics from.</summary>
	internal IDiagnosticsSource Source => _source;

	/// <summary>Whether the check covers a file: a Markdown file or a text file.</summary>
	internal static bool Covers(string path) =>
		SampleFiles.KindOf(path) == SampleDocumentKind.Markdown || Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Reports that an editor or the folder changed, so the check runs again once the changes settle.
	/// </summary>
	/// <remarks>
	/// Call it on the UI thread.
	/// </remarks>
	internal void HandleProjectChanged() => _source.HandleProjectChanged();

	public void Dispose() => _source.Dispose();

	// The source calls the hook on the UI thread, so the text of the editors is captured here, and the scan of the folder moves off the thread.
	private Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>> AnalyzeAsync(CancellationToken cancellationToken)
	{
		IReadOnlyDictionary<string, string> editorTexts = _captureEditorTexts();
		return Task.Run<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>>(() => Scan(editorTexts, cancellationToken), cancellationToken);
	}

	private Dictionary<DocumentUri, IReadOnlyList<Diagnostic>> Scan(
		IReadOnlyDictionary<string, string> editorTexts,
		CancellationToken cancellationToken
	)
	{
		var result = new Dictionary<DocumentUri, IReadOnlyList<Diagnostic>>(SampleDocuments.UriComparer);

		foreach (string path in Directory.EnumerateFiles(_rootFolderPath, "*", SearchOption.AllDirectories).Where(Covers))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if ((editorTexts.TryGetValue(path, out string? text) ? text : ReadFile(path)) is not { } content)
				continue;

			List<Diagnostic> markers = FindMarkers(content);

			if (markers.Count > 0)
				result[DocumentUri.FromLocalPath(path)] = markers;
		}

		return result;
	}

	private static string? ReadFile(string path)
	{
		try
		{
			return new FileInfo(path).Length <= MaxFileBytes ? File.ReadAllText(path) : null;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A file that vanished or is locked since the folder was listed has no markers to report, and the next change scans it again.
			return null;
		}
	}

	private static List<Diagnostic> FindMarkers(string text)
	{
		var lineMap = TextLineMap.Build(text);
		List<Diagnostic> markers = [];

		foreach (Match match in MarkerPattern().Matches(text))
		{
			// The match offset becomes a line and a character, as a compiler would report it, and the conversion turns that back into a range.
			TextPosition position = lineMap.GetPosition(match.Index);

			markers.Add(
				new Diagnostic(
					DiagnosticSeverity.Information,
					$"{match.Value} marker",

					DiagnosticRangeConversion.FromLineAndCharacter(
						lineMap,
						lineIndex: position.Line,
						character: position.Character,
						length: match.Length
					)
				)
				{
					Source = "project check",
					Code = "marker",
				}
			);
		}

		return markers;
	}

	[GeneratedRegex(@"\b(TODO|FIXME)\b", RegexOptions.CultureInvariant)]
	private static partial Regex MarkerPattern();
}
