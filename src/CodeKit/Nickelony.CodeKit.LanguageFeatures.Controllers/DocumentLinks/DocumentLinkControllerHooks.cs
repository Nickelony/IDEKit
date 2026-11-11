using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;

/// <summary>Groups the required and optional host hooks used by the <see cref="DocumentLinkController"/>.</summary>
/// <param name="GetText">Returns the current text of the document, which a request sends to the provider.</param>
/// <param name="ShowLinks">
/// Shows the links of a new answer in the editor, for example as underlined ranges. The controller calls it with the links in the order
/// of the answer, an empty list included, and the ranges address the text that <paramref name="GetText"/> returned when the request started.
/// </param>
/// <param name="TryOpenAsync">
/// Opens the target of a link, whatever that means to the host: a document in a tab, a URL in a browser. It reports whether the host
/// opened the target, and a host that does not serve the scheme of the target answers <see langword="false"/>.
/// </param>
/// <param name="Detach">
/// The optional hook that releases the editor wiring, which the controller calls once, from <see cref="DocumentLinkController.Dispose"/>.
/// </param>
/// <remarks>
/// The controller runs <paramref name="GetText"/>, <paramref name="ShowLinks"/> and <paramref name="Detach"/> on its dispatcher thread.
/// A hook should not throw: a failure that escapes one of those is contained and logged, while a failure of <paramref name="TryOpenAsync"/>
/// reaches the caller of <see cref="DocumentLinkController.OpenAsync"/>. The controller rejects a <see cref="GetText"/>,
/// <see cref="ShowLinks"/> or <see cref="TryOpenAsync"/> that is <see langword="null"/>.
/// </remarks>
public readonly record struct DocumentLinkControllerHooks(
	Func<string> GetText,
	Action<IReadOnlyList<DocumentLink>> ShowLinks,
	Func<DocumentUri, CancellationToken, Task<bool>> TryOpenAsync,
	Action? Detach = null
);
