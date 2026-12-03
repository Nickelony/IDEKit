namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// What a conversion of indentation leaves alone and what it refuses to touch, which only the language
/// of the text knows.
/// </summary>
/// <remarks>
/// <para>
/// The leading whitespace of a line inside a multi-line string, a heredoc or a preformatted
/// element is part of that text, so converting it changes what the program or the markup means. The language layer
/// names those lines in <see cref="LiteralLineNumbers"/>, and a conversion leaves them as they are. A text whose lines
/// are no literal needs <see cref="Default"/>.
/// </para>
/// <para>
/// A language whose blocks are its indentation, such as Python, reads a tab
/// as eight columns, so a conversion can change which block a line belongs to. Such a language names the words
/// that open a block in <see cref="BlockWords"/>, and the planner then refuses a conversion that could change a block
/// instead of converting part of the text.
/// </para>
/// </remarks>
public sealed record IndentationConversionOptions
{
	private static readonly IReadOnlySet<int> s_noLineNumbers = new HashSet<int>();

	private readonly IReadOnlySet<int> _literalLineNumbers = s_noLineNumbers;

	/// <summary>Converts every line and checks no block.</summary>
	public static IndentationConversionOptions Default { get; } = new();

	/// <summary>
	/// The one-based numbers of the lines whose leading whitespace the conversion leaves as it is, or an empty set
	/// for none.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A line of the set is also no block's: the block check ignores it. The set holds the lines
	/// that begin inside a literal, so the line that opens a multi-line string is not in it, and the line that closes
	/// the string is. A number outside the text matches no line. The record keeps the set as supplied, so a host
	/// that changes it afterwards changes the next plan.
	/// </remarks>
	public IReadOnlySet<int> LiteralLineNumbers
	{
		get => _literalLineNumbers;
		init => _literalLineNumbers = value ?? throw new ArgumentNullException(nameof(LiteralLineNumbers));
	}

	/// <summary>
	/// The words that open an indented block in the language, such as <c>if</c> and <c>def</c> for Python,
	/// or <see langword="null"/> for a language whose blocks do not depend on indentation.
	/// </summary>
	/// <remarks>
	/// With a set, a conversion between tabs and spaces is refused when it could change a block,
	/// as <see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/> reports. A resize never changes a block,
	/// because it scales the levels together, so the words matter to the two tab conversions only.
	/// </remarks>
	public IReadOnlySet<string>? BlockWords { get; init; }
}
