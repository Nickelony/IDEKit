#if AVALONIA
using Avalonia.Styling;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that a host restyles the buttons of a box through keys: a WPF box looks them up as resources, and an Avalonia
/// box adds them as style classes.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresenterThemingTests
{
	[TestMethod]
	public void TheButtonStyleHook_IsStable() =>
#if AVALONIA
		Assert.AreEqual("nickelony-message-box-button", MessageBoxResourceKeys.MessageBoxContentButtonStyleClass);
#else
		Assert.AreEqual("MessageBoxContentButtonStyle", ResourceKeyName(MessageBoxResourceKeys.MessageBoxContentButtonStyle));
#endif // AVALONIA

	[TestMethod]
	public void TheButtonStyleKeyOfTheContent_StylesEveryButton()
	{
#if !AVALONIA
		Style style = MessageBoxPresenterTestHelpers.CreateButtonStyle();
#endif // AVALONIA

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default with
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
		Style contentStyle = MessageBoxPresenterTestHelpers.CreateButtonStyle();
#endif // AVALONIA
		Style own = MessageBoxPresenterTestHelpers.CreateButtonStyle();

		MessageBoxButton<MessageBoxOutcome>[] buttons =
		[
			new(Content: "Save", Outcome: MessageBoxOutcome.Yes, Roles: ModalButtonRoles.Default, StyleKey: "accent big"),
			new("Discard", MessageBoxOutcome.No),
		];

		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(
			MessageBoxPresentationOptions.Default with
			{
				ConfigureContent = content =>
				{
#if !AVALONIA
					content.Resources[MessageBoxResourceKeys.MessageBoxContentButtonStyle] = contentStyle;
#endif // AVALONIA
					content.Resources["accent big"] = own;
				},
			},

			buttons,
			out _,
			caption: null,
			icon: MessageBoxIcon.None,
			message: "Keep it?"
		);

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
		MessageBoxTestHost window = MessageBoxPresenterTestHelpers.Open(MessageBoxPresentationOptions.Default);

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
