namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>Stores the rule that decides which typed characters open completion, and in which scopes.</summary>
/// <remarks>
/// <para>
/// The completion controller applies the rule
/// when a character is typed. A typed character that starts a word schedules a request in the <see cref="WordScopes"/>,
/// and a provider's trigger character requests completion at once, in every scope or only in the word scopes.
/// A scope of <see cref="CompletionScopeKinds.None"/> opens nothing. A host that starts every request
/// itself uses <see cref="Manual"/>. Each option validates itself when assigned.
/// </para>
/// <para>
/// Record equality compares <see cref="IsWordStart"/> and <see cref="AcceptsTriggerCharacter"/> by reference.
/// </para>
/// </remarks>
public sealed record CompletionTriggerPolicy
{
	private const CompletionScopeKinds AllScopes = CompletionScopeKinds.Code | CompletionScopeKinds.Comment | CompletionScopeKinds.StringLiteral;

	// Letters and underscores start a word, so a typed digit, such as one of a number, schedules no request.
	private static readonly Func<char, bool> s_isWordStart = static character => char.IsLetter(character) || character == '_';

	private static readonly Func<char, bool> s_acceptsEveryCharacter = static _ => true;

	private readonly CompletionScopeKinds _wordScopes = CompletionScopeKinds.Code;

	private readonly Func<char, bool> _isWordStart = s_isWordStart;
	private readonly Func<char, bool> _acceptsTriggerCharacter = s_acceptsEveryCharacter;

	/// <summary>
	/// The policy that schedules a request for a word character typed in code, and requests at once for a trigger
	/// character anywhere.
	/// </summary>
	public static CompletionTriggerPolicy Default { get; } = new();

	/// <summary>
	/// The policy under which no typed character opens completion, for a host that calls the controller's
	/// requests itself.
	/// </summary>
	public static CompletionTriggerPolicy Manual { get; } = new() { WordScopes = CompletionScopeKinds.None, AllowTriggerCharactersInEveryScope = false };

	/// <summary>
	/// The scopes in which a typed word character schedules a request; defaults to
	/// <see cref="CompletionScopeKinds.Code"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value holds a flag that <see cref="CompletionScopeKinds"/> does not define.
	/// </exception>
	public CompletionScopeKinds WordScopes
	{
		get => _wordScopes;
		init =>
			_wordScopes =
				(value & ~AllScopes) == 0
					? value
					: throw new ArgumentOutOfRangeException(
						nameof(WordScopes),
						value,
						"The value holds a flag that CompletionScopeKinds does not define."
					);
	}

	/// <summary>
	/// Whether a trigger character opens completion in every scope rather than only in the <see cref="WordScopes"/>;
	/// defaults to <see langword="true"/>, because a server can complete inside a string, such as a module path
	/// after a dot.
	/// </summary>
	/// <remarks>
	/// Every scope means every scope but <see cref="CompletionScopeKinds.None"/>, which a host answers where completion
	/// is off.
	/// </remarks>
	public bool AllowTriggerCharactersInEveryScope { get; init; } = true;

	/// <summary>
	/// Whether a typed character starts a word and so schedules a request; defaults to a letter or an underscore.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Func<char, bool> IsWordStart
	{
		get => _isWordStart;
		init => _isWordStart = value ?? throw new ArgumentNullException(nameof(IsWordStart));
	}

	/// <summary>
	/// Whether a one-character trigger character that the provider announces opens completion;
	/// defaults to every character.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A server can announce a space, a parenthesis or a quote, and each of them then requests completion.
	/// A host that wants only some of them rejects the others here. A rejected character still schedules a request
	/// when <see cref="IsWordStart"/> accepts it in a word scope.
	/// </remarks>
	public Func<char, bool> AcceptsTriggerCharacter
	{
		get => _acceptsTriggerCharacter;
		init => _acceptsTriggerCharacter = value ?? throw new ArgumentNullException(nameof(AcceptsTriggerCharacter));
	}
}
