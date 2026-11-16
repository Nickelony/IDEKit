#if AVALONIA
using Avalonia.Styling;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that a host restyles the window and the buttons of a box through keys: a WPF window looks
/// them up as resources, and an Avalonia window adds them as style classes.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowThemingTests
{
	[TestMethod]
	public void TheWindowStyleHook_IsStable() =>
#if AVALONIA
		Assert.AreEqual("nickelony-message-box-window", MessageBoxResourceKeys.MessageBoxWindowStyleClass);
#else
		Assert.AreEqual("MessageBoxWindowStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxWindowStyle));
#endif // AVALONIA

	[TestMethod]
	public void TheButtonStyleHook_IsStable() =>
#if AVALONIA
		Assert.AreEqual("nickelony-message-box-button", MessageBoxResourceKeys.MessageBoxContentButtonStyleClass);
#else
		Assert.AreEqual("MessageBoxContentButtonStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxContentButtonStyle));
#endif // AVALONIA

	[TestMethod]
	public void TheWindowStyleKey_StylesTheWindow()
	{
#if AVALONIA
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
		Style style = MessageBoxWindowTestHelpers.CreateWindowStyle();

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
#endif // AVALONIA
	}

	[TestMethod]
	public void TheWindowStyleOverrideKey_WinsOverTheWindowStyleKey()
	{
		Style themed = MessageBoxWindowTestHelpers.CreateWindowStyle();
		Style overridden = MessageBoxWindowTestHelpers.CreateWindowStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				WindowStyleOverrideKey = "custom",
			},

			prepare: box =>
			{
#if !AVALONIA
				box.Resources[MessageBoxResourceKeys.MessageBoxWindowStyle] = themed;
				box.Resources["custom"] = overridden;
#endif // AVALONIA
			}
		);

		try
		{
#if AVALONIA
			Assert.IsTrue(window.Classes.Contains(MessageBoxResourceKeys.MessageBoxWindowStyleClass));
			Assert.IsTrue(window.Classes.Contains("custom"));
#else
			Assert.AreSame(overridden, window.Style);
			Assert.AreNotSame(themed, window.Style);
#endif // AVALONIA
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheButtonStyleKeyOfTheContent_StylesEveryButton()
	{
#if !AVALONIA
		Style style = MessageBoxWindowTestHelpers.CreateButtonStyle();
#endif // AVALONIA

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
#if !AVALONIA
				ConfigureContent = content => content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = style,
#endif // AVALONIA
			}
		);

		try
		{
#if AVALONIA
			Assert.IsTrue(window.Buttons.All(button => button.Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass)));
#else
			Assert.IsTrue(window.Buttons.All(button => ReferenceEquals(style, button.Style)));
#endif // AVALONIA
		}
		finally
		{
			window.Close();
		}
	}

	[TestMethod]
	public void TheStyleKeyOfAButton_AppliesToThatButtonOnly_AndTheOthersTakeTheButtonStyleKeyOfTheContent()
	{
#if !AVALONIA
		Style contentStyle = MessageBoxWindowTestHelpers.CreateButtonStyle();
#endif // AVALONIA
		Style own = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Create(
			message: "Keep it?",
			caption: null,
			icon: MessageBoxIcon.None,

			options: MessageBoxWindowTestHelpers.Quiet(
				MessageBoxWindowOptions.Default with
				{
					ConfigureContent = content =>
					{
#if !AVALONIA
						content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = contentStyle;
#endif // AVALONIA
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
#if AVALONIA
			Assert.IsTrue(window.Buttons[0].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("accent"));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("big"));
			Assert.IsTrue(window.Buttons[1].Classes.Contains(MessageBoxResourceKeys.MessageBoxContentButtonStyleClass));
			Assert.IsFalse(window.Buttons[1].Classes.Contains("accent"));
#else
			Assert.AreSame(own, window.Buttons[0].Style);
			Assert.AreSame(contentStyle, window.Buttons[1].Style);
#endif // AVALONIA
		}
		finally
		{
			window.Close();
		}
	}

#if !AVALONIA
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
#endif // AVALONIA

#if !AVALONIA
	private static string ResourceKeyName(object key) => (string)((System.Windows.ComponentResourceKey)key).ResourceId;
#endif // AVALONIA
}
