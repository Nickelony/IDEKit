using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Groups the required host hooks used by the <see cref="CodeActionController"/>.</summary>
/// <param name="BuildRequest">
/// Builds the provider request for an editor context, or returns <see langword="null"/> to veto the request,
/// which clears the published actions until the next context change.
/// </param>
/// <param name="ApplyEditAsync">
/// Applies the edit of the invoked action on the dispatcher thread, after the provider resolved an action
/// that it offered without an edit, and completes with <see langword="true"/> when the host applied it. An action without an edit
/// never reaches the hook. A <see langword="false"/> answer means the host refused the edit: the controller logs it with the title
/// of the action and ends the run with <see cref="CodeActionRunOutcome.EditRefused"/> without running the command.
/// </param>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Host hooks should not throw. A failure inside <see cref="ApplyEditAsync"/> or the provider
/// call is contained and logged, and a failure that escapes <see cref="BuildRequest"/> is contained, logged,
/// and clears the published actions for the current context.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="BuildRequest"/> runs on the dispatcher thread for every settled
/// context and for <see cref="CodeActionController.RequestAsync"/>. A <see langword="null"/> result vetoes the request,
/// for example for a document the host does not serve or a caret position it does not ask about.
/// </description>
/// </item>
/// <item>
/// <description>
/// <see cref="ApplyEditAsync"/> applies the edit only. The provider runs the action's command
/// after the hook completes with <see langword="true"/>, and not when the hook answers <see langword="false"/> or throws.
/// An action that carries only a command skips the hook, and its command runs without one.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller refuses an action when the editor's text differs from the action's text, so the hook needs
/// no staleness check of its own. A host that applies the edit asynchronously still relies on a version-validated edit
/// pipeline for text that changes after the hook starts.
/// </description>
/// </item>
/// <item>
/// <description>
/// The token of <see cref="ApplyEditAsync"/> is canceled when the caller of <see cref="CodeActionController.RunAsync"/>
/// cancels its token or the controller is disposed, so a host can stop work that would otherwise outlive the run.
/// A failure of the hook is contained and logged.
/// </description>
/// </item>
/// <item>
/// <description>
/// The controller rejects a hook that is <see langword="null"/>
/// with an <see cref="ArgumentNullException"/>. <see langword="default"/>, an explicit <see langword="null"/>,
/// and an object initializer that omits a hook all produce one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <c>BuildRequest</c> that captures a document URI serves that one document,
/// as the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
/// says.
/// </description>
/// </item>
/// </list>
/// </remarks>
public readonly record struct CodeActionControllerHooks(
	Func<CodeActionEditorContext, CodeActionRequest?> BuildRequest,
	Func<WorkspaceEdit, CancellationToken, Task<bool>> ApplyEditAsync
);
