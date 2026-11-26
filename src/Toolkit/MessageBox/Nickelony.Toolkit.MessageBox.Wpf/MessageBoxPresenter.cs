using System.Media;
using System.Windows;
using System.Windows.Media;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Wpf;

namespace Nickelony.Toolkit.MessageBox.Wpf;

internal static partial class MessageBoxPresenter
{
	/// <summary>Returns the sound a box plays when it opens, or <see langword="null"/> when it plays none.</summary>
	/// <remarks>
	/// An image of the host stands for no icon, so a box with one plays the sound of no icon.
	/// </remarks>
	internal static SystemSound? ChooseSound(MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		if (!options.PlaysSound)
			return null;

		MessageBoxIcon shown = options.CustomIcon is null ? icon : MessageBoxIcon.None;

		SystemSound? ofIcon = shown switch
		{
			MessageBoxIcon.Error => SystemSounds.Hand,
			MessageBoxIcon.Question => SystemSounds.Question,
			MessageBoxIcon.Warning => SystemSounds.Exclamation,
			MessageBoxIcon.Information => SystemSounds.Asterisk,
			_ => null,
		};

		return options.SoundOverride ?? ofIcon;
	}

	// A box that blocks waits for its modal dialog, so the task it returns is complete; any other box returns the pending task at once.
	private static Task<TResult> ShowModalAsync<TResult>(
		Window? owner,
		object box,
		ModalSession<TResult> session,
		string? caption,
		ModalOptions options,
		bool blocks
	) =>
		blocks
			? Task.FromResult(ModalPresenter.Show(owner, box, session, caption, options))
			: ModalPresenter.ShowAsync(owner, box, session, caption, options);

	// The modal plays the sound when it is on screen, in a window and in an overlay alike, after any hook that the host set.
	private static ModalOptions CreateModalOptions(MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		SystemSound? sound = ChooseSound(icon, options);

		if (sound is null)
			return options.Modal;

		Action? hostOpened = options.Modal.Opened;

		return options.Modal with
		{
			Opened = () =>
			{
				hostOpened?.Invoke();
				sound.Play();
			},
		};
	}

	// A system icon loads at the size of the icon area, and a path icon draws from the keys of the theme, so it needs no image.
	private static ImageSource? ResolveKindImage(MessageBoxContent content, MessageBoxIcon icon, MessageBoxWindowOptions options)
	{
		if (options.UsePathIcons)
			return null;

		return OverrideOf(icon, options) ?? MessageBoxIconInterop.LoadSystemIcon(icon, (int)content.MaxIconWidth, (int)content.MaxIconHeight);
	}
}
