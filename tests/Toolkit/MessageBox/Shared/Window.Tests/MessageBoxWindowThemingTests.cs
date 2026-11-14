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
	public void TheWindowStyleHook_IsStable() =>
#if AVALONIAMESSAGEBOX
		Assert.AreEqual("nickelony-message-box-window", MessageBoxResourceKeys.MessageBoxWindowStyleClass);
#else
		Assert.AreEqual("MessageBoxWindowStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxWindowStyle));
#endif // AVALONIAMESSAGEBOX

	[TestMethod]
	public void TheButtonStyleHook_IsStable() =>
#if AVALONIAMESSAGEBOX
		Assert.AreEqual("nickelony-message-box-button", MessageBoxResourceKeys.MessageBoxContentButtonStyleClass);
#else
		Assert.AreEqual("MessageBoxContentButtonStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxContentButtonStyle));
#endif // AVALONIAMESSAGEBOX

	[TestMethod]
	public void TheWindowStyleKey_StylesTheWindow()
	{
#if AVALONIAMESSAGEBOX
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.IsTrue(window.Classes.Contains(MessageBoxResourceKeys.MessageBoxWindowStyleClass));
		}
		finally
		{
			window.Close();
		}
#else
		var style = MessageBoxWindowTestHelpers.CreateWindowStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default,
			prepare: box => box.Resources[MessageBoxResourceKeys.MessageBoxWindowStyle] = style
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
				box.Resources[MessageBoxResourceKeys.MessageBoxWindowStyle] = themed;
				box.Resources["custom"] = overridden;
#endif // AVALONIAMESSAGEBOX
			}
		);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Classes.Contains(MessageBoxResourceKeys.MessageBoxWindowStyleClass));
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
#if !AVALONIAMESSAGEBOX
		var style = MessageBoxWindowTestHelpers.CreateButtonStyle();
#endif // AVALONIAMESSAGEBOX

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
#if !AVALONIAMESSAGEBOX
				ConfigureContent = content => content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = style,
#endif // AVALONIAMESSAGEBOX
			}
		);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Buttons.All(button => button.Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass)));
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
#if !AVALONIAMESSAGEBOX
		var contentStyle = MessageBoxWindowTestHelpers.CreateButtonStyle();
#endif // AVALONIAMESSAGEBOX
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
#if !AVALONIAMESSAGEBOX
						content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = contentStyle;
#endif // AVALONIAMESSAGEBOX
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
			Assert.IsTrue(window.Buttons[0].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("accent"));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("big"));
			Assert.IsTrue(window.Buttons[1].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass));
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

#if !AVALONIAMESSAGEBOX
	private static string ResourceKeyName(object key) => (string)((System.Windows.ComponentResourceKey)key).ResourceId;
#endif // AVALONIAMESSAGEBOX
}
