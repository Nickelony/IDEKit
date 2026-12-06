namespace Nickelony.CodeKit.LanguageFeatures.Completion;

/// <summary>
/// Describes a completion provider that names the characters which open completion at once when they are typed.
/// </summary>
/// <remarks>
/// The editor completion controller reads the characters from its provider each time a character is typed,
/// so a provider whose characters arrive later, such as a language server that names them once its session starts,
/// answers an empty list until then, and a character typed before then opens nothing. A provider without this interface
/// opens completion only on typed word characters.
/// Members added after 1.0 arrive as default interface members, so a provider that the host wrote keeps compiling.
/// </remarks>
public interface ICompletionTriggerCharacters
{
	/// <summary>
	/// The characters that open completion when typed, or an empty list when the provider names none.
	/// </summary>
	IReadOnlyList<char> TriggerCharacters { get; }
}
