#if AVALONIAMESSAGEBOX
namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies that a theme restyles the window and its buttons through the style keys: a WPF window looks them up as resources, and an Avalonia
/// window adds them as style classes.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowThemingTests
{
	[TestMethod]
	public void TheStyleKeys_AreStable()
	{
		Assert.AreEqual("MessageBoxWindow", MessageBoxWindow.WindowStyleKey);
		Assert.AreEqual("MessageBoxButton", MessageBoxWindow.ButtonStyleKey);
	}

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
	public void TheButtonStyleKey_StylesEveryButton()
	{
#if AVALONIAMESSAGEBOX
		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(MessageBoxWindowOptions.Default);

		try
		{
			Assert.IsTrue(window.Buttons.All(button => button.Classes.Contains(MessageBoxWindow.ButtonStyleKey)));
		}
		finally
		{
			window.Close();
		}
#else
		var style = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default,
			prepare: box => box.Resources[MessageBoxWindow.ButtonStyleKey] = style
		);

		try
		{
			Assert.IsTrue(window.Buttons.All(button => ReferenceEquals(style, button.Style)));
		}
		finally
		{
			window.Close();
		}
#endif // AVALONIAMESSAGEBOX
	}

	[TestMethod]
	public void TheStyleKeyOfAButton_AppliesToThatButtonOnly_AndWinsOverTheButtonStyleOverrideKey()
	{
		var themed = MessageBoxWindowTestHelpers.CreateButtonStyle();
		var overridden = MessageBoxWindowTestHelpers.CreateButtonStyle();
		var own = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindow.Create(
			message: "Keep it?",
			caption: null,
			icon: MessageBoxIcon.None,
			options: MessageBoxWindowTestHelpers.Quiet(MessageBoxWindowOptions.Default with { ButtonStyleOverrideKey = "custom" })
		);

#if !AVALONIAMESSAGEBOX
		window.Resources[MessageBoxWindow.ButtonStyleKey] = themed;
		window.Resources["custom"] = overridden;
		window.Resources["accent big"] = own;
#endif // AVALONIAMESSAGEBOX

		MessageBoxButton<MessageBoxOutcome>[] buttons =
		[
			new(Content: "Save", Outcome: MessageBoxOutcome.Yes, Roles: MessageBoxButtonRoles.Default, StyleKey: "accent big"),
			new("Discard", MessageBoxOutcome.No),
		];

		_ = MessageBoxWindowTestHelpers.PresentAsync(window, buttons);

		try
		{
#if AVALONIAMESSAGEBOX
			Assert.IsTrue(window.Buttons[0].Classes.Contains(MessageBoxWindow.ButtonStyleKey));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("custom"));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("accent"));
			Assert.IsTrue(window.Buttons[0].Classes.Contains("big"));
			Assert.IsTrue(window.Buttons[1].Classes.Contains("custom"));
			Assert.IsFalse(window.Buttons[1].Classes.Contains("accent"));
#else
			Assert.AreSame(own, window.Buttons[0].Style);
			Assert.AreSame(overridden, window.Buttons[1].Style);
#endif // AVALONIAMESSAGEBOX
		}
		finally
		{
			window.Close();
		}
	}

#if !AVALONIAMESSAGEBOX
	[TestMethod]
	public void TheButtonStyleOverrideKey_WithoutAResource_KeepsTheThemedButtonStyle()
	{
		var themed = MessageBoxWindowTestHelpers.CreateButtonStyle();

		MessageBoxWindow window = MessageBoxWindowTestHelpers.Open(
			MessageBoxWindowOptions.Default with
			{
				ButtonStyleOverrideKey = "missing",
			},

			prepare: box => box.Resources[MessageBoxWindow.ButtonStyleKey] = themed
		);

		try
		{
			Assert.IsTrue(window.Buttons.All(button => ReferenceEquals(themed, button.Style)));
		}
		finally
		{
			window.Close();
		}
	}
#endif // AVALONIAMESSAGEBOX
}
