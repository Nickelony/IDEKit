#if AVALONIAMESSAGEBOX
using Avalonia.Controls;
using IconImage = Avalonia.Media.IImage;
using MessageBoxOwner = Avalonia.Controls.TopLevel;
#else
using System.Windows;
using IconImage = System.Windows.Media.ImageSource;
using MessageBoxOwner = System.Windows.Window;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Builds the content of a message box from its options and shows it in the chosen presentation, so a window and an overlay answer by one path.
/// </summary>
internal static partial class MessageBoxPresenter
{
	/// <summary>
	/// Builds the content, shows it and returns the task that completes when the box answers. A window opens as a modal dialog
	/// when <c>isModal</c> is set, and a test clears it so the call does not block; <c>content</c> receives the content that the box shows.
	/// </summary>
	internal static Task<TOutcome> PresentAsync<TOutcome>(
		MessageBoxOwner? owner,
		object message,
		string? caption,
		MessageBoxIcon icon,
		IReadOnlyList<MessageBoxButton<TOutcome>> buttons,
		MessageBoxWindowOptions options,
		bool isModal,
		out MessageBoxContent content
	)
		where TOutcome : struct
	{
		content = CreateContent(message, icon, options);
		var completion = new TaskCompletionSource<TOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
		content.SetButtons(buttons, outcome => completion.TrySetResult(outcome));
		Show(owner, content, caption, icon, options, isModal);

		return completion.Task;
	}

	/// <summary>Creates the content with the message and the icon, lets the options configure it, and gives it the image of its icon.</summary>
	internal static MessageBoxContent CreateContent(object message, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		var content = new MessageBoxContent { Message = message, Icon = icon };

		options.ConfigureContent?.Invoke(content);

		// The image is resolved after the hook, because the system icon of WPF loads at the size the hook may have changed.
		content.IconImage ??= ResolveIconImage(content, icon, options);

		return content;
	}

	/// <summary>Returns the image that replaces the icon glyph, or <see langword="null"/> when the glyph shows.</summary>
	/// <remarks>
	/// An image of the host wins, then the icon of the box decides: none collapses the area, and otherwise the override of the icon.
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
