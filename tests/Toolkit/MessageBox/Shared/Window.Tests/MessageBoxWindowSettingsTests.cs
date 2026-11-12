#if AVALONIAMESSAGEBOX
using Avalonia.Controls;
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies that each setting of <see cref="MessageBoxWindowOptions"/> reaches the box: the images of the icons,
/// the hook that configures the content, and the settings that name a window.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowSettingsTests
{
	[TestMethod]
	public void Labels_ReplaceTheCaptionsOfThePresetButtons()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein", Cancel = "Abbrechen" },
			}
		);

		try
		{
			Assert.AreSequenceEqual(["_Ja", "_Nein", "Abbrechen"], window.Buttons.Select(MessageBoxWindowTestHelpers.CaptionOf));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void CustomIcon_ShowsEvenForABoxWithoutAnIcon_AndWinsOverTheIcon()
	{
		IconImage image = MessageBoxWindowTestHelpers.CreateImage();
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with { CustomIcon = image };

		Assert.AreSame(image, MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.None, options).IconImage);
		Assert.AreSame(image, MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.Error, options).IconImage);
	}

	[TestMethod]
	[DataRow(MessageBoxIcon.Question)]
	[DataRow(MessageBoxIcon.Error)]
	[DataRow(MessageBoxIcon.Warning)]
	[DataRow(MessageBoxIcon.Information)]
	public void AnIconOverride_ReplacesTheIconOfThatKindOnly(MessageBoxIcon icon)
	{
		IconImage image = MessageBoxWindowTestHelpers.CreateImage();

		MessageBoxWindowOptions options = PathIcons(MessageBoxWindowOptions.Default) with
		{
			QuestionIconOverride = icon == MessageBoxIcon.Question ? image : null,
			ErrorIconOverride = icon == MessageBoxIcon.Error ? image : null,
			WarningIconOverride = icon == MessageBoxIcon.Warning ? image : null,
			InformationIconOverride = icon == MessageBoxIcon.Information ? image : null,
		};

#if AVALONIAMESSAGEBOX
		Assert.AreSame(image, MessageBoxPresenter.CreateContent("Text", icon, options).IconImage);
#else
		// A WPF box that draws the glyphs ignores the overrides, so the box that loads images is the one to read.
		Assert.AreSame(image, MessageBoxPresenter.CreateContent("Text", icon, options with { UsePathIcons = false }).IconImage);
#endif // AVALONIAMESSAGEBOX

		foreach (MessageBoxIcon other in new[] { MessageBoxIcon.Question, MessageBoxIcon.Error, MessageBoxIcon.Warning, MessageBoxIcon.Information }.Where(other => other != icon))
			Assert.AreNotSame(image, MessageBoxPresenter.CreateContent("Text", other, options).IconImage);
	}

	[TestMethod]
	public void ABoxWithoutAnIcon_ShowsNoImage_AndLoadsNoSystemIcon() =>
		Assert.IsNull(MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.None, MessageBoxWindowOptions.Default).IconImage);

	[TestMethod]
	public void ConfigureContent_RunsOnceBeforeTheBoxShows_AndWhatItSetsWinsOverTheTheme()
	{
		int calls = 0;

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				ConfigureContent = content =>
				{
					calls++;
					content.MinButtonWidth = 150;

					Assert.AreEqual("Save the changes?", content.Message);
					Assert.IsEmpty(content.Buttons, "The hook runs before the content holds its buttons.");
				},
			}
		);

		try
		{
			Assert.AreEqual(1, calls);
			Assert.IsTrue(window.Buttons.All(button => button.MinWidth == 150.0));
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void ConfigureContent_AnImageItSets_IsNotReplacedByTheImageOfTheIcon()
	{
		IconImage image = MessageBoxWindowTestHelpers.CreateImage();

		MessageBoxContent content = MessageBoxPresenter.CreateContent(
			"Text",
			MessageBoxIcon.Error,

			MessageBoxWindowOptions.Default with
			{
				ConfigureContent = c => c.IconImage = image,
			}
		);

		Assert.AreSame(image, content.IconImage);
	}

	[TestMethod]
	public void ConfigureContent_AnExceptionItThrows_ReachesTheCaller()
	{
		MessageBoxWindowOptions options = MessageBoxWindowOptions.Default with
		{
			ConfigureContent = _ => throw new InvalidOperationException("hook"),
		};

		Assert.ThrowsExactly<InvalidOperationException>(() => MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.None, options));
	}

	[TestMethod]
	public void WindowStartupLocation_CenterOwner_WithoutAnOwner_CentersOnTheScreen()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.AreEqual(WindowStartupLocation.CenterScreen, window.WindowStartupLocation);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheSettingsThatNameAWindow_ReachTheWindow()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				ShowInTaskbar = true,
				Topmost = true,
				WindowStartupLocation = WindowStartupLocation.Manual,
			}
		);

		try
		{
			Assert.IsTrue(window.ShowInTaskbar);
			Assert.IsTrue(window.Topmost);
			Assert.AreEqual(WindowStartupLocation.Manual, window.WindowStartupLocation);
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheTitleOfTheWindow_IsTheCaption()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.AreEqual("Unsaved changes", window.Title);
		}
		finally
		{
			window.Close();
		}
	}

	private static MessageBoxWindowOptions PathIcons(MessageBoxWindowOptions options)
	{
#if AVALONIAMESSAGEBOX
		return options;
#else
		return options with { UsePathIcons = true };
#endif // AVALONIAMESSAGEBOX
	}

#if !AVALONIAMESSAGEBOX
	[TestMethod]
	public void UsePathIcons_DrawsTheGlyph_AndTheDefaultLoadsTheSystemIcon()
	{
		Assert.IsNull(MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.Question, MessageBoxWindowOptions.Default with { UsePathIcons = true }).IconImage);
		Assert.IsNotNull(MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.Question, MessageBoxWindowOptions.Default).IconImage);
	}
#else
	[TestMethod]
	public void TheDefaultIcon_IsTheGlyph() =>
		Assert.IsNull(MessageBoxPresenter.CreateContent("Text", MessageBoxIcon.Question, MessageBoxWindowOptions.Default).IconImage);
#endif // AVALONIAMESSAGEBOX
}
