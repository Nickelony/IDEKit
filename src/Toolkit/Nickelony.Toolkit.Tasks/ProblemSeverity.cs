namespace Nickelony.Toolkit.Tasks;

/// <summary>How serious a problem that a matcher found in the output of a tool is.</summary>
public enum ProblemSeverity
{
	/// <summary>The tool reported a failure.</summary>
	Error = 1,

	/// <summary>The tool reported something that needs attention and did not fail.</summary>
	Warning = 2,

	/// <summary>The tool reported a note.</summary>
	Information = 3,
}
