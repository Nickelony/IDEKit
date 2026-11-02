using Avalonia.Media;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="TextRunStyleApplierTestsBase"/> run-style scenarios; it supplies the font-family
/// and typeface-construction hooks.
/// </summary>
[AvaloniaTestClass]
public sealed class TextRunStyleApplierTests : TextRunStyleApplierTestsBase
{
	protected override string GetFontFamilyName(FontFamily fontFamily) => fontFamily.Name;

	protected override Typeface CreateNamedTypeface(string fontFamilyName) => new(new FontFamily(fontFamilyName));
}
