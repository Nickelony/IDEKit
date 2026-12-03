using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>
/// Configures <see cref="StructuralFoldingRangeProvider"/>: which structures of the text it folds by.
/// </summary>
/// <remarks>
/// The sources run in this order: the region markers, the bracket pairs and the indentation. A line that starts a fold
/// of one source starts no fold of a later one, so a block that the markers and the indentation both find folds once.
/// </remarks>
public sealed record StructuralFoldingOptions
{
	private IReadOnlyList<BracketPair> _bracketPairs = [];
	private int _tabSize = 4;

	/// <summary>The options that fold by indentation alone, with a tab as wide as four spaces.</summary>
	public static StructuralFoldingOptions Default { get; } = new();

	/// <summary>
	/// Whether a line that is followed by deeper lines folds them; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The fold runs to the last line of the deeper block, so the line that closes the block,
	/// such as <c>end</c>, stays visible. A blank line takes the indentation of no line.
	/// </remarks>
	public bool FoldByIndentation { get; init; } = true;

	/// <summary>
	/// Whether the blank lines at the end of an indentation fold fold with it, as in a language whose blocks
	/// are its indentation; defaults to <see langword="false"/>.
	/// </summary>
	public bool IncludeTrailingBlankLines { get; init; }

	/// <summary>The width of a tab in columns, which the indentation of a line counts; defaults to <c>4</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is less than <c>1</c>.</exception>
	public int TabSize
	{
		get => _tabSize;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
			_tabSize = value;
		}
	}

	/// <summary>
	/// The bracket pairs whose lines fold, such as the curly brackets; none by default, so the text folds
	/// by no bracket.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <remarks>
	/// A pair folds from the line of its opener to the line before its closer when the closer starts its line,
	/// and to the line of the closer otherwise. The assigned list is copied. A bracket in a string or a comment
	/// of <see cref="Comments"/> is no bracket.
	/// </remarks>
	public IReadOnlyList<BracketPair> BracketPairs
	{
		get => _bracketPairs;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_bracketPairs = new ReadOnlyCollection<BracketPair>([.. value]);
		}
	}

	/// <summary>The comment and string syntax that the bracket scan skips; the default value skips nothing.</summary>
	public CommentSyntax Comments { get; init; }

	/// <summary>The pattern of a line that opens a region, or <see langword="null"/> to fold no region.</summary>
	/// <remarks>
	/// A line that matches <see cref="MarkerEnd"/> closes the region that the last
	/// <see cref="MarkerStart"/> line opened, and the fold includes it.
	/// </remarks>
	public Regex? MarkerStart { get; init; }

	/// <summary>The pattern of a line that closes a region, or <see langword="null"/> to fold no region.</summary>
	public Regex? MarkerEnd { get; init; }
}
