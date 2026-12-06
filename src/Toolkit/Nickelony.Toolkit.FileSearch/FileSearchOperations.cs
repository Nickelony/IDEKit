using System.Text;
using System.Text.RegularExpressions;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.FindPattern;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Toolkit.FileSearch;

/// <summary>
/// Searches the text of the files below a folder of the local disk, and plans the replacement of a match in a text.
/// </summary>
/// <remarks>
/// <para>
/// The walk comes from <see cref="FileTreeWalker"/>,
/// so it skips every link and leaves out what the exclude globs and the <c>.gitignore</c> files name.
/// A file on disk is skipped when it is larger than <see cref="FileSearchQuery.MaxFileBytes"/>,
/// when <see cref="TextFileCodec.LooksBinary"/> reports it as a binary file, when it cannot be read,
/// or when no candidate encoding decodes it; the progress counts it as skipped. A file in which a match attempt exceeds
/// its time limit is counted as timed out instead.
/// </para>
/// <para>
/// Each match attempt has a time limit of two seconds, so a slow pattern costs up to two seconds for a file on the pool
/// thread of the search before the file counts as timed out.
/// </para>
/// </remarks>
public static class FileSearchOperations
{
	private const int MaxPreviewCharacters = 200;
	private const int PreviewContext = 40;

	/// <summary>
	/// Starts a search of a folder on a thread of the pool and returns the handle that streams its files.
	/// </summary>
	/// <param name="rootFolderPath">The absolute path of the folder to search.</param>
	/// <param name="query">What to find and which files to read.</param>
	/// <param name="options">
	/// The unsaved text of open documents and the encodings of the files;
	/// <see langword="null"/> uses <see cref="FileSearchOptions.Default"/>.
	/// </param>
	/// <param name="cancellationToken">
	/// A token that can cancel the search; the files already found stay in <see cref="FileSearchHandle.Files"/>,
	/// and the handle ends with an <see cref="OperationCanceledException"/>.
	/// </param>
	/// <returns>The handle of the running search.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="query"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rootFolderPath"/> is not an absolute path, or <paramref name="query"/> is unusable,
	/// which <see cref="FileSearchQuery.Validate"/> describes.
	/// </exception>
	/// <remarks>
	/// <see cref="FileSearchOptions.GetUnsavedText"/> runs on the thread of the search.
	/// A file whose match attempt exceeds its time limit of two seconds is not searched, and the totals count
	/// it in <see cref="FileSearchProgress.FilesTimedOut"/>.
	/// </remarks>
	public static FileSearchHandle StartSearch(
		string rootFolderPath,
		FileSearchQuery query,
		FileSearchOptions? options = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(query);

		if (query.Validate() is { } reason)
			throw new ArgumentException(reason, nameof(query));

		return StartSearch(
			rootFolderPath: LocalPath.Normalize(rootFolderPath),
			query,
			regex: FileSearchMatcher.CreateRegex(query),
			options: options ?? FileSearchOptions.Default,
			cancellationToken
		);
	}

	internal static FileSearchHandle StartSearch(
		string rootFolderPath,
		FileSearchQuery query,
		Regex regex,
		FileSearchOptions options,
		CancellationToken cancellationToken
	)
	{
		return new FileSearchHandle(handle => Search(rootFolderPath, query, regex, handle, options, cancellationToken));
	}

	private static FileSearchResult Search(
		string rootFolderPath,
		FileSearchQuery query,
		Regex regex,
		FileSearchHandle handle,
		FileSearchOptions options,
		CancellationToken cancellationToken
	)
	{
		cancellationToken.ThrowIfCancellationRequested();

		LocalFileTreeFileSystem fileSystem = LocalFileTreeFileSystem.Instance;

		var excludes = new PathGlobFilter(query.ExcludeGlobs, query.PathComparison);

		PathGlobFilter? includes = query.IncludeGlobs.Count > 0 ? new PathGlobFilter(query.IncludeGlobs, query.PathComparison) : null;
		GitIgnoreFilter? gitIgnore = query.HonorGitIgnore ? new GitIgnoreFilter(rootFolderPath, fileSystem, query.PathComparison) : null;

		var totals = new FileSearchProgress();
		bool truncated = false;

		foreach (
			string path in FileTreeWalker.EnumerateFiles(folderPath: rootFolderPath, rootFolderPath, pathFilter: excludes, fileSystem, gitIgnore, entryFilter: null, cancellationToken)
		)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (includes is not null && !IsIncluded(includes, path, rootFolderPath, query))
				continue;

			bool fromUnsavedText = false;
			string? text = options.GetUnsavedText?.Invoke(path);

			if (text is not null)
				fromUnsavedText = true;
			else
				text = ReadDiskText(path, query, options);

			if (text is null)
			{
				totals = totals with { FilesSkipped = totals.FilesSkipped + 1 };
			}
			else if (TryFindMatches(text, regex, maxMatches: query.MaxMatches - totals.Matches, out List<FileSearchMatch> matches, out bool limited))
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
					handle.Add(new FileSearchFileMatch(path, matches, fromUnsavedText));
				}

				if (limited)
				{
					truncated = true;
					break;
				}
			}
			else
			{
				totals = totals with { FilesTimedOut = totals.FilesTimedOut + 1 };
			}

			handle.Update(totals);
		}

		return new FileSearchResult(totals, truncated);
	}

	private static bool IsIncluded(PathGlobFilter includes, string path, string rootFolderPath, FileSearchQuery query)
	{
		return LocalPath.TryGetRelativePathWithSlashes(
				normalizedPath: path,
				normalizedFolder: rootFolderPath,
				pathComparison: query.PathComparison,
				out string relativePath
			) && includes.MatchesPathOrAncestor(relativePath);
	}

	private static string? ReadDiskText(string path, FileSearchQuery query, FileSearchOptions options)
	{
		try
		{
			var file = new FileInfo(path);

			if (!file.Exists || file.Length > query.MaxFileBytes)
				return null;

			byte[] bytes = File.ReadAllBytes(path);

			return TextFileCodec.LooksBinary(bytes, options.NoBomEncodings)
				? null
				: TextFileCodec.Decode(bytes, noBomEncodings: options.NoBomEncodings, encoding: out _, hasBom: out _);
		}
		catch (Exception exception)
			when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException or EncodingUnavailableException)
		{
			return null;
		}
	}

	// A false result means a match attempt timed out, so the file counts as timed out and its partial matches are dropped.
	private static bool TryFindMatches(string text, Regex regex, int maxMatches, out List<FileSearchMatch> matches, out bool limited)
	{
		try
		{
			matches = CollectMatches(text, regex, maxMatches, out limited);
			return true;
		}
		catch (RegexMatchTimeoutException)
		{
			matches = [];
			limited = false;

			return false;
		}
	}

	// Lets the RegexMatchTimeoutException of the runtime pass, with its input, pattern and timeout.
	private static List<FileSearchMatch> CollectMatches(string text, Regex regex, int maxMatches, out bool limited)
	{
		List<FileSearchMatch> matches = [];
		LineMap? lines = null;

		limited = false;

		foreach (Match match in regex.Matches(text))
		{
			if (match.Length == 0)
				continue;

			if (matches.Count >= maxMatches)
			{
				limited = true;
				break;
			}

			lines ??= new LineMap(text);
			matches.Add(CreateMatch(lines, match.Index, match.Length));
		}

		return matches;
	}

	private static FileSearchMatch CreateMatch(LineMap lines, int offset, int length)
	{
		(int line, int character) = lines.GetPosition(offset);
		(int endLine, int endCharacter) = lines.GetPosition(offset + length);
		ReadOnlySpan<char> lineText = lines.GetLineText(line);

		int start = 0;
		int window = lineText.Length;

		if (lineText.Length > MaxPreviewCharacters)
		{
			start = Math.Max(0, Math.Min(character - PreviewContext, lineText.Length - MaxPreviewCharacters));
			window = MaxPreviewCharacters;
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

	/// <summary>Finds the matches of the query in one text, with the same positions and previews that a search of the files lists.</summary>
	/// <param name="text">The text to search, which a host holds in memory: an open document, or the text of a file that it read.</param>
	/// <param name="query">What to look for; its globs do not apply, and <see cref="FileSearchQuery.MaxMatches"/> bounds the result.</param>
	/// <returns>
	/// The matches in text order; empty when nothing matches. The list holds at most
	/// <see cref="FileSearchQuery.MaxMatches"/> matches and stops there, so a list whose count equals that limit may be
	/// cut, and a host that sums the matches of several scopes treats it as truncated.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="query"/> has an empty text or a regular expression that does not parse.
	/// </exception>
	/// <exception cref="RegexMatchTimeoutException">
	/// A match attempt exceeded its time limit of two seconds. The exception is the one that the regular expression
	/// engine throws, with the input, the pattern and the timeout.
	/// </exception>
	/// <remarks>
	/// A host that lists the results of a scope that is not a folder, such as the open documents or the selection of one,
	/// builds a <see cref="FileSearchFileMatch"/> for each text from this and shows it as it shows a search.
	/// </remarks>
	public static IReadOnlyList<FileSearchMatch> FindMatches(string text, FileSearchQuery query)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(query);

		if (query.Validate() is { } reason)
			throw new ArgumentException(reason, nameof(query));

		return CollectMatches(text, FileSearchMatcher.CreateRegex(query), maxMatches: query.MaxMatches, out _);
	}

	/// <summary>Finds every match of the query in a text and pairs it with its replacement.</summary>
	/// <param name="text">The text to replace in, which is the text the host will edit.</param>
	/// <param name="query">What to replace; its globs and limits do not apply.</param>
	/// <param name="replacement">
	/// The replacement text. For a regular expression, <c>$1</c> and the other substitutions
	/// of <see cref="Match.Result(string)"/> expand per match; for a literal pattern, the text is used as is.
	/// </param>
	/// <param name="preserveCase">
	/// Whether each replacement takes the case shape of its match, as <see cref="ReplacementCase.Apply"/> says:
	/// upper case over an upper-case match, lower case over a lower-case match, and a capital first letter over a match
	/// that starts with a capital. It is the rule of the preserve-case switch of a find bar.
	/// </param>
	/// <returns>The edits in text order, which never overlap; empty when nothing matches.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="text"/>, <paramref name="query"/> or <paramref name="replacement"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="query"/> has an empty text or a regular expression that does not parse.
	/// </exception>
	/// <exception cref="RegexMatchTimeoutException">A match attempt exceeded its time limit of two seconds.</exception>
	/// <remarks>
	/// The planning matches again instead of reusing a search result, so the edits address the text
	/// as it is now, and a match found by a search that has since changed is not replaced.
	/// </remarks>
	public static IReadOnlyList<FileSearchEdit> PlanReplacement(string text, FileSearchQuery query, string replacement, bool preserveCase = false)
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

			string newText = query.UseRegex ? match.Result(replacement) : replacement;

			if (preserveCase)
				newText = ReplacementCase.Apply(match.Value, newText);

			edits.Add(new FileSearchEdit(line, character, endLine, endCharacter, NewText: newText));
		}

		return edits;
	}
}
