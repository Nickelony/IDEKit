using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Formatting;

/// <summary>
/// Computes the edits that format around the caret after a character was typed, without applying them.
/// </summary>
/// <remarks>
/// The rules of <see cref="IFormattingProvider"/> apply: an implementation is safe to call from any thread,
/// touches no UI state, rejects a <see langword="null"/> request with <see cref="ArgumentNullException"/>
/// and observes the cancellation token. A provider that names the characters it formats
/// on also implements <see cref="IOnTypeFormattingTriggerCharacters"/>.
/// </remarks>
public interface IOnTypeFormattingProvider
{
	/// <summary>Returns the edits that format around the caret.</summary>
	/// <param name="request">
	/// The document after the typed character, the caret, the character and the formatting options.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The workspace edit to apply, or <see langword="null"/> when on-type formatting is unsupported or no changes
	/// are available.
	/// </returns>
	Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default);
}
