using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Holds what an editor needs to know about a language beside its grammar, as Visual Studio Code's
/// <c>language-configuration.json</c> states it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="LanguageConfigurationParser"/> reads the file into this record, and each member feeds
/// the editor feature that already exists: <see cref="Comments"/> the comment toggles and the scope of auto-closing,
/// <see cref="Brackets"/> the bracket colors, <see cref="CreateAutoClosingOptions"/> the auto-closing service,
/// <see cref="CreateIndentationPolicy"/> the indentation strategy, <see cref="Folding"/> the folding providers
/// and <see cref="WordPattern"/> the providers that work on words. A member that a language leaves out stays empty,
/// so a configuration with no members changes nothing.
/// </para>
/// <para>
/// The record equality compares the patterns by reference, as <see cref="Regex"/> does.
/// </para>
/// </remarks>
public sealed record LanguageConfiguration
{
	private IReadOnlyList<BracketPair> _brackets = [];
	private IReadOnlyList<AutoClosingPair> _autoClosingPairs = [];
	private IReadOnlyList<LanguageOnEnterRule> _onEnterRules = [];

	/// <summary>The configuration of a language that declares nothing.</summary>
	public static LanguageConfiguration Default { get; } = new();

	/// <summary>The comment delimiters and string literals of the language; the default value finds neither.</summary>
	public CommentSyntax Comments { get; init; }

	/// <summary>
	/// The bracket pairs of the language that one character opens and one character closes, which bracket matching
	/// and coloring use.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list contains a pair whose characters are equal.</exception>
	/// <remarks>
	/// The assigned list is copied. A multi-character bracket such as <c>begin</c> and <c>end</c> has no place
	/// in a list of characters, and the reader skips it.
	/// </remarks>
	public IReadOnlyList<BracketPair> Brackets
	{
		get => _brackets;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			ReadOnlyCollection<BracketPair> copy = Array.AsReadOnly([.. value]);

			if (copy.Any(static pair => pair.Open == pair.Close))
				throw new ArgumentException("A bracket pair opens and closes with different characters.", nameof(value));

			_brackets = copy;
		}
	}

	/// <summary>
	/// The pairs that typing an opening token completes, and the pairs that wrap a selection when the opening token
	/// is typed over it.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list contains a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// The assigned list is copied. <see cref="AutoClosingPair.WrapSelection"/> carries the <c>surroundingPairs</c>
	/// of the file.
	/// </remarks>
	public IReadOnlyList<AutoClosingPair> AutoClosingPairs
	{
		get => _autoClosingPairs;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			ReadOnlyCollection<AutoClosingPair> copy = Array.AsReadOnly([.. value]);

			if (copy.Any(static pair => pair is null))
				throw new ArgumentException("The pair list must not contain null entries.", nameof(value));

			_autoClosingPairs = copy;
		}
	}

	/// <summary>
	/// The characters that allow auto-closing when they follow the caret, or <see langword="null"/> to take the preset
	/// of each pair's kind.
	/// </summary>
	public string? AutoCloseBefore { get; init; }

	/// <summary>
	/// The pattern that decides what a word of the language is, or <see langword="null"/> for letters,
	/// digits and underscores.
	/// </summary>
	public Regex? WordPattern { get; init; }

	/// <summary>
	/// The markers and the block rule that decide where the language folds,
	/// or <see langword="null"/> when it declares none.
	/// </summary>
	public LanguageFoldingRules? Folding { get; init; }

	/// <summary>
	/// The patterns that decide the indentation of a line, or <see langword="null"/> when the language declares none.
	/// </summary>
	public LanguageIndentationRules? IndentationRules { get; init; }

	/// <summary>
	/// The rules that choose the action of a line break by the text around the caret, tried in order;
	/// the first that applies wins.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned list is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The assigned list contains a <see langword="null"/> entry.</exception>
	/// <remarks>
	/// The assigned list is copied.
	/// </remarks>
	public IReadOnlyList<LanguageOnEnterRule> OnEnterRules
	{
		get => _onEnterRules;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			ReadOnlyCollection<LanguageOnEnterRule> copy = Array.AsReadOnly([.. value]);

			if (copy.Any(static rule => rule is null))
				throw new ArgumentException("The rule list must not contain null entries.", nameof(value));

			_onEnterRules = copy;
		}
	}

	/// <summary>
	/// Creates the auto-closing options of the language, with the scope of a position taken
	/// from <see cref="Comments"/>.
	/// </summary>
	/// <returns>
	/// Options whose pairs are <see cref="AutoClosingPairs"/>,
	/// so a language with none auto-closes nothing, and whose <see cref="AutoClosingOptions.GetScopeAt"/> classifies
	/// a position as code, a string literal or a comment.
	/// </returns>
	/// <remarks>
	/// The scope delegate keeps the scan of the last snapshot, so one question per keystroke costs one scan
	/// of the caret's line. It is safe to call from any thread, and a host that wants another scope source assigns
	/// its own with a <see langword="with"/> expression.
	/// </remarks>
	public AutoClosingOptions CreateAutoClosingOptions()
	{
		return new AutoClosingOptions
		{
			Pairs = AutoClosingPairs,
			AutoCloseBefore = AutoCloseBefore,
			GetScopeAt = Comments == default ? null : new ScopeCache(Comments).GetScopeAt,
		};
	}

	/// <summary>
	/// Creates the policy that indents a new line by <see cref="OnEnterRules"/> and <see cref="IndentationRules"/>.
	/// </summary>
	/// <returns>
	/// A policy that tries the on-enter rules first, then the indentation rules, and otherwise keeps the indentation
	/// of the line above. A host that continues comments wraps it in a <see cref="CommentContinuationPolicy"/>.
	/// </returns>
	public IIndentationPolicy CreateIndentationPolicy() => new LanguageIndentationPolicy(IndentationRules, OnEnterRules);

	// One probe serves the questions that one keystroke asks of one snapshot.
	private sealed class ScopeCache(CommentSyntax syntax)
	{
		private readonly object _gate = new();

		private ITextSnapshot? _snapshot;
		private AutoClosingScopeProbe? _probe;

		internal AutoClosingScopeKinds GetScopeAt(ITextSnapshot snapshot, int offset)
		{
			lock (_gate)
			{
				if (_probe is null || !ReferenceEquals(_snapshot, snapshot))
				{
					_snapshot = snapshot;
					_probe = new AutoClosingScopeProbe(snapshot, syntax);
				}

				return _probe.GetScopeAt(offset);
			}
		}
	}
}
