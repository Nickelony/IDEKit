#if !AVALONIAMESSAGEBOX
using System.Media;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

/// <summary>Verifies which sound a WPF window plays when it opens: the sound of its icon, an override, or none. The Avalonia window plays none.</summary>
[STATestClass]
public sealed class MessageBoxWindowSoundTests
{
	[TestMethod]
	[DataRow(MessageBoxIcon.Question)]
	[DataRow(MessageBoxIcon.Error)]
	[DataRow(MessageBoxIcon.Warning)]
	[DataRow(MessageBoxIcon.Information)]
	public void AnIcon_PlaysItsSound(MessageBoxIcon icon)
	{
		MessageBoxWindow window = MessageBoxWindow.Create(message: "Text", caption: null, icon, options: MessageBoxWindowOptions.Default);
		Assert.IsNotNull(window.ChooseSound());
	}

	[TestMethod]
	public void NoIcon_PlaysNoSound()
	{
		MessageBoxWindow window = MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.None, options: MessageBoxWindowOptions.Default);
		Assert.IsNull(window.ChooseSound());
	}

	[TestMethod]
	public void ACustomIcon_PlaysNoSoundOfAnIcon()
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { CustomIcon = MessageBoxWindowTestHelpers.CreateImage() };

		MessageBoxWindow window = MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.Error, options);

		Assert.IsNull(window.ChooseSound());
	}

	[TestMethod]
	public void TheSoundOverride_PlaysInPlaceOfTheSoundOfTheIcon_AndForABoxWithoutAnIcon()
	{
		SystemSound sound = SystemSounds.Beep;
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { SoundOverride = sound };

		Assert.AreSame(sound, MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.Error, options).ChooseSound());
		Assert.AreSame(sound, MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.None, options).ChooseSound());
	}

	[TestMethod]
	public void PlaysSound_False_SilencesTheOverrideToo()
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { PlaysSound = false, SoundOverride = SystemSounds.Beep };
		Assert.IsNull(MessageBoxWindow.Create(message: "Text", caption: null, icon: MessageBoxIcon.Error, options).ChooseSound());
	}
}
#endif // AVALONIAMESSAGEBOX
