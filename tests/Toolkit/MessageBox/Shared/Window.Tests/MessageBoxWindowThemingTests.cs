#if AVALONIAMESSAGEBOX
namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies that a host restyles the window and the buttons of a box through keys: a WPF window looks them up as resources, and an Avalonia window
/// adds them as style classes.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowThemingTests
{
	[TestMethod]
	public void TheWindowStyleKey_IsStable() => Assert.AreEqual("MessageBoxWindow", MessageBoxWindow.WindowStyleKey);

	[TestMethod]
	public void TheButtonStyleKey_IsTheKeyOfTheContentAndNamesItsOwner() =>
		Assert.AreEqual("MessageBoxContentButtonStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxContentButtonStyle));

	[TestMethod]
	public void TheWindowStyleKey_StylesTheWindow()
	{
#if AVALONIAMESSAGEBOX
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.IsTrue(window.Classes.Contains(MessageBoxWindow.WindowStyleKey));
		}
		finally
		{
			window.Close();
		}
#else
		var style = MessageBoxWindowTestHelpers.CreateWindowStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default,
			prepare: box => box.Resources[MessageBoxWindow.WindowStyleKey] = style
		);

		try
		{
			Assert.AreSame(style, window.Style);
		}
		finally
		{
			window.Close();
		}
#endif // AVALONIAMESSAGEBOX
	}

	[TestMethod]
	public void TheWindowStyleOverrideKey_WinsOverTheWindowStyleKey()
	{
		var themed = MessageBoxWindowTestHelpers.CreateWindowStyle();
		var overridden = MessageBoxWindowTestHelpers.CreateWindowStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				WindowStyleOverrideKey = "custom",
			},

			prepare: box =>
			{
#if !AVALONIAMESSAGEBOX
				box.Resources[MessageBoxWindow.WindowStyleKey] = themed;
				box.Resources["custom"] = overridden;
#endif // AVALONIAMESSAGEBOX
			}
		);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Classes.Contains(MessageBoxWindow.WindowStyleKey));
			Assert.IsTrue(window.Classes.Contains("custom"));
#else
			Assert.AreSame(overridden, window.Style);
			Assert.AreNotSame(themed, window.Style);
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheButtonStyleKeyOfTheContent_StylesEveryButton()
	{
		var style = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				ConfigureContent = content => content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = style,
			}
		);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Buttons.All(button => button.Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyle)));
#else
			Assert.IsTrue(window.Buttons.All(button => ReferenceEquals(style, button.Style)));
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheStyleKeyOfAButton_AppliesToThatButtonOnly_AndTheOthersTakeTheButtonStyleKeyOfTheContent()
	{
		var contentStyle = MessageBoxWindowTestHelpers.CreateButtonStyle();
		var own = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Create(
			message: "Keep it?",
			caption: null,
			icon: MessageBoxIcon.None,

			options: MessageBoxWindowTestHelpers.Quiet(
				MessageBoxWindowOptions.Default with
				{
					ConfigureContent = content =>
					{
						content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = contentStyle;
						content.Resources["accent big"] = own;
					},
				}
			)
		);

		MessageBoxButton<MessageBoxOutcome>[] buttons =
		[
			new(Content: "Save", Outcome: MessageBoxOutcome.Yes, Roles: MessageBoxButtonRoles.Default, StyleKey: "accent big"),
			new("Discard", MessageBoxOutcome.No),
		];

		_ = MessageBoxWindowTestHelpers.PresentAsync(window, buttons);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Buttons[0].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyle));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("accent"));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("big"));
			Assert.IsTrue(window.Buttons[1].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyle));
			Assert.IsFalse(window.Buttons[1].Classes.Contains("accent"));
#else
			Assert.AreSame(own, window.Buttons[0].Style);
			Assert.AreSame(contentStyle, window.Buttons[1].Style);
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

#if !AVALONIAMESSAGEBOX
	[TestMethod]
	public void TheButtonStyleKeyOfTheContent_WithoutAResource_KeepsTheStyleOfTheButtonType()
	{
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.IsTrue(window.Buttons.All(button => button.Style is null));
		}
		finally
		{
			window.Close();
		}
	}
#endif // AVALONIAMESSAGEBOX

	private static string ResourceKeyName(object key)
	{
#if AVALONIAMESSAGEBOX
		return (string)key;
#else
		return (string)((System.Windows.ComponentResourceKey)key).ResourceId;
#endif // AVALONIAMESSAGEBOX
	}
}
