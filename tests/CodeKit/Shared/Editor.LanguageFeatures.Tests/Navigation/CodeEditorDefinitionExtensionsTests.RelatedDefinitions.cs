using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

public sealed partial class CodeEditorDefinitionExtensionsTests
{
	[TestMethod]
	public async Task GoToTypeDefinitionAsync_SendsTheNameAndTheOffsetAndMovesTheCaret()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		var provider = new RelatedProvider(single: LocationAt(3, 8, DocumentUri));
		int offset = DocumentText.IndexOf("bravo", StringComparison.Ordinal) + 2;

		using (hostWindow)
		{
			bool navigated = await editor
				.GetCodeEditor()
				.GoToTypeDefinitionAsync(DocumentUri, provider, offset, cancellationToken: TestContext.CancellationToken);

			Assert.IsTrue(navigated);
			Assert.AreEqual(DocumentText.IndexOf("charlie", StringComparison.Ordinal), editor.CaretOffset);
		}

		Assert.IsNotNull(provider.LastRequest);
		Assert.AreEqual("bravo", provider.LastRequest.SymbolName);
		Assert.AreEqual(offset, provider.LastRequest.SymbolOffset);
		Assert.AreEqual("typeDefinition", provider.LastKind);
	}

	[TestMethod]
	public async Task GoToDeclarationAsync_ALocationInAnotherDocument_ReachesTheCallback()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		DefinitionLocation? reported = null;
		DefinitionLocation location = LocationAt(2, documentUri: TestDocumentUris.Of("other.txt"));

		using (hostWindow)
		{
			bool navigated = await editor
				.GetCodeEditor()
				.GoToDeclarationAsync(
					DocumentUri,
					provider: new RelatedProvider(single: location),
					offset: 0,

					tryNavigateToOtherDocumentAsync: (found, _) =>
					{
						reported = found;
						return Task.FromResult(true);
					},

					cancellationToken: TestContext.CancellationToken
				);

			Assert.IsTrue(navigated);
		}

		Assert.AreSame(location, reported);
	}

	[TestMethod]
	public async Task GoToTypeDefinitionAsync_WithoutALocation_ReportsNotNavigatedAndKeepsTheCaret()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		editor.CaretOffset = 5;

		using (hostWindow)
		{
			Assert.IsFalse(
				await editor
					.GetCodeEditor()
					.GoToTypeDefinitionAsync(
						DocumentUri,
						provider: new RelatedProvider(single: null),
						offset: 0,
						cancellationToken: TestContext.CancellationToken
					)
			);

			Assert.AreEqual(5, editor.CaretOffset);
		}
	}

	[TestMethod]
	public async Task GoToImplementationAsync_ExactlyOneLocation_MovesTheCaretAndReturnsItAsNavigated()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		DefinitionLocation location = LocationAt(3, 8, DocumentUri);

		using (hostWindow)
		{
			ImplementationNavigationResult result = await editor
				.GetCodeEditor()
				.GoToImplementationAsync(
					DocumentUri,
					provider: new RelatedProvider(many: [location]),
					offset: 0,
					cancellationToken: TestContext.CancellationToken
				);

			Assert.AreSequenceEqual([location], [.. result.Locations]);
			Assert.IsTrue(result.Navigated);
			Assert.AreEqual(DocumentText.IndexOf("charlie", StringComparison.Ordinal), editor.CaretOffset);
		}
	}

	[TestMethod]
	public async Task GoToImplementationAsync_SeveralLocations_ReturnsThemWithoutMovingTheCaret()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		editor.CaretOffset = 3;

		DefinitionLocation[] found = [LocationAt(2, documentUri: DocumentUri), LocationAt(3, documentUri: TestDocumentUris.Of("other.txt"))];
		bool callbackCalled = false;

		using (hostWindow)
		{
			ImplementationNavigationResult result = await editor
				.GetCodeEditor()
				.GoToImplementationAsync(
					DocumentUri,
					provider: new RelatedProvider(many: found),
					offset: 0,

					tryNavigateToOtherDocumentAsync: (_, _) =>
					{
						callbackCalled = true;
						return Task.FromResult(true);
					},

					cancellationToken: TestContext.CancellationToken
				);

			Assert.AreSequenceEqual(found, [.. result.Locations]);
			Assert.IsFalse(result.Navigated);
			Assert.AreEqual(3, editor.CaretOffset);
			Assert.IsFalse(callbackCalled);
		}
	}

	[TestMethod]
	public async Task GoToImplementationAsync_ExactlyOneLocationInAnotherDocument_ReportsWhetherTheCallbackNavigated()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();
		DefinitionLocation other = LocationAt(3, documentUri: TestDocumentUris.Of("other.txt"));

		using (hostWindow)
		{
			CodeEditor codeEditor = editor.GetCodeEditor();
			var provider = new RelatedProvider(many: [other]);

			ImplementationNavigationResult opened = await codeEditor.GoToImplementationAsync(
				DocumentUri,
				provider,
				offset: 0,
				tryNavigateToOtherDocumentAsync: (_, _) => Task.FromResult(true),
				cancellationToken: TestContext.CancellationToken
			);

			Assert.IsTrue(opened.Navigated);
			Assert.AreSequenceEqual([other], [.. opened.Locations]);

			// A callback that refuses and a missing callback leave the location in the list for the host to show.
			ImplementationNavigationResult refused = await codeEditor.GoToImplementationAsync(
				DocumentUri,
				provider,
				offset: 0,
				tryNavigateToOtherDocumentAsync: (_, _) => Task.FromResult(false),
				cancellationToken: TestContext.CancellationToken
			);

			ImplementationNavigationResult withoutCallback = await codeEditor.GoToImplementationAsync(
				DocumentUri,
				provider,
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			);

			Assert.IsFalse(refused.Navigated);
			Assert.AreSequenceEqual([other], [.. refused.Locations]);
			Assert.IsFalse(withoutCallback.Navigated);
			Assert.AreSequenceEqual([other], [.. withoutCallback.Locations]);
		}
	}

	[TestMethod]
	public async Task GoToImplementationAsync_WithoutLocationsOrADocument_ReturnsAnEmptyListThatNavigatedNowhere()
	{
		(TextEditor editor, HostWindow hostWindow) = CreateHostedEditor();

		using (hostWindow)
		{
			ImplementationNavigationResult none = await editor
				.GetCodeEditor()
				.GoToImplementationAsync(
					DocumentUri,
					provider: new RelatedProvider(many: []),
					offset: 0,
					cancellationToken: TestContext.CancellationToken
				);

			Assert.IsEmpty(none.Locations);
			Assert.IsFalse(none.Navigated);
		}

		ImplementationNavigationResult withoutDocument = await new TextEditor { Document = null }
			.GetCodeEditor()
			.GoToImplementationAsync(
				DocumentUri,
				provider: new RelatedProvider(many: [LocationAt(1)]),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			);

		Assert.IsEmpty(withoutDocument.Locations);
		Assert.IsFalse(withoutDocument.Navigated);
	}

	[TestMethod]
	public async Task TheRelatedEntryPoints_RejectMissingArguments()
	{
		CodeEditor editor = new TextEditor { Document = null }.GetCodeEditor();
		var provider = new RelatedProvider(single: null);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => editor.GoToTypeDefinitionAsync(DocumentUri, null!, offset: 0));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => editor.GoToDeclarationAsync(DocumentUri, null!, offset: 0));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => editor.GoToImplementationAsync(DocumentUri, null!, offset: 0));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => editor.GoToTypeDefinitionAsync(null!, provider, offset: 0));
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => editor.GoToImplementationAsync(null!, provider, offset: 0));
	}

	private sealed class RelatedProvider(DefinitionLocation? single = null, IReadOnlyList<DefinitionLocation>? many = null)
		: ITypeDefinitionProvider,
			IDeclarationProvider,
			IImplementationProvider
	{
		public DefinitionRequest? LastRequest { get; private set; }

		public string? LastKind { get; private set; }

		public Task<DefinitionLocation?> GetTypeDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
		{
			Record(request, "typeDefinition");
			return Task.FromResult(single);
		}

		public Task<DefinitionLocation?> GetDeclarationAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
		{
			Record(request, "declaration");
			return Task.FromResult(single);
		}

		public Task<IReadOnlyList<DefinitionLocation>> GetImplementationsAsync(
			DefinitionRequest request,
			CancellationToken cancellationToken = default
		)
		{
			Record(request, "implementation");
			return Task.FromResult(many ?? []);
		}

		private void Record(DefinitionRequest request, string kind)
		{
			LastRequest = request;
			LastKind = kind;
		}
	}
}
