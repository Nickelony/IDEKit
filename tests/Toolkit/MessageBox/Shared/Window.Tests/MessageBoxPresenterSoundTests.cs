#if !AVALONIA
using System.Media;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

/// <summary>
/// Verifies which sound a WPF box plays when it opens: the sound of its icon, an override, or none. The Avalonia box
/// plays none.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresenterSoundTests
{
	[TestMethod]
	[DataRow(MessageBoxIcon.Question)]
	[DataRow(MessageBoxIcon.Error)]
	[DataRow(MessageBoxIcon.Warning)]
	[DataRow(MessageBoxIcon.Information)]
	public void AnIcon_PlaysItsSound(MessageBoxIcon icon) => Assert.IsNotNull(MessageBoxPresenter.ChooseSound(icon, MessageBoxPresentationOptions.Default));

	[TestMethod]
	public void NoIcon_PlaysNoSound() => Assert.IsNull(MessageBoxPresenter.ChooseSound(MessageBoxIcon.None, MessageBoxPresentationOptions.Default));

	[TestMethod]
	public void ACustomIcon_PlaysNoSoundOfAnIcon()
	{
		MessageBoxPresentationOptions options = MessageBoxPresentationOptions.Default with { CustomIcon = MessageBoxPresenterTestHelpers.CreateImage() };
		Assert.IsNull(MessageBoxPresenter.ChooseSound(MessageBoxIcon.Error, options));
	}

	[TestMethod]
	public void TheSoundOverride_PlaysInPlaceOfTheSoundOfTheIcon_AndForABoxWithoutAnIcon()
	{
		SystemSound sound = SystemSounds.Beep;
		MessageBoxPresentationOptions options = MessageBoxPresentationOptions.Default with { SoundOverride = sound };

		Assert.AreSame(sound, MessageBoxPresenter.ChooseSound(MessageBoxIcon.Error, options));
		Assert.AreSame(sound, MessageBoxPresenter.ChooseSound(MessageBoxIcon.None, options));
	}

	[TestMethod]
	public void PlaysSound_False_SilencesTheOverrideToo()
	{
		MessageBoxPresentationOptions options = MessageBoxPresentationOptions.Default with { PlaySound = false, SoundOverride = SystemSounds.Beep };
		Assert.IsNull(MessageBoxPresenter.ChooseSound(MessageBoxIcon.Error, options));
	}
}
#endif // AVALONIA
