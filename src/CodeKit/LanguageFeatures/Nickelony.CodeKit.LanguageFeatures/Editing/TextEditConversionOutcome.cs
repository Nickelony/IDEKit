namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>Describes how the conversion of language-server text edits to a validated offset batch ended.</summary>
/// <remarks>
/// The enum can grow as the conversion learns another way to end, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum TextEditConversionOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every edit mapped to an offset range and the batch validated.</summary>
	Converted = 1,

	/// <summary>An edit ends before it starts.</summary>
	InvalidRange = 2,

	/// <summary>The edits overlap or otherwise conflict, so the batch is rejected in full.</summary>
	Conflict = 3,
}
