using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Rename;

/// <summary>Computes the edits that rename a symbol, without applying them.</summary>
/// <remarks>
/// Implementations must be safe to call from any thread and must not touch UI state.
/// Implementations reject a <see langword="null"/> request with <see cref="ArgumentNullException"/>, and the call
/// observes the supplied cancellation token. A host that wants the user to see the changes before they apply passes
/// the edit to <see cref="RenamePreviewBuilder"/>.
/// </remarks>
public interface IRenameProvider
{
	/// <summary>
	/// Checks whether the symbol at the requested offset can be renamed, and returns the range and the name to show
	/// in the prompt.
	/// </summary>
	/// <param name="request">The document and the symbol position.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// A result that states how the check ended: the symbol's range and placeholder, a position that cannot be renamed
	/// together with the explanation of the language server, a provider that cannot prepare a rename,
	/// a request that got no answer, or a canceled request.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A host asks before it prompts for a new name, so the user learns that a position cannot be renamed
	/// before typing one.
	/// </para>
	/// <para>
	/// The default implementation answers <see cref="RenamePreparationOutcome.Unsupported"/>, so an existing provider
	/// compiles unchanged.
	/// </para>
	/// </remarks>
	Task<RenamePreparationResult> PrepareRenameAsync(RenamePreparationRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		return Task.FromResult(
			cancellationToken.IsCancellationRequested ? RenamePreparationResult.Canceled() : RenamePreparationResult.Unsupported()
		);
	}

	/// <summary>Returns the edits that rename the symbol at the requested offset.</summary>
	/// <param name="request">The document, symbol position, and replacement name.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>
	/// The workspace edit to apply, or <see langword="null"/> when rename is unsupported, the requested name is invalid
	/// (for example blank), no changes are available, or the provider's edit contains file operations that the host
	/// did not ask for.
	/// </returns>
	/// <remarks>
	/// A provider returns
	/// a file operation as a <see cref="ResourceOperation"/> step of <see cref="WorkspaceEdit.Changes"/> only to a host
	/// that opted in. The preview of <see cref="RenamePreviewBuilder"/> lists the text changes alone, so a host
	/// that shows the file operations reads them from the edit.
	/// </remarks>
	Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default);
}
