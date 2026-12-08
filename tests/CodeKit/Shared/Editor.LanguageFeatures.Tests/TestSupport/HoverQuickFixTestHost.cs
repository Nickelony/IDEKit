using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
#if AVALONIA
using Avalonia.Controls;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Wires what a host wires for the quick fixes of a hovered diagnostic over an editor in an active window: the caret's
/// own actions, the controller and presenter of the diagnostic's quick fixes, and a hover presenter that shows the row.
/// </summary>
/// <remarks>
/// The provider answers a request for the caret with one action and a request for quick fixes with two, so a test tells
/// which controller a menu belongs to by its items. The editor holds the keyboard focus, as it does while the user
/// rests the pointer on a diagnostic.
/// </remarks>
internal sealed class HoverQuickFixTestHost : IDisposable
{
	/// <summary>The label of the row, which the default presentation uses.</summary>
	internal const string Label = "Quick Fix...";

	/// <summary>The diagnostic of the hover, which covers the second line of the editor text.</summary>
	internal static readonly Diagnostic Diagnostic = new(DiagnosticSeverity.Warning, "Second line", new TextRange(4, 3)) { Code = "W1" };

	private readonly CodeActionPresenterTestHost _host;
	private readonly CodeActionController _caret;
	private readonly CodeActionPresenter _caretPresenter;
	private readonly DiagnosticQuickFixController _quickFixes;
	private readonly DiagnosticQuickFixPresenter _quickFixPresenter;

	/// <param name="configureMenu">An optional hook that runs when a menu is about to open, as a host's menu hook does.</param>
	/// <param name="logger">The optional logger of the hover presenter.</param>
	internal HoverQuickFixTestHost(Action<ContextMenu>? configureMenu = null, ILogger? logger = null)
	{
		_host = new CodeActionPresenterTestHost
		{
			RequestCodeActionsAsync = static (request, _) =>
				Task.FromResult<IReadOnlyList<CodeAction>>(
					request.Only is null
						? [CodeActionPresenterTestHost.CreateItem("Caret action")]
						: [
							CodeActionPresenterTestHost.CreateItem("Trim it", isPreferred: true),
							CodeActionPresenterTestHost.CreateItem("Remove the line"),
						]
				),
		};

		TestWindowActivation.Activate(_host.HostWindow);

		_ = _host.Editor.TextArea.Focus();

		_caret = _host.CreateController();
		_caretPresenter = _host.CreatePresenter(_caret);

		CodeActionPresenterTestHost.RunToCompletion(_caret.RequestAsync());

		_quickFixes = DiagnosticQuickFixControllerFactory.Create(
			editor: _host.Editor.GetCodeEditor(),
			provider: _host,
			documentUri: CodeActionPresenterTestHost.DocumentUri,
			applyEditAsync: static (_, _) => Task.FromResult(true)
		);

		_quickFixPresenter = new DiagnosticQuickFixPresenter(
			_host.Editor.TextArea,
			_quickFixes,
			menuHooks: new CodeActionMenuHooks
			{
				ConfigureMenu = menu =>
				{
					Menus.Add(menu);
					configureMenu?.Invoke(menu);
				},
			}
		);

		Hover = new HoverPresenter(
			textArea: _host.Editor.TextArea,
			buildContent: static (_, _) => new TextBlock { Text = "content" },
			presentation: null,
			quickFixHooks: _quickFixPresenter.Hooks,
			logger
		);
	}

	/// <summary>The hover presenter, whose popup shows the row.</summary>
	internal HoverPresenter Hover { get; }

	/// <summary>The menus of the quick fixes, in the order the presenter created them.</summary>
	internal List<ContextMenu> Menus { get; } = [];

	/// <summary>The offset of the caret of the editor.</summary>
	internal int CaretOffset => _host.Editor.CaretOffset;

	/// <summary>The title of the one action that the caret's controller holds.</summary>
	internal string CaretActionTitle => _caret.Actions.Single().Title;

	/// <summary>The diagnostics of the latest request that reached the provider.</summary>
	internal IReadOnlyList<Diagnostic> LastRequestedDiagnostics => [.. _host.Requests[^1].Diagnostics!];

	/// <summary>The content of the popup, which holds the row once it joined.</summary>
	internal object? Content => Hover.Popup.Chrome.Content;

	/// <summary>Shows the hover of the diagnostic and waits until the row joins the popup.</summary>
	internal void ShowRow()
	{
		Hover.Show(null, Diagnostic, 4);
		DispatcherTestHelpers.PumpUntil(() => HoverQuickFixTestHelpers.TextOf(Content).EndsWith(Label, StringComparison.Ordinal));
	}

	/// <summary>Clicks the row, which presses it, releases it and raises its click.</summary>
	internal void ClickRow() => HoverQuickFixTestHelpers.ClickRow(Content);

	/// <summary>Presses the row and leaves the button down.</summary>
	internal void PressRow() => HoverQuickFixTestHelpers.PressRow(Content);

	/// <summary>Returns the titles of the items of a menu, in order.</summary>
	/// <param name="menu">The menu to read.</param>
	/// <returns>The titles.</returns>
	internal IReadOnlyList<string> TitlesOf(ContextMenu menu) =>
		[.. menu.Items.Cast<MenuItem>().Select(static item => ((TextBlock)item.Header!).Text!)];

	/// <inheritdoc/>
	public void Dispose()
	{
		Hover.Dispose();
		_quickFixPresenter.Dispose();
		_quickFixes.Dispose();
		_caretPresenter.Dispose();
		_caret.Dispose();
		_host.Dispose();
	}
}
