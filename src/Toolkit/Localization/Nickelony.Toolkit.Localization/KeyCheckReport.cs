namespace Nickelony.Toolkit.Localization;

/// <summary>The result of a <see cref="LocalizationKeyCheck"/>.</summary>
/// <param name="Unresolved">The keys in use that no loaded file holds, in ordinal order.</param>
/// <param name="Unused">The keys of the files of the language that nothing uses, in ordinal order.</param>
public sealed record KeyCheckReport(IReadOnlyList<string> Unresolved, IReadOnlyList<string> Unused)
{
	/// <summary>Whether every key in use resolves.</summary>
	public bool IsComplete => Unresolved.Count == 0;
}
