namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>
/// Describes an on-type formatting provider that names the characters which trigger formatting when they are typed.
/// </summary>
/// <remarks>
/// The editor reads the characters each time a character is typed, so a provider whose characters arrive later,
/// such as a language server that names them once its session starts, answers an empty list until then, and a character
/// typed before then formats nothing.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface IOnTypeFormattingTriggerCharacters
{
	/// <summary>
	/// The characters that trigger on-type formatting when typed, or an empty list when the provider names none.
	/// </summary>
	IReadOnlyList<char> TriggerCharacters { get; }
}
