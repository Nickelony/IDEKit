using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>Describes completion data that declares whether the producer preselected it.</summary>
/// <remarks>
/// The editor completion presenter reads the flag after an open or an in-place refresh
/// and selects a preselected item that survived the list's filtering, because the producer's explicit answer overrides
/// the editor's best-match ranking. The default data exposes its item's <see cref="CompletionItem.Preselect"/>;
/// custom data opts in like <see cref="ICompletionCommitCharacters"/>, and data without it is never preselected.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface ICompletionPreselection
{
	/// <summary>
	/// Whether the item should be selected over the best-matching item when it survives the list's filtering.
	/// </summary>
	bool Preselect { get; }
}
