using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentLinkController"/>.</summary>
/// <remarks>
/// The controller runs <see cref="GetText"/>, <see cref="ShowLinks"/> and <see cref="Detach"/>
/// on its dispatcher thread. A hook should not throw: a failure that escapes one of those is contained and logged,
/// while a failure of <see cref="TryOpenAsync"/> reaches the caller of <see cref="DocumentLinkController.OpenAsync"/>.
/// The controller rejects a <see cref="GetText"/>, <see cref="ShowLinks"/> or <see cref="TryOpenAsync"/>
/// that is <see langword="null"/>.
/// </remarks>
public sealed class DocumentLinkControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Shows the links of a new answer in the editor, for example as underlined ranges.</summary>
	/// <remarks>
	/// The controller calls it with the links in the order of the answer, an empty list included, and the ranges
	/// address the text that <see cref="GetText"/> returned when the request started.
	/// </remarks>
	public required Action<IReadOnlyList<DocumentLink>> ShowLinks { get; init; }

	/// <summary>
	/// Opens the target of a link, whatever that means to the host: a document in a tab, a URL in a browser.
	/// </summary>
	/// <remarks>
	/// It reports whether the host opened the target, and a host that does not serve the scheme of the target
	/// answers <see langword="false"/>.
	/// </remarks>
	public required Func<DocumentUri, CancellationToken, Task<bool>> TryOpenAsync { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="DocumentLinkController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
