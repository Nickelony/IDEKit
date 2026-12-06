#if AVALONIA
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;
using IconImage = Avalonia.Media.IImage;
using MessageBoxOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;
using IconImage = System.Windows.Media.ImageSource;
using MessageBoxOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// Builds the content of a message box from its options and hands it to the modal that shows it, so a window
/// and an overlay answer by one path.
/// </summary>
public static partial class MessageBoxPresenter
{
	/// <summary>Builds the content, shows it, and returns the task that completes when the box answers.</summary>
	/// <remarks>
	/// A WPF window opens as a modal dialog from the dispatcher after the call returns, unless <c>blocks</c> runs the
	/// dialog in the call and returns the completed task. <c>content</c> receives the content that the box shows.
	/// </remarks>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxPresentationOptions options,
		MessageBoxInput? input,
		bool blocks,
		out MessageBoxContent content
	)
		where TOutcome : struct
	{
		return PresentAsync(owner, message, caption, icon, buttons, options, input, blocks, answer: outcome => outcome, out content);
	}

	/// <summary>
	/// Builds the content and shows it like the other overload, and completes with what <c>answer</c> makes
	/// of the outcome.
	/// </summary>
	/// <remarks>
	/// The answer runs on the UI thread at the moment the box answers, so it can read the controls of the box
	/// before they are released.
	/// </remarks>
	internal static Task<TResult> PresentAsync<TOutcome, TResult>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxPresentationOptions options,
		MessageBoxInput? input,
		bool blocks,
		Func<TOutcome, TResult> answer,
		out MessageBoxContent content
	)
		where TOutcome : struct
	{
		MessageBoxContent box = CreateContent(message, icon, options, input);

		// A box that closes without a choice answers the outcome of its cancel button, or the default outcome when it has none.
		var session = new ModalSession<TResult>(answer(FindCancelOutcome(buttons)));

		box.SetButtons(buttons, outcome => session.TryComplete(answer(outcome)));

		// The control of the host leaves the box with its answer, also when the window closes first, so the host can show it in a box again.
		session.Ended += (_, _) => box.SetInput(null);

		content = box;

		return ShowModalAsync(owner, box, session, caption, CreateModalOptions(icon, options), blocks);
	}

	/// <summary>
	/// Shows a text prompt: the field below the message, and the OK and Cancel buttons of the labels.
	/// </summary>
	/// <remarks>
	/// It completes with the text of the field when the OK button answers, which it reads on the UI thread
	/// at that moment.
	/// </remarks>
	internal static Task<MessageBoxPromptResult> PresentPromptAsync(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		MessageBoxPromptOptions prompt,
		MessageBoxPresentationOptions options,
		bool blocks,
		out MessageBoxContent content
	)
	{
		// The field has no label of its own, so it takes the question that the box asks, then the hint of the field, then the caption.
		var field = new MessageBoxPromptInput(prompt, options.Labels.Clear, accessibleName: message as string ?? prompt.Placeholder ?? caption);

		IReadOnlyList<MessageBoxButton<MessageBoxOutcome>> buttons = MessageBoxButtonFactory.Create(
			MessageBoxButtons.OKCancel,
			MessageBoxDefaultButton.Button1,
			labels: options.Labels
		);

		return PresentAsync(
			owner,
			message,
			caption,
			icon,
			buttons,
			options,
			input: field.Input,
			blocks,
			answer: outcome => new MessageBoxPromptResult(outcome, outcome == MessageBoxOutcome.OK ? field.Text : null),
			out content
		);
	}

	/// <summary>
	/// Returns the outcome of the first button with the cancel role, or the default outcome when none has it.
	/// </summary>
	private static TOutcome FindCancelOutcome<TOutcome>(IReadOnlyList<MessageBoxButton<TOutcome>> buttons)
		where TOutcome : struct
	{
		foreach (MessageBoxButton<TOutcome> button in buttons)
		{
			if (button.Roles.HasFlag(ModalButtonRoles.Cancel))
				return button.Outcome;
		}

		return default;
	}

	/// <summary>
	/// Creates the content with the message, the icon and the input,
	/// lets the options configure it, and gives it the image of its icon.
	/// </summary>
	internal static MessageBoxContent CreateContent(
		object message,
		MessageBoxIcon icon,
		MessageBoxPresentationOptions options,
		MessageBoxInput? input = null
	)
	{
		var content = new MessageBoxContent { Message = message, Icon = icon };

		content.SetInput(input);

		options.ConfigureContent?.Invoke(content);

		// The image is resolved after the hook, because the system icon of WPF loads at the size the hook may have changed.
		content.IconImage ??= ResolveIconImage(content, icon, options);

		return content;
	}

	/// <summary>
	/// Returns the image that replaces the icon glyph, or <see langword="null"/> when the glyph shows.
	/// </summary>
	/// <remarks>
	/// An image of the host wins, then the icon of the box decides: none collapses the area, and otherwise the override
	/// of the icon.
	/// </remarks>
	private static IconImage? ResolveIconImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxPresentationOptions options)
	{
		if (options.CustomIcon is { } customIcon)
			return customIcon;

		return icon == MessageBoxIcon.None ? null : ResolveKindImage(content, icon, options);
	}

	private static IconImage? OverrideOf(MessageBoxIcon icon, MessageBoxPresentationOptions options)
	{
		return icon switch
		{
			MessageBoxIcon.Question => options.QuestionIconOverride,
			MessageBoxIcon.Error => options.ErrorIconOverride,
			MessageBoxIcon.Warning => options.WarningIconOverride,
			_ => options.InformationIconOverride,
		};
	}
}
