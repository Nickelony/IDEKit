using Avalonia.Controls;
using Avalonia.Styling;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

/// <summary>
/// Verifies that a box reports the high-contrast variant as a pseudo-class, which the theme selects to give the buttons an outline.
/// </summary>
[TestClass]
public sealed class MessageBoxHighContrastTests
{
	[TestMethod]
	public void TheHighContrastVariant_SetsThePseudoClassOfTheBox_AndAnotherVariantClearsIt()
	{
		MessageBoxContent content = new();
		ThemeVariantScope scope = new() { RequestedThemeVariant = ThemeVariantResolver.HighContrast, Child = content };

		using HostWindow host = AvaloniaToolkitTestHost.ShowInHostWindow(scope);

		Assert.IsTrue(content.Classes.Contains(":high-contrast"));

		scope.RequestedThemeVariant = ThemeVariant.Light;

		Assert.IsFalse(content.Classes.Contains(":high-contrast"));
	}
}
