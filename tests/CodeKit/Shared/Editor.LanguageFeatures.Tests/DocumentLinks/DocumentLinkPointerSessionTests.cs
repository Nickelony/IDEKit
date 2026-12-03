using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using PointerModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using PointerModifiers = System.Windows.Input.ModifierKeys;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DocumentLinkPointerSessionTests
{
	private const string DocumentText = "local util = require('lib.util')\nprint(util)";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("link-pointer-test.lua");
	private static readonly DocumentUri s_target = TestDocumentUris.Of("lib/util.lua");

	private static readonly TextRange s_link = new(22, 8);

	private static readonly int s_onTheLink = 25;
	private static readonly int s_offTheLink = 36;

	// The modifiers the next press holds, which the WPF session reads in place of the real keyboard.
	private PointerModifiers _held;

	[TestMethod]
	public void ModifierClickOnALink_IsHandledAndOpensTheTarget()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);
		var opened = new List<DocumentUri>();

		using (hostWindow)
		{
			using var host = Host.Create(
				editor,
				test: this,

				tryOpenAsync: (target, _) =>
				{
					opened.Add(target);
					return Task.FromResult(true);
				},

				clickedOffset: () => s_onTheLink
			);

			Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));
			DispatcherTestHelpers.PumpUntil(() => host.Session.CurrentOpening.IsCompleted);

			Assert.AreSame(s_target, Assert.ContainsSingle(opened));
		}
	}

	[TestMethod]
	public void PlainClickAndClickWithOtherModifiers_AreNotHandledAndOpenNothing()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);
		var opened = new List<DocumentUri>();

		using (hostWindow)
		{
			using var host = Host.Create(
				editor,
				test: this,

				tryOpenAsync: (target, _) =>
				{
					opened.Add(target);
					return Task.FromResult(true);
				},

				clickedOffset: () => s_onTheLink
			);

			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.None));
			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.Control | PointerModifiers.Shift));
			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.Shift));
			Assert.IsEmpty(opened);
		}
	}

	[TestMethod]
	public void ModifierClickOffAnyLink_IsNotHandled_SoALaterSessionStillTakesIt()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);
		var opened = new List<DocumentUri>();

		using (hostWindow)
		{
			using var host = Host.Create(
				editor,
				test: this,

				tryOpenAsync: (target, _) =>
				{
					opened.Add(target);
					return Task.FromResult(true);
				},

				clickedOffset: () => s_offTheLink
			);

			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.Control));
			Assert.IsEmpty(opened);
		}
	}

	[TestMethod]
	public void ModifierClickOffTheText_IsNotHandled()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		using (hostWindow)
		{
			using var host = Host.Create(editor, test: this, tryOpenAsync: (_, _) => Task.FromResult(true), clickedOffset: () => null);
			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.Control));
		}
	}

	[TestMethod]
	public void AClickAfterDisposal_IsNotHandled()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		using (hostWindow)
		{
			var host = Host.Create(editor, test: this, tryOpenAsync: (_, _) => Task.FromResult(true), clickedOffset: () => s_onTheLink);

			host.Dispose();

			Assert.IsFalse(Press(editor.TextArea, PointerModifiers.Control));
		}
	}

	[TestMethod]
	public void AFailedOpening_IsLoggedAndTheClickStillCounted()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		using (hostWindow)
		{
			using var host = Host.Create(
				editor,
				test: this,
				tryOpenAsync: (_, _) => Task.FromException<bool>(new InvalidOperationException("The host failed.")),
				clickedOffset: () => s_onTheLink
			);

			Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));
			DispatcherTestHelpers.PumpUntil(() => host.Session.CurrentOpening.IsCompleted);

			Assert.Contains(entry => entry.EventId.Id == 1112, host.Logger.Entries);
		}
	}

	[TestMethod]
	public void ALaterClick_CancelsTheOpeningInFlight()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

		var tokens = new List<CancellationToken>();
		var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using (hostWindow)
		{
			using var host = Host.Create(
				editor,
				test: this,

				tryOpenAsync: (_, token) =>
				{
					tokens.Add(token);
					return gate.Task;
				},

				clickedOffset: () => s_onTheLink
			);

			Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));
			Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));

			Assert.HasCount(2, tokens);
			Assert.IsTrue(tokens[0].IsCancellationRequested);
			Assert.IsFalse(tokens[1].IsCancellationRequested);

			gate.SetResult(true);
			DispatcherTestHelpers.PumpUntil(() => host.Session.CurrentOpening.IsCompleted);
		}
	}

	[TestMethod]
	public void ModifierClickOnALink_OpensTheLinkAndAsksNoDefinition_WhicheverGestureAttachedFirst()
	{
		foreach (bool definitionsFirst in new[] { true, false })
		{
			(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(DocumentText);

			var opened = new List<DocumentUri>();
			var definitions = new RecordingDefinitionProvider();

			int clicked = s_onTheLink;

			using (hostWindow)
			{
				Task<bool> Open(DocumentUri target, CancellationToken cancellationToken)
				{
					opened.Add(target);
					return Task.FromResult(true);
				}

				PointerNavigationSession? navigation = null;
				Host? host = null;

				try
				{
					if (definitionsFirst)
						navigation = AttachDefinitions(editor.TextArea, definitions, () => clicked);

					host = Host.Create(editor, test: this, tryOpenAsync: Open, clickedOffset: () => clicked);

					navigation ??= AttachDefinitions(editor.TextArea, definitions, () => clicked);

					Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));
					DispatcherTestHelpers.PumpUntil(() => host.Session.CurrentOpening.IsCompleted);

					Assert.AreSame(s_target, Assert.ContainsSingle(opened));
					Assert.IsEmpty(definitions.Requests);

					// Off a link, the same click goes to the definition.
					clicked = s_offTheLink;

					Assert.IsTrue(Press(editor.TextArea, PointerModifiers.Control));
					DispatcherTestHelpers.PumpUntil(() => navigation.CurrentNavigation.IsCompleted);

					Assert.HasCount(1, definitions.Requests);
					Assert.HasCount(1, opened);
				}
				finally
				{
					host?.Dispose();
					navigation?.Dispose();
				}
			}
		}
	}

	private PointerNavigationSession AttachDefinitions(TextArea textArea, IDefinitionProvider provider, Func<int?> clickedOffset)
	{
		return new PointerNavigationSession(
			textArea,
			DocumentUri,
			provider,
			tryNavigateToOtherDocumentAsync: null,
			PointerModifiers.Control,
			getOffsetOverText: _ => clickedOffset(),
#if AVALONIA
			getHeldModifiers: null
#else
			getHeldModifiers: () => _held
#endif
		);
	}

	private bool Press(TextArea textArea, PointerModifiers modifiers)
	{
		_held = modifiers;

#if AVALONIA
		return TestPointerPressEvents.RaiseLeftPress(textArea, modifiers);
#else
		return TestPointerPressEvents.RaiseLeftPress(textArea);
#endif
	}

	/// <summary>
	/// The controller, the colorizer and the session a click drives, built over the link of the document.
	/// </summary>
	private sealed class Host : IDisposable
	{
		private readonly DocumentLinkController _controller;

		private Host(DocumentLinkController controller, DocumentLinkPointerSession session, RecordingLogger logger)
		{
			_controller = controller;

			Session = session;
			Logger = logger;
		}

		internal DocumentLinkPointerSession Session { get; }

		internal RecordingLogger Logger { get; }

		internal static Host Create(
			TextEditor editor,
			DocumentLinkPointerSessionTests test,
			Func<DocumentUri, CancellationToken, Task<bool>> tryOpenAsync,
			Func<int?> clickedOffset
		)
		{
			var logger = new RecordingLogger();
			var colorizer = new DocumentLinkColorizer(editor.TextArea.TextView);

			var controller = new DocumentLinkController(
				DocumentUri,
				provider: new FixedProvider(),

				hooks: new DocumentLinkControllerHooks
				{
					GetText = () => editor.Document.Text,
					ShowLinks = colorizer.SetLinks,
					TryOpenAsync = tryOpenAsync,
				},

				dispatcher: UiDispatcher.From(editor.Dispatcher),
				logger: logger
			);

			DispatcherTestHelpers.PumpUntil(() => colorizer.Links.Count == 1);

			// Avalonia reads the modifiers from the press, and WPF from the keyboard, which a test replaces.
			var session = new DocumentLinkPointerSession(
				editor.TextArea,
				colorizer,
				controller,
				PointerModifiers.Control,
				getOffsetOverText: _ => clickedOffset(),
#if AVALONIA
				getHeldModifiers: null,
#else
				getHeldModifiers: () => test._held,
#endif
				logger: logger
			);

			return new Host(controller, session, logger);
		}

		public void Dispose()
		{
			Session.Dispose();
			_controller.Dispose();
			Logger.Dispose();
		}
	}

	private sealed class RecordingDefinitionProvider : IDefinitionProvider
	{
		internal List<DefinitionRequest> Requests { get; } = [];

		public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(request);
			return Task.FromResult<DefinitionLocation?>(null);
		}
	}

	private sealed class FixedProvider : IDocumentLinkProvider
	{
		public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<IReadOnlyList<DocumentLink>?>([new DocumentLink(s_link, s_target)]);
	}
}
