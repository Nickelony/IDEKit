using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Verifies the wiring of the document link controller to a text area: what it asks, when, and what it underlines.</summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class DocumentLinkControllerFactoryTests
{
	private const string Source = "local util = require('lib.util')\nlocal other = require('lib.other')";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("link-wiring-test.lua");
	private static readonly DocumentUri s_target = TestDocumentUris.Of("lib/util.lua");

	private static readonly DocumentLinkControllerOptions s_options = DocumentLinkControllerOptions.Default with { SettleDelay = TimeSpan.Zero };

	// The module names of the two require calls.
	private static readonly TextRange s_util = new(22, 8);
	private static readonly TextRange s_other = new(56, 9);

	private static Task<bool> NotOpened(DocumentUri target, CancellationToken cancellationToken) => Task.FromResult(false);

	[TestMethod]
	public void Create_AsksWithTheText_AndKeepsTheAnswerForTheColorizer()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		DocumentLink link = new(s_util, s_target);

		var provider = new ScriptedProvider { Answer = [link] };
		DocumentLinkColorizer? colorizer = null;

		using DocumentLinkController controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			tryOpenAsync: NotOpened,
			configureColorizer: created => colorizer = created,
			options: s_options
		);

		Assert.IsNotNull(colorizer);
		Assert.Contains(colorizer, editor.TextArea.TextView.LineTransformers);

		DispatcherTestHelpers.PumpUntil(() => colorizer.Links.Count == 1);

		DocumentLinkRequest request = Assert.ContainsSingle(provider.Requests);

		Assert.AreEqual(DocumentUri, request.DocumentUri);
		Assert.AreEqual(Source, request.DocumentText);
		Assert.AreSame(link, Assert.ContainsSingle(colorizer.Links));
	}

	[TestMethod]
	public void FindAt_ReturnsTheLinkThatHoldsTheOffset()
	{
		TextEditor editor = TestHost.CreateEditor(Source);

		DocumentLink util = new(s_util, s_target);
		DocumentLink other = new(s_other, s_target);

		DocumentLinkColorizer colorizer = new(editor.TextArea.TextView);

		colorizer.SetLinks([util, other]);

		Assert.IsNull(colorizer.FindAt(21));
		Assert.AreSame(util, colorizer.FindAt(22));
		Assert.AreSame(util, colorizer.FindAt(27));
		Assert.AreSame(util, colorizer.FindAt(30), "The end of a link still finds it, so a caret after the last character opens it.");
		Assert.IsNull(colorizer.FindAt(31));
		Assert.AreSame(other, colorizer.FindAt(60));
	}

	[TestMethod]
	public void FindAt_AtTheEndOfOneLinkAndTheStartOfTheNext_PrefersTheNextOne()
	{
		TextEditor editor = TestHost.CreateEditor("abcdef");

		DocumentLink first = new(new TextRange(0, 3), s_target);
		DocumentLink second = new(new TextRange(3, 3), s_target);

		DocumentLinkColorizer colorizer = new(editor.TextArea.TextView);

		colorizer.SetLinks([first, second]);

		Assert.AreSame(first, colorizer.FindAt(2));
		Assert.AreSame(second, colorizer.FindAt(3));
	}

	[TestMethod]
	public void AnEdit_MovesTheAnchoredLinkWithTheText_UntilTheNextAnswerReplacesIt()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		DocumentLink link = new(s_util, s_target);

		var provider = new ScriptedProvider { Answer = [link] };
		DocumentLinkColorizer? colorizer = null;

		using DocumentLinkController controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			tryOpenAsync: NotOpened,
			configureColorizer: created => colorizer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => colorizer!.Links.Count == 1);

		provider.Answer = null;
		editor.Document.Insert(0, "xx");

		// The answer to the new text has not arrived, and the underline follows the text it was drawn for.
		Assert.AreSame(link, colorizer!.FindAt(25));
		Assert.IsNull(colorizer.FindAt(23));

		DispatcherTestHelpers.PumpUntil(() => provider.Requests.Count >= 2);

		Assert.AreEqual("xx" + Source, provider.Requests[^1].DocumentText);
	}

	[TestMethod]
	public void ALinkWhoseTextWasDeleted_IsFoundNowhere()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		DocumentLink link = new(s_util, s_target);
		DocumentLinkColorizer colorizer = new(editor.TextArea.TextView);

		colorizer.SetLinks([link]);
		editor.Document.Remove(s_util.Offset, s_util.Length);

		Assert.IsNull(colorizer.FindAt(s_util.Offset));
	}

	[TestMethod]
	public void ALinkOutsideTheText_IsNeverFound()
	{
		TextEditor editor = TestHost.CreateEditor("short");
		DocumentLinkColorizer colorizer = new(editor.TextArea.TextView);

		colorizer.SetLinks([new DocumentLink(new TextRange(40, 5), s_target)]);

		Assert.IsNull(colorizer.FindAt(41));
		Assert.HasCount(1, colorizer.Links);
	}

	[TestMethod]
	public void ReplacingTheDocument_RemovesTheLinks_AndAsksNothingMore()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider { Answer = [new DocumentLink(s_util, s_target)] };
		DocumentLinkColorizer? colorizer = null;

		using DocumentLinkController controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			tryOpenAsync: NotOpened,
			configureColorizer: created => colorizer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => colorizer!.Links.Count == 1);

		editor.Document = new TextDocument("other text");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(colorizer!.Links);
		Assert.IsNull(colorizer.FindAt(24));
		Assert.HasCount(1, provider.Requests);
	}

	[TestMethod]
	public void Dispose_RemovesTheColorizerAndStopsListening()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();
		DocumentLinkColorizer? colorizer = null;

		DocumentLinkController controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,
			tryOpenAsync: NotOpened,
			configureColorizer: created => colorizer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntilIdle();

		controller.Dispose();
		controller.Dispose();

		Assert.DoesNotContain(colorizer!, editor.TextArea.TextView.LineTransformers);

		int asked = provider.Requests.Count;

		editor.Document.Insert(0, "x");
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(asked, provider.Requests);
	}

	[TestMethod]
	public async Task OpenAsync_HandsTheTargetOfTheLinkToTheHostCallback()
	{
		TextEditor editor = TestHost.CreateEditor(Source);

		var provider = new ScriptedProvider { Answer = [new DocumentLink(s_util, s_target)] };
		var opened = new List<DocumentUri>();

		DocumentLinkColorizer? colorizer = null;

		using DocumentLinkController controller = DocumentLinkControllerFactory.Create(
			textArea: editor.TextArea,
			DocumentUri,
			provider,

			tryOpenAsync: (target, _) =>
			{
				opened.Add(target);
				return Task.FromResult(true);
			},

			configureColorizer: created => colorizer = created,
			options: s_options
		);

		DispatcherTestHelpers.PumpUntil(() => colorizer!.Links.Count == 1);

		Assert.IsTrue(await controller.OpenAsync(colorizer!.FindAt(24)!, TestContext.CancellationToken));
		Assert.AreSame(s_target, Assert.ContainsSingle(opened));
	}

	[TestMethod]
	public void TheColorizer_UnderlinesByDefault_AndRejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var colorizer = new DocumentLinkColorizer(editor.TextArea.TextView);

		Assert.IsNull(colorizer.Style);
		Assert.IsTrue(colorizer.EffectiveStyle.HasFormatting);
		Assert.IsNotNull(colorizer.EffectiveStyle.TextDecorations);
		Assert.IsNotNull(colorizer.EffectiveStyle.Foreground);
		Assert.IsEmpty(colorizer.Links);

		Assert.ThrowsExactly<ArgumentNullException>(() => colorizer.SetLinks(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new DocumentLinkColorizer(null!));
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		var textArea = TestHost.CreateEditor(Source).TextArea;
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentLinkControllerFactory.Create(textArea: null!, DocumentUri, provider, tryOpenAsync: NotOpened)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentLinkControllerFactory.Create(textArea, documentUri: null!, provider, tryOpenAsync: NotOpened)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentLinkControllerFactory.Create(textArea, DocumentUri, provider: null!, tryOpenAsync: NotOpened)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			DocumentLinkControllerFactory.Create(textArea, DocumentUri, provider, tryOpenAsync: null!)
		);
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class ScriptedProvider : IDocumentLinkProvider
	{
		internal List<DocumentLinkRequest> Requests { get; } = [];

		internal IReadOnlyList<DocumentLink>? Answer { get; set; } = [];

		public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult(Answer);
		}
	}
}
