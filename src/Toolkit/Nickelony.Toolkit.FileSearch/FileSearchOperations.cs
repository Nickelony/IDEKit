using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>Searches the text of the files below a folder of the local disk, and plans the replacement of a match in a text.</summary>
/// <remarks>
/// The walk comes from <see cref="FileTreeWalker"/>, so it skips every link and leaves out what the exclude
/// globs and the <c>.gitignore</c> files name. A file on disk is skipped when it is larger than <see cref="FileSearchQuery.MaxFileBytes"/>,
/// when its first 8,000 bytes hold a zero byte and no UTF-16 byte-order mark starts it, when it cannot be read, or when no candidate
/// encoding decodes it; the progress counts it as skipped.
/// </remarks>
public static class FileSearchOperations
{
	private const int BinaryProbeLength = 8000;
	private const int PreviewLength = 200;
	private const int PreviewContext = 40;

	private static readonly TimeSpan s_progressInterval = TimeSpan.FromMilliseconds(50);

	/// <summary>Searches a folder and streams the files that hold a match, one at a time, while the search runs.</summary>
	/// <param name="root">The absolute path of the folder to search.</param>
	/// <param name="query">What to find and which files to read.</param>
	/// <param name="results">
	/// Receives each file with a match as soon as the search finishes reading it; the files come in the order of the walk.
	/// </param>
	/// <param name="options">The unsaved text of open documents and the encodings of the files, or <see langword="null"/> for none.</param>
	/// <param name="progress">
	/// Receives the totals about every 50 milliseconds, and once more when the search ends; <see langword="null"/> for none.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the search.</param>
	/// <returns>The totals, and whether the search stopped at a limit of <paramref name="query"/>.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="root"/>, <paramref name="query"/> or <paramref name="results"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="root"/> is not an absolute path, or <paramref name="query"/> is unusable,
	/// which <see cref="FileSearchQuery.Validate"/> describes.
	/// </exception>
	/// <exception cref="OperationCanceledException">The token canceled the search; the files already streamed stay streamed.</exception>
	/// <remarks>
	/// The search runs on a thread of the pool and calls <paramref name="results"/> and <paramref name="progress"/> there, so a host passes
	/// a <see cref="Progress{T}"/> created on its UI thread to receive them on it. A file whose match attempt exceeds the time limit of the pattern
	/// is skipped.
	/// </remarks>
	public static Task<FileSearchResult> SearchAsync(
		string root,
		FileSearchQuery query,
		IProgress<FileSearchFileResult> results,
		FileSearchOptions? options = null,
		IProgress<FileSearchProgress>? progress = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(results);

		if (query.Validate() is { } reason)
			throw new ArgumentException(reason, nameof(query));

		string normalizedRoot = LocalPath.Normalize(root);
		Regex regex = FileSearchMatcher.CreateRegex(query);

		return Task.Run(
			() => Search(root: normalizedRoot, query, regex, results, options: options ?? FileSearchOptions.Default, progress, cancellationToken),
			cancellationToken
		);
	}

	private static FileSearchResult Search(
		string root,
		FileSearchQuery query,
		Regex regex,
		IProgress<FileSearchFileResult> results,
		FileSearchOptions options,
		IProgress<FileSearchProgress>? progress,
		CancellationToken cancellationToken
	)
	{
		LocalFileTreeFileSystem fileSystem = LocalFileTreeFileSystem.Instance;

		var excludes = new PathGlobFilter(query.ExcludeGlobs, query.PathComparison);

		PathGlobFilter? includes = query.IncludeGlobs.Count > 0 ? new PathGlobFilter(query.IncludeGlobs, query.PathComparison) : null;
		GitIgnoreFilter? gitIgnore = query.UsesGitIgnore ? new GitIgnoreFilter(root, fileSystem, query.PathComparison) : null;

		var totals = new FileSearchProgress();
		var clock = Stopwatch.StartNew();

		TimeSpan nextReport = s_progressInterval;
		bool truncated = false;

		foreach (string path in FileTreeWalker.List(directory: root, root, filter: excludes, fileSystem, gitIgnore, cancellationToken))
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (includes is not null && !IsIncluded(includes, path, root, query))
				continue;

			bool fromUnsavedText = false;
			string? text = options.UnsavedText?.Invoke(path);

			if (text is not null)
				fromUnsavedText = true;
			else
				text = ReadDiskText(path, query, options);

			if (text is null)
			{
				totals = totals with { FilesSkipped = totals.FilesSkipped + 1 };
			}
			else if (TryFindMatches(text, regex, limit: query.MaxMatches - totals.Matches, out List<FileSearchMatch> matches, out bool limited))
			{
				totals = totals with { FilesSearched = totals.FilesSearched + 1 };

				if (matches.Count > 0)
				{
					if (totals.MatchedFiles >= query.MaxMatchedFiles)
					{
						truncated = true;
						break;
					}

					totals = totals with { MatchedFiles = totals.MatchedFiles + 1, Matches = totals.Matches + matches.Count };
					results.Report(new FileSearchFileResult(path, matches, fromUnsavedText));
				}

				if (limited)
				{
					truncated = true;
					break;
				}
			}
			else
			{
				totals = totals with { FilesSkipped = totals.FilesSkipped + 1 };
			}

			if (progress is not null && clock.Elapsed >= nextReport)
			{
				progress.Report(totals);
				nextReport = clock.Elapsed + s_progressInterval;
			}
		}

		progress?.Report(totals);

		return new FileSearchResult(totals, truncated);
	}

	private static bool IsIncluded(PathGlobFilter includes, string path, string root, FileSearchQuery query)
	{
		return LocalPath.TryGetRelativePathWithSlashes(normalizedPath: path, normalizedDirectory: root, comparison: query.PathComparison, out string relativePath)
		&& includes.ExcludesPath(relativePath);
	}

	private static string? ReadDiskText(string path, FileSearchQuery query, FileSearchOptions options)
	{
		try
		{
			var file = new FileInfo(path);

			if (!file.Exists || file.Length > query.MaxFileBytes)
				return null;

			byte[] bytes = File.ReadAllBytes(path);

			return IsBinary(bytes) ? null : TextFileCodec.Decode(bytes, noBomEncodings: options.NoBomEncodings, encoding: out _, hasBom: out _);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or EncodingUnavailableException)
		{
			return null;
		}
	}

	// A UTF-16 file holds zero bytes by design, so its byte-order mark clears it.
	private static bool IsBinary(byte[] bytes)
	{
		if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
			return false;

		return bytes.AsSpan(0, Math.Min(BinaryProbeLength, bytes.Length)).Contains((byte)0);
	}

	// A false result means the match attempt timed out, so the file counts as skipped and its partial matches are dropped.
	private static bool TryFindMatches(string text, Regex regex, int limit, out List<FileSearchMatch> matches, out bool limited)
	{
		matches = [];
		limited = false;

		LineMap? lines = null;

		try
		{
			foreach (Match match in regex.Matches(text))
			{
				if (match.Length == 0)
					continue;

				if (matches.Count >= limit)
				{
					limited = true;
					break;
				}

				lines ??= new LineMap(text);
				matches.Add(CreateMatch(lines, match.Index, match.Length));
			}
		}
		catch (RegexMatchTimeoutException)
		{
			matches = [];
			return false;
		}

		return true;
	}

	private static FileSearchMatch CreateMatch(LineMap lines, int offset, int length)
	{
		(int line, int character) = lines.GetPosition(offset);
		(int endLine, int endCharacter) = lines.GetPosition(offset + length);
		ReadOnlySpan<char> lineText = lines.GetLineText(line);

		int start = 0;
		int window = lineText.Length;

		if (lineText.Length > PreviewLength)
		{
			start = Math.Max(0, Math.Min(character - PreviewContext, lineText.Length - PreviewLength));
			window = PreviewLength;
		}

		// White space before the match only moves it to the right in a list of results.
		while (start < character && char.IsWhiteSpace(lineText[start]))
		{
			start++;
			window--;
		}

		int matchLengthInLine = (endLine == line ? endCharacter : lineText.Length) - character;
		int previewMatchStart = character - start;

		return new FileSearchMatch(
			offset,
			length,
			line,
			character,
			endLine,
			endCharacter,
			Preview: lineText.Slice(start, window).ToString(),
			previewMatchStart,
			PreviewMatchLength: Math.Min(matchLengthInLine, window - previewMatchStart)
		);
	}

	/// <summary>Finds every match of the query in a text and pairs it with its replacement.</summary>
	/// <param name="text">The text to replace in, which is the text the host will edit.</param>
	/// <param name="query">What to replace; its globs and limits do not apply.</param>
	/// <param name="replacement">
	/// The replacement text. For a regular expression, <c>$1</c> and the other substitutions of <see cref="Match.Result(string)"/> expand per match;
	/// for a literal pattern, the text is used as is.
	/// </param>
	/// <returns>The edits in text order, which never overlap; empty when nothing matches.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="text"/>, <paramref name="query"/> or <paramref name="replacement"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="query"/> has an empty pattern or a regular expression that does not parse.</exception>
	/// <exception cref="RegexMatchTimeoutException">A match attempt exceeded the time limit of the pattern.</exception>
	/// <remarks>
	/// The planning matches again instead of reusing a search result, so the edits address the text as it is now, and a match found by a search
	/// that has since changed is not replaced.
	/// </remarks>
	public static IReadOnlyList<FileSearchEdit> PlanReplacement(string text, FileSearchQuery query, string replacement)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(replacement);

		Regex regex = FileSearchMatcher.CreateRegex(query);
		List<FileSearchEdit> edits = [];
		LineMap? lines = null;

		foreach (Match match in regex.Matches(text))
		{
			if (match.Length == 0)
				continue;

			lines ??= new LineMap(text);

			(int line, int character) = lines.GetPosition(match.Index);
			(int endLine, int endCharacter) = lines.GetPosition(match.Index + match.Length);

			edits.Add(new FileSearchEdit(line, character, endLine, endCharacter, NewText: query.UseRegex ? match.Result(replacement) : replacement));
		}

		return edits;
	}
}
