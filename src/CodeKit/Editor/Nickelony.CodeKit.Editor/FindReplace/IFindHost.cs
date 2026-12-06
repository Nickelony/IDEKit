using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.FindReplace;

/// <summary>What a find bar needs from the application around it: the blocks of the document and the scopes that reach past it.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A bar of one editor knows its document, its selection and its matches, and nothing about the other documents of an application.
/// </description>
/// </item>
/// <item>
/// <description>
/// The host of the bar answers for the blocks of the language and for the scopes that span documents:
/// <see cref="FindScopeKind.OpenDocuments"/> and <see cref="FindScopeKind.Project"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A bar without a host lists the scopes <see cref="FindScopeKind.Selection"/> and <see cref="FindScopeKind.CurrentDocument"/> only.
/// </description>
/// </item>
/// <item><description>The members run on the thread of the editor.</description></item>
/// <item>
/// <description>
/// Each task member takes the token of the call, which the bar cancels when it closes, when its host changes and when
/// its document changes, besides the token of the caller of the bar. A canceled call may throw
/// <see cref="OperationCanceledException"/>, and the bar contains the one that it caused itself. A host that continues a
/// search by showing another document in the same editor swaps the document of the bar, which cancels the token, so
/// it observes the token only before it swaps.
/// </description>
/// </item>
/// <item>
/// <description>
/// A bar calls one member that returns a task at a time, and drops a key or a click that would call the host while one runs,
/// so no member is called again before its task completes.
/// </description>
/// </item>
/// <item>
/// <description>
/// A fault of a call that a key, a button or a menu item started reaches the unhandled-exception path of the dispatcher, and
/// a fault of a call that a member of the bar started reaches the caller of that member.
/// </description>
/// </item>
/// </list>
/// <para>
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </para>
/// </remarks>
public interface IFindHost
{
	/// <summary>Tells whether the host offers a scope that spans documents.</summary>
	/// <param name="kind">The scope.</param>
	/// <returns><see langword="true"/> when the bar lists the scope.</returns>
	bool Supports(FindScopeKind kind);

	/// <summary>Finds the block that a find can be limited to around an offset.</summary>
	/// <param name="offset">The offset of the caret.</param>
	/// <returns>The innermost block that holds the offset, or <see langword="null"/> when the language has none there.</returns>
	FindBlock? GetBlock(int offset);

	/// <summary>
	/// Moves a search past the end of the document of the bar: the host opens the next document that has a match and selects
	/// its first match, or its last match when the search goes backwards.
	/// </summary>
	/// <param name="kind">The scope that spans documents.</param>
	/// <param name="state">The state of the bar, which the bar of the other document takes over.</param>
	/// <param name="forward">Whether the search goes toward the end of the documents.</param>
	/// <param name="cancellationToken">A token that cancels the call when the bar or its caller gives the search up.</param>
	/// <returns>
	/// <see langword="true"/> when another document was opened with a match selected;
	/// <see langword="false"/> when no other document has a match.
	/// </returns>
	/// <exception cref="OperationCanceledException">The call was canceled through <paramref name="cancellationToken"/>.</exception>
	Task<bool> TryContinueInOtherDocumentAsync(FindScopeKind kind, FindBarState state, bool forward, CancellationToken cancellationToken);

	/// <summary>Lists the matches of a scope where the application lists results.</summary>
	/// <param name="kind">The scope.</param>
	/// <param name="state">The state of the bar.</param>
	/// <param name="range">
	/// The range of the document for <see cref="FindScopeKind.CurrentBlock"/> and <see cref="FindScopeKind.Selection"/>;
	/// otherwise, <see langword="null"/>.
	/// </param>
	/// <param name="cancellationToken">A token that cancels the call when the bar or its caller gives the search up.</param>
	/// <returns>A task that completes when the results are listed.</returns>
	/// <exception cref="OperationCanceledException">The call was canceled through <paramref name="cancellationToken"/>.</exception>
	Task FindAllAsync(FindScopeKind kind, FindBarState state, TextRange? range, CancellationToken cancellationToken);

	/// <summary>Replaces the matches of a scope that spans documents.</summary>
	/// <param name="kind">The scope that spans documents.</param>
	/// <param name="state">The state of the bar, whose replace text and preserve-case switch decide the new text.</param>
	/// <param name="cancellationToken">A token that cancels the call when the bar or its caller gives the replace up.</param>
	/// <returns>The number of matches that were replaced; zero when the host asked the user and the user declined.</returns>
	/// <exception cref="OperationCanceledException">The call was canceled through <paramref name="cancellationToken"/>.</exception>
	/// <remarks>
	/// A replace across documents changes state, so a host observes the token only before it writes its first document,
	/// or ends with the count it wrote so far and does not throw once it has written: the bar cannot take back
	/// what a canceled call already replaced.
	/// </remarks>
	Task<int> ReplaceAllAsync(FindScopeKind kind, FindBarState state, CancellationToken cancellationToken);
}
