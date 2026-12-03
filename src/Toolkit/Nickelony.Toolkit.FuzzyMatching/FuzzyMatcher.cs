using System.Buffers;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Scores candidates against one query as a subsequence match, the way VS Code's
/// Quick Open does, and reports the matched characters.
/// </summary>
/// <remarks>
/// <para>
/// The scores are those of the fuzzy scorer of VS Code, with these differences:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A description joins the label with a <c>/</c> in <see cref="FuzzyMatchMode.Path"/>
/// and directly in <see cref="FuzzyMatchMode.Text"/>, whatever the platform.
/// </description>
/// </item>
/// <item>
/// <description>
/// The query keeps a trailing <c>#</c>, which VS Code's scorer drops, because a host removes the prefix of a mode
/// before it passes the query.
/// </description>
/// </item>
/// <item>
/// <description>A candidate is compared one UTF-16 unit at a time, using the invariant lower case.</description>
/// </item>
/// <item>
/// <description>
/// A query piece never matches a candidate whose length times the length of the piece exceeds about four million.
/// </description>
/// </item>
/// </list>
/// <para>
/// The matcher is immutable and safe to call from several threads.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FuzzyMatchingGuide.md">fuzzy matching guide</see>
/// describes the bonuses, the preparation of the query and the order that breaks a tie.
/// </para>
/// </remarks>
public sealed class FuzzyMatcher : IFuzzyMatcher
{
	// A label match adds a base to its character score, a label that starts with the query adds a larger one, and a path that equals the query
	// scores a fixed value, which its kind ranks first.
	private const int LabelScoreThreshold = 1 << 16;
	private const int LabelPrefixScoreThreshold = 1 << 17;
	private const int PathIdentityScore = 1 << 18;

	// The working storage of one score lives on the stack up to these sizes and comes from the shared pool beyond them.
	private const int MaxStackInts = 1024;
	private const int MaxStackCharacters = 256;

	// A candidate whose score matrix would hold more cells than this does not match, so a pathological text cannot exhaust memory.
	private const long MaxCells = 1 << 22;

	private readonly FuzzyMatchMode _mode;
	private readonly Piece[] _pieces;
	private readonly string _pathQuery;
	private readonly bool _containsPathSeparator;

	// The position lists that a score collects, reused by each thread so that a score which reports no ranges does not allocate them.
	[ThreadStatic]
	private static PositionSet? s_positions;

	/// <summary>
	/// Creates a matcher for the pieces of <paramref name="query"/>, which must all match a candidate.
	/// </summary>
	/// <param name="query">The text to look for. Whitespace separates pieces that must all match.</param>
	/// <param name="mode">How the matcher reads the label and the description of a candidate.</param>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined value.</exception>
	public FuzzyMatcher(string query, FuzzyMatchMode mode = FuzzyMatchMode.Text)
	{
		ArgumentNullException.ThrowIfNull(query);

		if (!Enum.IsDefined(mode))
			throw new ArgumentOutOfRangeException(nameof(mode), mode, "The mode must be a defined value.");

		_mode = mode;
		_pieces = ParsePieces(query);
		_pathQuery = query.Trim().Replace('\\', '/');
		_containsPathSeparator = query.AsSpan().IndexOfAny('/', '\\') >= 0;
	}

	/// <summary>Whether the query holds no characters to match, which no candidate matches.</summary>
	/// <remarks>
	/// A host that shows every candidate for an empty query tests this before it scores.
	/// </remarks>
	public bool IsEmpty => _pieces.Length == 0;

	/// <summary>Scores a candidate that has no description.</summary>
	/// <param name="label">
	/// The primary text of the candidate: a name, or a file name in <see cref="FuzzyMatchMode.Path"/>.
	/// </param>
	/// <returns>
	/// A positive score when the query matches the candidate, and <c>0</c> when it does not or the query is empty.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public int Score(string label) => Score(label, description: null);

	/// <summary>Scores a candidate by its label and its secondary text, such as a folder path.</summary>
	/// <param name="label">
	/// The primary text of the candidate: a name, or a file name in <see cref="FuzzyMatchMode.Path"/>.
	/// </param>
	/// <param name="description">
	/// The secondary text of the candidate, such as a qualifier or a folder path, or <see langword="null"/> for none.
	/// </param>
	/// <returns>
	/// A positive score when the query matches the candidate, and <c>0</c> when it does not or the query is empty.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public int Score(string label, string? description)
	{
		ArgumentNullException.ThrowIfNull(label);
		return ScoreCandidate(label, description, labelPositions: null, descriptionPositions: null, kind: out _);
	}

	/// <summary>Scores a candidate and reports the kind of its match, which a host compares before the score.</summary>
	/// <param name="label">
	/// The primary text of the candidate: a name, or a file name in <see cref="FuzzyMatchMode.Path"/>.
	/// </param>
	/// <param name="description">
	/// The secondary text of the candidate, such as a qualifier or a folder path, or <see langword="null"/> for none.
	/// </param>
	/// <param name="kind">
	/// The kind of the match, or <see cref="FuzzyMatchKind.None"/> when the query does not match the candidate
	/// or is empty.
	/// </param>
	/// <returns>
	/// A positive score when the query matches the candidate, and <c>0</c> when it does not or the query is empty.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call does not allocate for an ordinary candidate, whose working storage fits the stack.
	/// </remarks>
	public int Score(string label, string? description, out FuzzyMatchKind kind)
	{
		ArgumentNullException.ThrowIfNull(label);
		return ScoreCandidate(label, description, labelPositions: null, descriptionPositions: null, out kind);
	}

	/// <summary>
	/// Scores a candidate and reports the kind and the extent of the match without building the ranges.
	/// </summary>
	/// <param name="label">
	/// The primary text of the candidate: a name, or a file name in <see cref="FuzzyMatchMode.Path"/>.
	/// </param>
	/// <param name="description">
	/// The secondary text of the candidate, such as a qualifier or a folder path, or <see langword="null"/> for none.
	/// </param>
	/// <param name="kind">
	/// The kind of the match, or <see cref="FuzzyMatchKind.None"/> when the query does not match the candidate
	/// or is empty.
	/// </param>
	/// <param name="extent">
	/// The span of the matched characters of each part, or <see langword="default"/> when the query does not match.
	/// </param>
	/// <returns>
	/// A positive score when the query matches the candidate, and <c>0</c> when it does not or the query is empty.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The score and the kind equal those of <see cref="TryMatch"/>, and so do the first and the last matched character
	/// of each part. A host that ranks many candidates calls this for each of them and builds the ranges of the rows
	/// it lists with <see cref="TryMatch"/>.
	/// </remarks>
	public int Score(string label, string? description, out FuzzyMatchKind kind, out FuzzyMatchExtent extent)
	{
		ArgumentNullException.ThrowIfNull(label);

		PositionSet positions = s_positions ??= new PositionSet();

		List<int> labelPositions = positions.Label;
		List<int> descriptionPositions = positions.Description;

		labelPositions.Clear();
		descriptionPositions.Clear();

		int score = ScoreCandidate(label, description, labelPositions, descriptionPositions, out kind);

		extent = score == 0 ? default : new FuzzyMatchExtent(SpanOf(labelPositions), SpanOf(descriptionPositions));

		return score;
	}

	private static MatchRange SpanOf(List<int> positions) =>
		positions.Count == 0 ? default : new MatchRange(positions[0], positions[^1] + 1 - positions[0]);

	/// <summary>Matches a candidate and reports the characters to highlight.</summary>
	/// <param name="label">
	/// The primary text of the candidate: a name, or a file name in <see cref="FuzzyMatchMode.Path"/>.
	/// </param>
	/// <param name="description">
	/// The secondary text of the candidate, such as a qualifier or a folder path, or <see langword="null"/> for none.
	/// </param>
	/// <param name="match">
	/// The match when the method returns <see langword="true"/>; otherwise, <see langword="default"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the query matches the candidate; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
	public bool TryMatch(string label, string? description, out FuzzyMatch match)
	{
		ArgumentNullException.ThrowIfNull(label);

		var labelPositions = new List<int>();
		var descriptionPositions = new List<int>();

		int score = ScoreCandidate(label, description, labelPositions, descriptionPositions, out FuzzyMatchKind kind);

		if (score == 0)
		{
			match = default;
			return false;
		}

		match = new FuzzyMatch(
			score,
			kind,
			labelRanges: MatchRangeConversion.ToRanges(labelPositions),
			descriptionRanges: MatchRangeConversion.ToRanges(descriptionPositions)
		);

		return true;
	}

	private static Piece[] ParsePieces(string query)
	{
		List<Piece> pieces = [];

		foreach (string part in query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
		{
			string text = Normalize(part);

			if (text.Length == 0)
				continue;

			bool isQuoted = part.Length >= 2 && part[0] == '"' && part[^1] == '"';

			pieces.Add(new Piece(text, ToLower(text), isQuoted));
		}

		return [.. pieces];
	}

	// The characters that VS Code drops from a query: the wildcard, the ellipsis, the quote and the whitespace.
	private static string Normalize(string text)
	{
		int dropped = 0;

		foreach (char character in text)
		{
			if (IsDropped(character))
				dropped++;
		}

		if (dropped == 0)
			return text;

		return string.Create(
			text.Length - dropped,
			text,

			static (span, source) =>
			{
				int written = 0;

				foreach (char character in source)
				{
					if (!IsDropped(character))
						span[written++] = character;
				}
			}
		);
	}

	private static bool IsDropped(char character) => character is '*' or '…' or '"' || char.IsWhiteSpace(character);

	private static string ToLower(string text)
	{
		return string.Create(
			text.Length,
			text,

			static (span, source) =>
			{
				for (int index = 0; index < span.Length; index++)
					span[index] = char.ToLowerInvariant(source[index]);
			}
		);
	}

	private static bool IsPathSeparator(char character) => character is '/' or '\\';

	private static bool ConsiderAsEqual(char lowerQueryCharacter, char lowerTargetCharacter) =>
		lowerQueryCharacter == lowerTargetCharacter || (IsPathSeparator(lowerQueryCharacter) && IsPathSeparator(lowerTargetCharacter));

	private static int SeparatorBonus(char character)
	{
		return character switch
		{
			'/' or '\\' => 5,
			'_' or '-' or '.' or ' ' or '\'' or '"' or ':' => 4,
			_ => 0,
		};
	}

	private int ScoreCandidate(string label, string? description, List<int>? labelPositions, List<int>? descriptionPositions, out FuzzyMatchKind kind)
	{
		kind = FuzzyMatchKind.None;

		if (_pieces.Length == 0)
			return 0;

		if (_mode == FuzzyMatchMode.Path && IsWholePath(label, description))
		{
			AddAll(labelPositions, label.Length);
			AddAll(descriptionPositions, description?.Length ?? 0);

			kind = FuzzyMatchKind.PathIdentity;
			return PathIdentityScore;
		}

		if (_pieces.Length == 1)
		{
			int single = ScorePiece(piece: _pieces[0], label, description, labelPositions, descriptionPositions, band: out int singleBand);

			if (single > 0)
				kind = KindOfBands(singleBand);

			return single;
		}

		// Every piece must match. The scores and the bands add up, and the matched characters of the pieces merge.
		PositionSet scratch = s_positions ??= new PositionSet();

		List<int>? labelUnion = labelPositions is null ? null : scratch.LabelUnion;
		List<int>? descriptionUnion = descriptionPositions is null ? null : scratch.DescriptionUnion;

		List<int>? labelOfPiece = labelUnion is null ? null : scratch.LabelOfPiece;
		List<int>? descriptionOfPiece = descriptionUnion is null ? null : scratch.DescriptionOfPiece;

		labelUnion?.Clear();
		descriptionUnion?.Clear();

		int total = 0;
		long bands = 0;

		foreach (Piece piece in _pieces)
		{
			labelOfPiece?.Clear();
			descriptionOfPiece?.Clear();

			int score = ScorePiece(piece, label, description, labelPositions: labelOfPiece, descriptionPositions: descriptionOfPiece, out int band);

			if (score == 0)
				return 0;

			total += score;
			bands += band;

			labelUnion?.AddRange(labelOfPiece!);
			descriptionUnion?.AddRange(descriptionOfPiece!);
		}

		AddDistinctSorted(labelPositions, labelUnion);
		AddDistinctSorted(descriptionPositions, descriptionUnion);

		kind = KindOfBands(bands);
		return total;
	}

	// A sum of 0 means that the description matched alone. A sum below the prefix band means that the label matched. A sum of at least
	// the prefix band means that a label starts with the query, or that pieces of the query add up to the band between them.
	private static FuzzyMatchKind KindOfBands(long bands)
	{
		if (bands == 0)
			return FuzzyMatchKind.Description;

		return bands < LabelPrefixScoreThreshold ? FuzzyMatchKind.Label : FuzzyMatchKind.LabelPrefix;
	}

	private static void AddAll(List<int>? positions, int count)
	{
		if (positions is null)
			return;

		for (int index = 0; index < count; index++)
			positions.Add(index);
	}

	private static void AddDistinctSorted(List<int>? target, List<int>? source)
	{
		if (target is null || source is null)
			return;

		source.Sort();

		int previous = -1;

		foreach (int position in source)
		{
			if (position != previous)
				target.Add(position);

			previous = position;
		}
	}

	// A query that names the whole path, ignoring case and the kind of separator.
	private bool IsWholePath(string label, string? description)
	{
		int folderLength = string.IsNullOrEmpty(description) ? 0 : description.Length + 1;

		if (_pathQuery.Length != folderLength + label.Length)
			return false;

		for (int index = 0; index < _pathQuery.Length; index++)
		{
			char expected =
				index < folderLength - 1 ? description![index]
				: index == folderLength - 1 ? '/'
				: label[index - folderLength];

			if (!ConsiderAsEqual(char.ToLowerInvariant(_pathQuery[index]), char.ToLowerInvariant(expected)))
				return false;
		}

		return true;
	}

	// The band is the base that a match of the piece adds to its character score: 0 for the description, then the label threshold or the prefix one.
	private int ScorePiece(Piece piece, string label, string? description, List<int>? labelPositions, List<int>? descriptionPositions, out int band)
	{
		band = 0;

		// A path query with a separator names the folders too, so the file name does not decide alone.
		bool prefersLabel = _mode == FuzzyMatchMode.Text || !_containsPathSeparator;
		bool hasDescription = !string.IsNullOrEmpty(description);

		if (prefersLabel || !hasDescription)
		{
			int labelScore = ScoreText(piece, label, labelPositions);

			if (labelScore > 0)
				return LabelBaseScore(piece, label, labelPositions, out band) + labelScore;
		}

		return hasDescription ? ScoreDescriptionAndLabel(piece, description: description!, label, labelPositions, descriptionPositions) : 0;
	}

	// A label that starts with the query ranks above the rest, longer prefixes first, and highlights the prefix.
	private static int LabelBaseScore(Piece piece, string label, List<int>? labelPositions, out int band)
	{
		if (!StartsWithPiece(piece, label))
		{
			band = LabelScoreThreshold;
			return LabelScoreThreshold;
		}

		if (labelPositions is not null)
		{
			labelPositions.Clear();
			AddAll(labelPositions, piece.Text.Length);
		}

		band = LabelPrefixScoreThreshold;
		return LabelPrefixScoreThreshold + (int)Math.Round(100.0 * piece.Text.Length / label.Length, MidpointRounding.AwayFromZero);
	}

	private static bool StartsWithPiece(Piece piece, string label)
	{
		if (label.Length < piece.Text.Length)
			return false;

		for (int index = 0; index < piece.Text.Length; index++)
		{
			if (!ConsiderAsEqual(piece.Lower[index], char.ToLowerInvariant(label[index])))
				return false;
		}

		return true;
	}

	private int ScoreDescriptionAndLabel(Piece piece, string description, string label, List<int>? labelPositions, List<int>? descriptionPositions)
	{
		// In path mode a separator joins the folder and the file name; otherwise, the label follows the description directly.
		int joinerLength = _mode == FuzzyMatchMode.Path ? 1 : 0;
		int labelStart = description.Length + joinerLength;
		int length = labelStart + label.Length;

		char[]? rented = null;
		Span<char> text = length <= MaxStackCharacters ? stackalloc char[length] : (rented = ArrayPool<char>.Shared.Rent(length)).AsSpan(0, length);

		try
		{
			description.CopyTo(text);

			if (joinerLength > 0)
				text[description.Length] = '/';

			label.CopyTo(text[labelStart..]);

			List<int>? positions = labelPositions is null ? null : (s_positions ??= new PositionSet()).Joined;

			positions?.Clear();
			int score = ScoreText(piece, text, positions);

			if (score > 0 && positions is not null)
			{
				// The character that joins the folder and the file name belongs to neither part, so a match on it highlights nothing.
				foreach (int position in positions)
				{
					if (position < description.Length)
						descriptionPositions?.Add(position);
					else if (position >= labelStart)
						labelPositions!.Add(position - labelStart);
				}
			}

			return score;
		}
		finally
		{
			if (rented is not null)
				ArrayPool<char>.Shared.Return(rented);
		}
	}

	// Whether the characters of the piece appear in the target in order, which every match needs and which one pass settles.
	private static bool HoldsSubsequence(Piece piece, ReadOnlySpan<char> target)
	{
		int matched = 0;

		foreach (char character in target)
		{
			if (ConsiderAsEqual(piece.Lower[matched], char.ToLowerInvariant(character)) && ++matched == piece.Lower.Length)
				return true;
		}

		return false;
	}

	private static bool StartsWithPieceAt(Piece piece, ReadOnlySpan<char> target, int start)
	{
		if (target.Length - start < piece.Lower.Length)
			return false;

		for (int index = 0; index < piece.Lower.Length; index++)
		{
			if (!ConsiderAsEqual(piece.Lower[index], char.ToLowerInvariant(target[start + index])))
				return false;
		}

		return true;
	}

	// Scores a text as the best subsequence match of the piece over a matrix of query characters by text characters, where a cell
	// continues the match of the cell diagonally before it.
	private static int ScoreText(Piece piece, ReadOnlySpan<char> target, List<int>? positions)
	{
		int queryLength = piece.Text.Length;
		int targetLength = target.Length;

		if (targetLength < queryLength || (long)queryLength * targetLength > MaxCells || !HoldsSubsequence(piece, target))
			return 0;

		int cellCount = queryLength * targetLength;
		int[]? rented = null;

		Span<int> storage =
			cellCount * 2 <= MaxStackInts
				? stackalloc int[cellCount * 2]
				: (rented = ArrayPool<int>.Shared.Rent(cellCount * 2)).AsSpan(0, cellCount * 2);

		try
		{
			Span<int> scores = storage[..cellCount];
			Span<int> runLengths = storage[cellCount..];

			for (int queryIndex = 0; queryIndex < queryLength; queryIndex++)
			{
				for (int targetIndex = 0; targetIndex < targetLength; targetIndex++)
				{
					int current = (queryIndex * targetLength) + targetIndex;
					int leftScore = targetIndex > 0 ? scores[current - 1] : 0;

					bool hasDiagonal = queryIndex > 0 && targetIndex > 0;

					int diagonalScore = hasDiagonal ? scores[current - targetLength - 1] : 0;
					int runLength = hasDiagonal ? runLengths[current - targetLength - 1] : 0;

					// After the first query character, a character scores only when the previous query character matched before it.
					int score = diagonalScore == 0 && queryIndex > 0 ? 0 : ScoreCharacter(piece, queryIndex, target, targetIndex, runLength);

					// A quoted piece may start its run only where the whole piece follows.
					bool startsRun = !piece.ExpectsContiguousRun || queryIndex > 0 || StartsWithPieceAt(piece, target, targetIndex);

					if (score != 0 && diagonalScore + score >= leftScore && startsRun)
					{
						runLengths[current] = runLength + 1;
						scores[current] = diagonalScore + score;
					}
					else
					{
						runLengths[current] = 0;
						scores[current] = leftScore;
					}
				}
			}

			int result = scores[cellCount - 1];

			if (result != 0 && positions is not null)
				CollectPositions(runLengths, targetLength, queryLength, positions);

			return result;
		}
		finally
		{
			if (rented is not null)
				ArrayPool<int>.Shared.Return(rented);
		}
	}

	private static void CollectPositions(ReadOnlySpan<int> runLengths, int targetLength, int queryLength, List<int> positions)
	{
		int first = positions.Count;
		int queryIndex = queryLength - 1;
		int targetIndex = targetLength - 1;

		while (queryIndex >= 0 && targetIndex >= 0)
		{
			if (runLengths[(queryIndex * targetLength) + targetIndex] == 0)
			{
				targetIndex--;
				continue;
			}

			positions.Add(targetIndex);

			queryIndex--;
			targetIndex--;
		}

		positions.Reverse(first, positions.Count - first);
	}

	private static int ScoreCharacter(Piece piece, int queryIndex, ReadOnlySpan<char> target, int targetIndex, int runLength)
	{
		char targetCharacter = target[targetIndex];

		if (!ConsiderAsEqual(piece.Lower[queryIndex], char.ToLowerInvariant(targetCharacter)))
			return 0;

		int score = 1;

		if (runLength > 0)
			score += (Math.Min(runLength, 3) * 6) + (Math.Max(0, runLength - 3) * 3);

		if (piece.Text[queryIndex] == targetCharacter)
			score += 1;

		if (targetIndex == 0)
			return score + 8;

		int separatorBonus = SeparatorBonus(target[targetIndex - 1]);

		if (separatorBonus > 0)
			return score + separatorBonus;

		// An upper-case letter that begins a run counts as a word start, as in the camel case of IUiDispatcher and XMLHttpRequest.
		if (runLength == 0 && char.IsUpper(targetCharacter))
			score += 2;

		return score;
	}

	private sealed record Piece(string Text, string Lower, bool ExpectsContiguousRun);

	// The lists of one thread: the matched positions of the label and the description, and of the text that joins them, and the lists
	// that a query of several pieces merges its pieces into.
	private sealed class PositionSet
	{
		internal List<int> Label { get; } = [];

		internal List<int> Description { get; } = [];

		internal List<int> Joined { get; } = [];

		internal List<int> LabelUnion { get; } = [];

		internal List<int> DescriptionUnion { get; } = [];

		internal List<int> LabelOfPiece { get; } = [];

		internal List<int> DescriptionOfPiece { get; } = [];
	}
}
