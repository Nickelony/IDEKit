using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

/// <summary>
/// Verifies the border of the buttons of a box: under the high-contrast variant each button keeps the border brush
/// of the box in every state, no other button of the application takes it, and another variant keeps the Fluent border.
/// </summary>
[TestClass]
public sealed class MessageBoxButtonBorderTests
{
	public enum ButtonState
	{
		Normal,
		PointerOver,
		Pressed,
		Disabled,
	}

	[TestMethod]
	[DataRow(ButtonState.Normal)]
	[DataRow(ButtonState.PointerOver)]
	[DataRow(ButtonState.Pressed)]
	[DataRow(ButtonState.Disabled)]
	public void UnderHighContrast_AButtonOfTheBox_KeepsTheBorderBrushOfTheBox_InEveryState(ButtonState state)
	{
		using var host = TestHost.Show(ThemeVariantResolver.HighContrast);

		host.Drive(host.BoxButton, state);

		AssertSolid(host.Content.BorderBrush, TestHost.PresenterOf(host.BoxButton).BorderBrush);
		Assert.AreEqual(new Thickness(1), TestHost.PresenterOf(host.BoxButton).BorderThickness);
	}

	[TestMethod]
	[DataRow(ButtonState.Normal)]
	[DataRow(ButtonState.PointerOver)]
	[DataRow(ButtonState.Pressed)]
	[DataRow(ButtonState.Disabled)]
	public void UnderHighContrast_AButtonOutsideTheBox_KeepsTheFluentBorder(ButtonState state)
	{
		using var host = TestHost.Show(ThemeVariantResolver.HighContrast);

		host.Drive(host.OtherButton, state);

		// Fluent defines no high-contrast entry, so the variant falls back to the Dark value of the key.
		Assert.IsTrue(host.OtherButton.TryFindResource(FluentKeyOf(state), ThemeVariant.Dark, out object? fluent));
		Assert.AreSame(fluent, TestHost.PresenterOf(host.OtherButton).BorderBrush);
	}

	[TestMethod]
	[DataRow(ButtonState.Normal)]
	[DataRow(ButtonState.PointerOver)]
	[DataRow(ButtonState.Pressed)]
	[DataRow(ButtonState.Disabled)]
	public void UnderDark_AButtonOfTheBox_KeepsTheFluentBorder(ButtonState state)
	{
		using var host = TestHost.Show(ThemeVariant.Dark);

		host.Drive(host.BoxButton, state);

		Assert.IsTrue(host.BoxButton.TryFindResource(FluentKeyOf(state), ThemeVariant.Dark, out object? fluent));
		Assert.AreSame(fluent, TestHost.PresenterOf(host.BoxButton).BorderBrush);
	}

	// The key that the Fluent button reads for the border of its presenter in the state.
	private static string FluentKeyOf(ButtonState state)
	{
		return state switch
		{
			ButtonState.PointerOver => "ButtonBorderBrushPointerOver",
			ButtonState.Pressed => "ButtonBorderBrushPressed",
			ButtonState.Disabled => "ButtonBorderBrushDisabled",
			_ => "ButtonBorderBrush",
		};
	}

	private static void AssertSolid(IBrush? expected, IBrush? actual)
	{
		Assert.IsInstanceOfType<ISolidColorBrush>(expected);
		Assert.IsInstanceOfType<ISolidColorBrush>(actual);
		Assert.AreEqual(((ISolidColorBrush)expected).Color, ((ISolidColorBrush)actual).Color);
	}

	// A box with two buttons beside a plain button, in a scope of one theme variant, shown in a host window.
	private sealed class TestHost : IDisposable
	{
		private readonly HostWindow _host;

		private TestHost(HostWindow host, MessageBoxContent content, Button other)
		{
			_host = host;

			Content = content;
			OtherButton = other;
		}

		internal MessageBoxContent Content { get; }

		internal Button BoxButton => Content.Buttons[0];

		internal Button OtherButton { get; }

		internal static TestHost Show(ThemeVariant variant)
		{
			var content = new MessageBoxContent();
			var other = new Button { Content = "Other" };
			var panel = new StackPanel { Children = { content, other } };
			var scope = new ThemeVariantScope { RequestedThemeVariant = variant, Child = panel };

			HostWindow host = AvaloniaToolkitTestHost.ShowInHostWindow(scope);

			content.ApplyTemplate();

			content.SetButtons(
				new MessageBoxButton<MessageBoxOutcome>[] { new("Yes", MessageBoxOutcome.Yes), new("No", MessageBoxOutcome.No) },
				_ => { }
			);

			Settle();

			return new TestHost(host, content, other);
		}

		internal static ContentPresenter PresenterOf(Button button) =>
			button.GetVisualDescendants().OfType<ContentPresenter>().First(presenter => presenter.Name == "PART_ContentPresenter");

		// Puts the button in the state with the input of the headless platform, so the pseudo-classes of Fluent are the ones a user causes.
		internal void Drive(Button button, ButtonState state)
		{
			button.IsEnabled = state != ButtonState.Disabled;

			if (state is ButtonState.PointerOver or ButtonState.Pressed)
			{
				Point center =
					button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), _host)
					?? throw new InvalidOperationException("The button is not in the window.");

				_host.MouseMove(center);

				if (state == ButtonState.Pressed)
					_host.MouseDown(center, MouseButton.Left);
			}

			Settle();

			string? pseudoClass = state switch
			{
				ButtonState.PointerOver => ":pointerover",
				ButtonState.Pressed => ":pressed",
				ButtonState.Disabled => ":disabled",
				_ => null,
			};

			if (pseudoClass is not null)
				Assert.IsTrue(button.Classes.Contains(pseudoClass), $"The input did not put the button in the state {pseudoClass}.");
		}

		public void Dispose() => _host.Dispose();

		private static void Settle()
		{
			Dispatcher.UIThread.RunJobs();
			AvaloniaHeadlessPlatform.ForceRenderTimerTick();
			Dispatcher.UIThread.RunJobs();
		}
	}
}
