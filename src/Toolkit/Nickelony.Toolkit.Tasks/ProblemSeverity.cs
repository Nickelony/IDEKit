namespace Nickelony.Toolkit.Tasks;

/// <summary>How serious a problem that a matcher found in the output of a tool is.</summary>
/// <remarks>
/// The three members are the whole set, so a host that switches over the enum needs no branch for a later member: every severity word
/// of a pattern maps to one of them, and a word that names none takes <see cref="ProblemMatcher.DefaultSeverity"/>.
/// </remarks>
public enum ProblemSeverity
{
	/// <summary>The tool reported a failure.</summary>
	Error = 1,

	/// <summary>The tool reported something that needs attention and did not fail.</summary>
	Warning = 2,

	/// <summary>The tool reported a note.</summary>
	Information = 3,
}
