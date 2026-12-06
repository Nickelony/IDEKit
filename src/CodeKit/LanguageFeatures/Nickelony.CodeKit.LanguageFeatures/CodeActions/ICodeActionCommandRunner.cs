namespace Nickelony.CodeKit.LanguageFeatures.CodeActions;

/// <summary>Runs the command of a code action, a code lens or a completion item after the edits are applied.</summary>
/// <remarks>
/// A provider implements this contract beside <see cref="ICodeActionProvider"/> when its actions
/// can carry a <see cref="CodeActionCommand"/>, and it offers an action only when it can run the action's command.
/// The command may change documents on its own account, for example by asking the host to apply an edit,
/// so the caller runs it after it applied <see cref="CodeAction.Edit"/> and not before. A completion item carries
/// its command in <see cref="Completion.CompletionItem.Command"/>, and the caller runs it after the commit.
/// The caller starts a run for one chosen item, on the UI thread. An implementation is safe to call from any thread,
/// does not block the caller's thread and does not touch UI state, as <see cref="ICodeActionProvider"/> requires.
/// Members added after 1.0 arrive as default interface members, so a runner that the host wrote keeps compiling.
/// </remarks>
public interface ICodeActionCommandRunner
{
	/// <summary>Runs the command.</summary>
	/// <param name="command">The command of an action that this provider offered.</param>
	/// <param name="cancellationToken">A token that can cancel the run.</param>
	/// <returns>
	/// <see langword="true"/> when the provider ran the command; otherwise, <see langword="false"/>,
	/// for example when the command is not one of its own, the server is unavailable, or the server rejected
	/// the command.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	Task<bool> TryRunAsync(CodeActionCommand command, CancellationToken cancellationToken = default);
}
