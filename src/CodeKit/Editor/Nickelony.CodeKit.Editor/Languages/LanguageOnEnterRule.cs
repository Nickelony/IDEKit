using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.Indentation;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Chooses the <see cref="EnterAction"/> of a line break by the text around the caret, as an entry
/// of <c>onEnterRules</c> in a language configuration does.
/// </summary>
/// <remarks>
/// <para>
/// A rule applies when every pattern it sets matches. <see cref="BeforeText"/> reads the text
/// before the caret, <see cref="AfterText"/> reads the text after it, and <see cref="PreviousLineText"/> reads the line
/// above the one that holds the caret, which needs the snapshot of the request, so a request without one never matches
/// a rule that sets it.
/// </para>
/// <para>
/// The <c>removeText</c> member of the format has no counterpart in <see cref="EnterAction"/>, so the reader
/// ignores it.
/// </para>
/// </remarks>
public sealed record LanguageOnEnterRule
{
	private Regex _beforeText;

	/// <param name="beforeText">The pattern that the text before the caret must match.</param>
	/// <exception cref="ArgumentNullException"><paramref name="beforeText"/> is <see langword="null"/>.</exception>
	public LanguageOnEnterRule(Regex beforeText)
	{
		ArgumentNullException.ThrowIfNull(beforeText);
		_beforeText = beforeText;
	}

	/// <summary>The pattern that the text before the caret must match.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Regex BeforeText
	{
		get => _beforeText;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_beforeText = value;
		}
	}

	/// <summary>
	/// The pattern that the text after the caret must match, or <see langword="null"/> to accept any text.
	/// </summary>
	public Regex? AfterText { get; init; }

	/// <summary>
	/// The pattern that the line above the caret's line must match, or <see langword="null"/> to accept any line.
	/// </summary>
	public Regex? PreviousLineText { get; init; }

	/// <summary>What the line break does when the rule applies.</summary>
	public EnterAction Action { get; init; }
}
