using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;

/// <summary>
/// Navigates a <see cref="CodeEditor"/> to a definition that <see cref="DefinitionResolver"/> resolves.
/// </summary>
/// <remarks>
/// <para>
/// The navigation policy lives in the neutral <see cref="DefinitionResolver"/>. It decides which provider
/// answers which probe, when a probe resolves to no navigation, and whether a location applies to the document
/// the request was resolved from.
/// </para>
/// <para>
/// This type owns the thread-affinity check, the captured document snapshot, the staleness check
/// of the asynchronous forms, the marshaling of the resolver calls to the editor's thread, and the caret
/// and scroll application.
/// </para>
/// <list type="bullet">
/// <item><description>A resolved in-document position moves the caret without selecting text.</description></item>
/// <item>
/// <description>
/// A location that names another document goes to the caller's optional cross-file callback, or is reported
/// as not navigated when the callback is omitted, because opening the target document stays host-owned.
/// </description>
/// </item>
/// <item>
/// <description>
/// A navigation that shows its target is a jump of the history attached to the editor,
/// which <see cref="CodeEditorNavigationExtensions.AttachNavigationHistory"/> describes.
/// </description>
/// </item>
/// <item>
/// <description>
/// A request that finds no location, a stale or canceled request, and a callback that reports no navigation leave
/// the history as it was.
/// </description>
/// </item>
/// </list>
/// <para>
/// Every entry point runs on the thread that owns the editor,
/// and it applies a within-document target only while the document still carries the captured snapshot. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesNavigationGuide.md#definition-navigation">guide</see>
/// owns the caret placement, the thread marshaling, and the cancellation rules.
/// </para>
/// </remarks>
public static class CodeEditorDefinitionExtensions
{
	// The shared body of every asynchronous entry point: the thread-affinity and cancellation checks, the
	// captured document snapshot and version, and the applied target are identical; only the resolver that
	// produces the target differs. The document, its snapshot, and its version are captured in one
	// editor-thread turn, so the version stamp describes exactly the text the resolver receives.
	private static async Task<bool> NavigateToDefinitionAsync(
		CodeEditor editor,
		DocumentUri documentUri,
		Func<ITextSnapshot, CancellationToken, Task<DefinitionNavigationTarget?>> resolveAsync,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync,
		CancellationToken cancellationToken
	)
	{
		editor.Dispatcher.VerifyAccess();
		cancellationToken.ThrowIfCancellationRequested();

		if (!editor.HasDocument)
			return false;

		// The stamp and the lazy snapshot are taken in one turn of the editor thread, so the stamp describes exactly the text the resolver receives.
		// The snapshot is cheap to take, and the text is materialized only if the resolver reads it, which can happen off the editor thread.
		long version = editor.EditTarget.CaptureVersion();
		ITextSnapshot snapshot = editor.CaptureSnapshot();

		DefinitionNavigationTarget? target = await resolveAsync(snapshot, cancellationToken).ConfigureAwait(true);

		return await ApplyTargetAsync(editor, documentUri, version, target, tryNavigateToOtherDocumentAsync, cancellationToken)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves the definition of the symbol at the specified offset through a definition provider and navigates to it.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the request carries it.</param>
	/// <param name="provider">
	/// The provider that resolves the definition, for example a language-server provider.
	/// </param>
	/// <param name="offset">
	/// The zero-based document offset to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a definition in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the provider request.</param>
	/// <returns>
	/// <see langword="true"/> when a definition location was found
	/// and navigation succeeded; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The entry point for a host with an <see cref="IDefinitionProvider"/>, a language-server provider included:
	/// the request names the identifier at the offset and carries the offset, so a provider that resolves
	/// by name and one that resolves by position both answer (<see cref="DefinitionResolver.ResolveAtOffsetAsync"/>).
	/// A location that names <paramref name="documentUri"/>, which a language server returns for a definition
	/// in the same file, moves the caret in this editor instead of reaching the cross-file callback.
	/// </remarks>
	public static async Task<bool> GoToDefinitionAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		IDefinitionProvider provider,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);

		return await NavigateToDefinitionAsync(
				editor,
				documentUri,

				resolveAsync: (snapshot, token) =>
					DefinitionResolver.ResolveAtOffsetAsync(
						getDefinitionAsync: (request, resolverToken) =>
							editor.Dispatcher.Invoke(() => provider.GetDefinitionAsync(request, resolverToken)),

						documentUri,
						snapshot,
						offset,
						cancellationToken: token
					),

				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves the type of the symbol at the specified offset through a type definition provider and navigates to it.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the request carries it.</param>
	/// <param name="provider">
	/// The provider that resolves the type definition, for example a language-server provider.
	/// </param>
	/// <param name="offset">
	/// The zero-based document offset to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a location in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the provider request.</param>
	/// <returns>
	/// <see langword="true"/> when the provider answered a location
	/// and navigation succeeded; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request, the thread marshaling and the staleness check are those of <see cref="GoToDefinitionAsync"/>.
	/// </remarks>
	public static async Task<bool> GoToTypeDefinitionAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		ITypeDefinitionProvider provider,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);

		return await GoToLocationAsync(
				editor,
				documentUri,
				resolverAsync: provider.GetTypeDefinitionAsync,
				offset,
				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves the declaration of the symbol at the specified offset through a declaration provider and navigates
	/// to it.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the request carries it.</param>
	/// <param name="provider">
	/// The provider that resolves the declaration, for example a language-server provider.
	/// </param>
	/// <param name="offset">
	/// The zero-based document offset to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a location in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the provider request.</param>
	/// <returns>
	/// <see langword="true"/> when the provider answered a location
	/// and navigation succeeded; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request, the thread marshaling and the staleness check are those of <see cref="GoToDefinitionAsync"/>.
	/// </remarks>
	public static async Task<bool> GoToDeclarationAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		IDeclarationProvider provider,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);

		return await GoToLocationAsync(
				editor,
				documentUri,
				resolverAsync: provider.GetDeclarationAsync,
				offset,
				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves the implementations of the symbol at the specified offset and navigates to the one there is.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the request carries it.</param>
	/// <param name="provider">
	/// The provider that resolves the implementations, for example a language-server provider.
	/// </param>
	/// <param name="offset">
	/// The zero-based document offset to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a location in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the provider request.</param>
	/// <returns>
	/// The applicable implementation locations, which are empty when the provider answered none, and whether the editor
	/// navigated. The editor navigates only when there is exactly one location, so the host shows the list when
	/// <see cref="ImplementationNavigationResult.Navigated"/> is <see langword="false"/> and the list is not empty: the
	/// provider answered several, or the one location could not be navigated to.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The request, the thread marshaling and the staleness check are those of <see cref="GoToDefinitionAsync"/>.
	/// A location whose in-document position the snapshot cannot hold is left out of the list.
	/// </remarks>
	public static async Task<ImplementationNavigationResult> GoToImplementationAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		IImplementationProvider provider,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);

		editor.Dispatcher.VerifyAccess();
		cancellationToken.ThrowIfCancellationRequested();

		if (!editor.HasDocument)
			return new ImplementationNavigationResult([], navigated: false);

		long version = editor.EditTarget.CaptureVersion();
		ITextSnapshot snapshot = editor.CaptureSnapshot();

		IReadOnlyList<DefinitionNavigationTarget> targets = await DefinitionResolver
			.ResolveManyAtOffsetAsync(
				getLocationsAsync: (request, token) => editor.Dispatcher.Invoke(() => provider.GetImplementationsAsync(request, token)),
				documentUri,
				snapshot,
				offset,
				cancellationToken
			)
			.ConfigureAwait(true);

		bool navigated =
			targets.Count == 1
			&& await ApplyTargetAsync(editor, documentUri, version, target: targets[0], tryNavigateToOtherDocumentAsync, cancellationToken)
				.ConfigureAwait(true);

		return new ImplementationNavigationResult([.. targets.Select(target => target.Location)], navigated);
	}

	private static async Task<bool> GoToLocationAsync(
		CodeEditor editor,
		DocumentUri documentUri,
		Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> resolverAsync,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync,
		CancellationToken cancellationToken
	)
	{
		return await NavigateToDefinitionAsync(
				editor,
				documentUri,

				resolveAsync: (snapshot, token) =>
					DefinitionResolver.ResolveAtOffsetAsync(
						getDefinitionAsync: (request, resolverToken) => editor.Dispatcher.Invoke(() => resolverAsync(request, resolverToken)),
						documentUri,
						snapshot,
						offset,
						cancellationToken: token
					),

				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves the symbol at the specified offset through an asynchronous hover resolver and navigates
	/// to its definition.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the resolver requests carry it.</param>
	/// <param name="getDefinitionAsync">The callback that resolves definition locations asynchronously.</param>
	/// <param name="getHoverAsync">The callback that resolves the hovered symbol asynchronously.</param>
	/// <param name="offset">
	/// The zero-based document offset to resolve, including the offset at the end of the document.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a definition in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the resolver requests.</param>
	/// <returns>
	/// <see langword="true"/> when a definition location was found
	/// and navigation succeeded; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>, <paramref name="getDefinitionAsync"/>,
	/// or <paramref name="getHoverAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The entry point for a host
	/// whose hover names the symbol through <see cref="HoverInformation.SymbolName"/>, such as an in-process provider
	/// that resolves a definition by name. A language-server hover names no symbol, so against a server this form
	/// navigates nowhere and a host calls <see cref="GoToDefinitionAsync"/> instead. The definition resolver receives
	/// the symbol with the hovered offset, and the document snapshot is captured once per definition navigation;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for the thread marshaling and the staleness check
	/// a within-document target passes.
	/// </remarks>
	public static async Task<bool> GoToDefinitionByHoverAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> getDefinitionAsync,
		Func<HoverRequest, CancellationToken, Task<HoverInformation?>> getHoverAsync,
		int offset,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(getDefinitionAsync);
		ArgumentNullException.ThrowIfNull(getHoverAsync);

		ArgumentNullException.ThrowIfNull(documentUri);

		// The resolver calls are dispatched onto the editor's thread, which the documented affinity
		// guarantee requires; the resolver applies the shared policy to the captured snapshot.
		return await NavigateToDefinitionAsync(
				editor,
				documentUri,

				resolveAsync: (snapshot, token) =>
					HoverDefinitionResolver.ResolveAsync(
						getDefinitionAsync: (request, resolverToken) =>
							editor.Dispatcher.Invoke(() => getDefinitionAsync(request, resolverToken)),

						getHoverAsync: (request, resolverToken) => editor.Dispatcher.Invoke(() => getHoverAsync(request, resolverToken)),
						documentUri,
						snapshot,
						offset,
						cancellationToken: token
					),

				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	/// <summary>
	/// Resolves and navigates to the definition of the supplied symbol name through an asynchronous
	/// definition resolver.
	/// </summary>
	/// <param name="editor">The editor to navigate.</param>
	/// <param name="documentUri">The URI of the document the editor shows; the resolver request carries it.</param>
	/// <param name="getDefinitionAsync">The callback that resolves definition locations asynchronously.</param>
	/// <param name="symbolName">
	/// The symbol name to resolve; a <see langword="null"/> or whitespace-only name reports not navigated.
	/// </param>
	/// <param name="discriminator">
	/// The optional language-specific discriminator that disambiguates the symbol's definition.
	/// </param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// An optional callback that navigates to a definition in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the resolver request.</param>
	/// <returns>
	/// <see langword="true"/> when a definition location was found
	/// and navigation succeeded; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/>,
	/// or <paramref name="getDefinitionAsync"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>,
	/// or <paramref name="tryNavigateToOtherDocumentAsync"/> returned a <see langword="null"/> task.
	/// </exception>
	/// <exception cref="OperationCanceledException">The operation was canceled.</exception>
	/// <remarks>
	/// The entry point for a name-catalog provider that resolves a symbol
	/// without a position, so the request carries no caret offset. A language-server provider resolves by position
	/// and answers no definition without an offset, so against a server this form never navigates and a host
	/// calls <see cref="GoToDefinitionAsync"/> instead. See <see cref="CodeEditorDefinitionExtensions"/> for the thread
	/// marshaling and the staleness check a within-document target passes.
	/// </remarks>
	public static async Task<bool> GoToDefinitionBySymbolAsync(
		this CodeEditor editor,
		DocumentUri documentUri,
		Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> getDefinitionAsync,
		string? symbolName,
		DefinitionDiscriminator? discriminator = null,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync = null,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(getDefinitionAsync);

		ArgumentNullException.ThrowIfNull(documentUri);

		return await NavigateToDefinitionAsync(
				editor,
				documentUri,

				resolveAsync: (snapshot, token) =>
					string.IsNullOrWhiteSpace(symbolName)
						? Task.FromResult<DefinitionNavigationTarget?>(null)
						: DefinitionResolver.ResolveFromSymbolAsync(
							getDefinitionAsync: (request, resolverToken) =>
								editor.Dispatcher.Invoke(() => getDefinitionAsync(request, resolverToken)),

							documentUri,
							snapshot,
							symbolName,
							discriminator,
							cancellationToken: token
						),

				tryNavigateToOtherDocumentAsync,
				cancellationToken
			)
			.ConfigureAwait(true);
	}

	// A target without a navigation start names another document, and its coordinates are not checked, because they address that other document.
	// The host opens that document through the callback, on the editor's thread like the resolvers. An in-document target is applied only while the
	// captured document still carries the snapshot the resolver evaluated.
	private static async Task<bool> ApplyTargetAsync(
		CodeEditor editor,
		DocumentUri documentUri,
		long version,
		DefinitionNavigationTarget? target,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync,
		CancellationToken cancellationToken
	)
	{
		if (target is null)
			return false;

		// Each callback checks the token first, so a navigation that a later click or a disposal canceled applies nothing, even when its resolver ignored the token.
		bool canceled = false;

		if (target.NavigationStart is not { } start)
		{
			if (tryNavigateToOtherDocumentAsync is null)
				return false;

			// The host callback is invoked on the editor's thread through a non-blocking hop, so a busy dispatcher cannot deadlock this
			// continuation, and the returned task is awaited afterwards.
			Task<bool>? navigation = null;
			NavigationStep? jump = null;

			// A navigation that applies its target is a jump of the history attached to the editor.
			// The step begins in the callback that checks the token, before the host opens another document, and it ends without a record when the host reports that it did not.
			try
			{
				await editor
					.Dispatcher.InvokeAsync(
						() =>
						{
							canceled = cancellationToken.IsCancellationRequested;

							if (canceled)
								return;

							jump = editor.BeginJump(documentUri);
							navigation = tryNavigateToOtherDocumentAsync(target.Location, cancellationToken);
						},

						CancellationToken.None
					)
					.ConfigureAwait(true);

				if (canceled)
					throw new OperationCanceledException(cancellationToken);

				// A callback that returns no task violates the delegate contract, which no caller can act on as a parameter error, so it is reported as an
				// invalid operation. A callback that throws propagates to the caller, exactly like the resolver callbacks.
				if (navigation is null)
					throw new InvalidOperationException("The cross-file definition navigation callback returned a null task.");

				bool shown = await navigation.ConfigureAwait(true);

				if (shown)
					jump?.Complete();

				return shown;
			}
			finally
			{
				jump?.Dispose();
			}
		}

		// The cancellation and currency checks and the application are marshaled as one dispatcher callback
		// through a non-blocking hop, so no edit or later click can interleave between them and a busy
		// dispatcher cannot deadlock this continuation.
		bool navigated = false;

		await editor
			.Dispatcher.InvokeAsync(
				() =>
				{
					canceled = cancellationToken.IsCancellationRequested;

					if (canceled || !IsCurrentVersion(editor, version))
						return;

					using NavigationStep? jump = editor.BeginJump(documentUri);

					navigated = ApplyPosition(editor, start);

					if (navigated)
						jump?.Complete();
				},

				CancellationToken.None
			)
			.ConfigureAwait(true);

		if (canceled)
			throw new OperationCanceledException(cancellationToken);

		return navigated;
	}

	// Determines whether the editor still carries the text a location was resolved from. The stamp of the edit target advances with every
	// change of the text and with every replacement of the document, so an unchanged stamp proves the resolver evaluated text that the editor still
	// holds.
	private static bool IsCurrentVersion(CodeEditor editor, long version) => editor.EditTarget.CaptureVersion() == version;

	private static bool ApplyPosition(CodeEditor editor, TextPosition start)
	{
		// CreateCaretLocation clamps the line and column and creates a zero-length selection, so the caret is placed without selecting the line, and
		// typing after a definition navigation replaces nothing. The location names no document, because the caret is placed at once and the document URI
		// is not inspected.
		NavigationLocation navigationLocation = editor.CreateCaretLocation(
			documentUri: null,
			lineNumber: start.Line + 1,
			// The column addition saturates, so a start character at int.MaxValue clamps to the line end instead of overflowing into a negative column.
			columnNumber: (int)Math.Min((long)start.Character + 1, int.MaxValue)
		);

		editor.ApplyLocation(navigationLocation);
		return true;
	}
}
