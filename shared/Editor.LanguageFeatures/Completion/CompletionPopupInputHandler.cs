#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

#endif // AVALONIA

/// <summary>Sends the keys that drive an open completion popup to its list before the text area acts on them.</summary>
/// <remarks>
/// <para>
/// The text area offers each preview key press to its stacked input handlers before any command binding runs, so a key
/// that the list consumes never reaches the editor. The keys that move the selection or insert the selected item belong
/// to the list, and this handler adds Esc, and the selection of the best match for a key that inserts.
/// </para>
/// <para>
/// The text area detaches the handler when it pops the stack, such as when the host sets another active input handler,
/// and that closes the popup.
/// </para>
/// </remarks>
internal sealed class CompletionPopupInputHandler : TextAreaStackedInputHandler
{
	private readonly CompletionPopup _popup;

	/// <param name="popup">The popup whose list receives the keys and which an Esc or a detachment closes.</param>
	internal CompletionPopupInputHandler(CompletionPopup popup)
		: base(popup.TextArea)
	{
		_popup = popup;
	}

	/// <inheritdoc/>
	public override void Detach()
	{
		base.Detach();
		_popup.Close();
	}

	/// <inheritdoc/>
	public override void OnPreviewKeyDown(KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			e.Handled = true;
			_popup.Close();

			return;
		}

		// A key that inserts finds the best match even before the presenter selected it, and a list that holds nothing to insert closes, so
		// the key reaches the editor as it would without a popup.
		if (e.Key is Key.Tab or Key.Enter && !CompletionListSelection.EnsureSelection(_popup, _popup.TextArea))
		{
			_popup.Close();
			return;
		}

		_popup.CompletionList.HandleKey(e);
	}
}
