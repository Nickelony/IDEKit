namespace Nickelony.CodeKit.Editor.Languages;

/// <summary>
/// Carries the issue of a language file out of the reading steps to the entry point, which turns it into a result
/// or into the <see cref="FormatException"/> of the throwing form.
/// </summary>
internal sealed class LanguageFormatException : Exception
{
	internal LanguageFormatException(string member, string message, Exception? cause = null)
		: base(message, cause)
	{
		Issue = new LanguageReadIssue(message, member) { Exception = cause };
	}

	internal LanguageReadIssue Issue { get; }
}
