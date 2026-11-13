using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.Editor;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed partial class CodeEditorDefinitionExtensionsTests
{
	private const string DocumentText = "sample alpha = 1\nsample bravo = 2\nsample charlie = 3";
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("navigation-test.txt");

	[TestMethod]
	public async Task DocumentlessEditor_AllAsyncEntryPoints_ReturnFalseWithoutFailing()
	{
		CodeEditor editor = new TextEditor { Document = null }.GetCodeEditor();

		Assert.IsFalse(
			await editor.GoToDefinitionByHoverAsync(
				DocumentUri,
				definitionResolverAsync: (_, _) => Task.FromResult<DefinitionLocation?>(LocationAt(1)),
				hoverResolverAsync: (_, _) => Task.FromResult<HoverInformation?>(CreateHoverInfo()),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);

		Assert.IsFalse(
			await editor.GoToDefinitionAsync(
				DocumentUri,
				provider: new StubDefinitionProvider(LocationAt(1)),
				offset: 0,
				cancellationToken: TestContext.CancellationToken
			)
		);

		Assert.IsFalse(
			await editor.GoToDefinitionBySymbolAsync(
				DocumentUri,
				definitionResolverAsync: (_, _) => Task.FromResult<DefinitionLocation?>(LocationAt(1)),
				symbolName: "alpha",
				cancellationToken: TestContext.CancellationToken
			)
		);
	}

	private sealed class StubDefinitionProvider(DefinitionLocation? location) : IDefinitionProvider
	{
		public DefinitionRequest? LastRequest { get; private set; }

		public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
		{
			LastRequest = request;
			return Task.FromResult(location);
		}
	}

	private sealed class ScriptedDefinitionProvider(Func<DefinitionRequest, CancellationToken, Task<DefinitionLocation?>> answer)
		: IDefinitionProvider
	{
		public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default) =>
			answer(request, cancellationToken);
	}

	private sealed class StubHoverProvider(HoverInformation? hoverInfo) : IHoverProvider
	{
		public Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult(hoverInfo);
	}

	private sealed record TestDiscriminator(string Value) : DefinitionDiscriminator;

	private static DefinitionLocation LocationAt(int oneBasedLine, int oneBasedColumn = 1, DocumentUri? documentUri = null)
	{
		return new(
			new TextPositionRange(new TextPosition(oneBasedLine - 1, oneBasedColumn - 1), new TextPosition(oneBasedLine - 1, oneBasedColumn - 1)),
			documentUri
		);
	}

	private static HoverInformation CreateHoverInfo() => new("Function sample(value);") { SymbolName = "charlie" };

	private static (TextEditor Editor, HostWindow HostWindow) CreateHostedEditor() => TestHost.ShowHostedEditor(DocumentText);

	private Task<bool> GoToDefinitionByHoverAsync(
		CodeEditor editor,
		StubDefinitionProvider definitionProvider,
		StubHoverProvider hoverProvider,
		int offset
	)
	{
		return editor.GoToDefinitionByHoverAsync(
			DocumentUri,
			definitionResolverAsync: definitionProvider.GetDefinitionAsync,
			hoverResolverAsync: hoverProvider.GetHoverAsync,
			offset,
			cancellationToken: TestContext.CancellationToken
		);
	}

	private Task<bool> GoToDefinitionBySymbolAsync(
		CodeEditor editor,
		StubDefinitionProvider definitionProvider,
		string? symbolName,
		DefinitionDiscriminator? discriminator = null
	)
	{
		return editor.GoToDefinitionBySymbolAsync(
			DocumentUri,
			definitionResolverAsync: definitionProvider.GetDefinitionAsync,
			symbolName,
			discriminator,
			cancellationToken: TestContext.CancellationToken
		);
	}

	public TestContext TestContext { get; set; } = null!;
}
