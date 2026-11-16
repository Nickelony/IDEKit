#if AVALONIA
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Pins the validation of the code-action presentation options, which reject a missing member where it is assigned.
/// </summary>
[STATestClass]
public sealed class CodeActionPresentationOptionsTests
{
	[TestMethod]
	public void PresentationOptions_NullMenuOptions_ThrowAtAssignment() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CodeActionPresentationOptions.Default with { MenuOptions = null! });
}
