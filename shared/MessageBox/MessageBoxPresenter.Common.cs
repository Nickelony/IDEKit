#if AVALONIA
using Avalonia.Controls;
using IconImage = Avalonia.Media.IImage;
using MessageBoxOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using IconImage = System.Windows.Media.ImageSource;
using MessageBoxOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// Builds the content of a message box from its options and shows it in the chosen presentation, so a window
/// and an overlay answer by one path.
/// </summary>
internal static partial class MessageBoxPresenter
{
	/// <summary>Builds the content, shows it, and returns the task that completes when the box answers.</summary>
	/// <remarks>
	/// A window opens as a modal dialog when <c>isModal</c> is set, and a test clears it so the call does not block.
	/// <c>content</c> receives the content that the box shows.
	/// </remarks>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions options,
		bool isModal,
		MessageBoxInput? input,
		out MessageBoxContent content
	)
		where TOutcome : struct
	{
		return PresentAsync(owner, message, caption, icon, buttons, options, isModal, input, answer: outcome => outcome, out content);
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
		MessageBoxWindowOptions options,
		bool isModal,
		MessageBoxInput? input,
		Func<TOutcome, TResult> answer,
		out MessageBoxContent content
	)
		where TOutcome : struct
	{
		content = CreateContent(message, icon, options, input);
		var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
		content.SetButtons(buttons, outcome => completion.TrySetResult(answer(outcome)));
		Show(owner, content, caption, icon, options, isModal);

		return completion.Task;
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
		MessageBoxWindowOptions options,
		bool isModal,
		out MessageBoxContent content
	)
	{
		// The field has no label of its own, so it takes the question that the box asks, then the hint of the field, then the caption.
		var field = new MessageBoxPromptInput(prompt, accessibleName: message as string ?? prompt.Placeholder ?? caption);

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
			isModal,
			input: field.Input,
			answer: outcome => new MessageBoxPromptResult(outcome, outcome == MessageBoxOutcome.OK ? field.Text : null),
			out content
		);
	}

	/// <summary>
	/// Creates the content with the message, the icon and the input,
	/// lets the options configure it, and gives it the image of its icon.
	/// </summary>
	internal static MessageBoxContent CreateContent(
		object message,
		MessageBoxIcon icon,
		MessageBoxWindowOptions options,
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
	private static IconImage? ResolveIconImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		if (options.CustomIcon is { } customIcon)
			return customIcon;

		return icon == MessageBoxIcon.None ? null : ResolveKindImage(content, icon, options);
	}

	private static IconImage? OverrideOf(MessageBoxIcon icon, MessageBoxWindowOptions options)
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
