#if AVALONIAEDIT
using Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Pins the validation of the host-side code-action menu theme, which rejects a missing brush where it is assigned.</summary>
[STATestClass]
public sealed class CodeActionMenuThemeTests
{
	[TestMethod]
	public void PresentationOptions_NullMembers_ThrowAtAssignment()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeActionPresentationOptions.Default with { MenuTheme = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeActionPresentationOptions.Default with { MenuOptions = null! });
	}

	[TestMethod]
	public void Theme_NullBrushes_ThrowAtAssignment()
	{
		// The theme self-validates, so the failure site is the offending object initializer instead of the
		// presenter constructor (matching the options records).
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeActionMenuTheme
			{
				BorderBrush = null!,
				Background = Brushes.Black,
				Foreground = Brushes.White,
			}
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeActionMenuTheme
			{
				BorderBrush = Brushes.Gray,
				Background = null!,
				Foreground = Brushes.White,
			}
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new CodeActionMenuTheme
			{
				BorderBrush = Brushes.Gray,
				Background = Brushes.Black,
				Foreground = null!,
			}
		);
	}
}
