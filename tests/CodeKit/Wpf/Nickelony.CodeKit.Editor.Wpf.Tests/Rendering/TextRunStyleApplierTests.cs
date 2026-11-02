using System.Windows.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="TextRunStyleApplierTestsBase"/> run-style scenarios;
/// it supplies the WPF font-family and typeface-construction hooks.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class TextRunStyleApplierTests : TextRunStyleApplierTestsBase
{
	protected override string GetFontFamilyName(FontFamily fontFamily) => fontFamily.Source;

	protected override Typeface CreateNamedTypeface(string fontFamilyName) => new(fontFamilyName);
}
