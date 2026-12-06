#if AVALONIA
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using FontStretches = Avalonia.Media.FontStretch;
using FontStyles = Avalonia.Media.FontStyle;
using FontWeights = Avalonia.Media.FontWeight;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using FontStretches = System.Windows.FontStretches;
using FontStyles = System.Windows.FontStyles;
using FontWeights = System.Windows.FontWeights;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
public sealed class TextRunStyleTests
{
	[TestMethod]
	public void Empty_RequestsNoFormatting()
	{
		Assert.IsFalse(TextRunStyle.Empty.HasFormatting);
		Assert.IsNull(TextRunStyle.Empty.Foreground);
		Assert.IsFalse(TextRunStyle.Empty.IsBold);
		Assert.IsFalse(TextRunStyle.Empty.IsItalic);
		Assert.IsNull(TextRunStyle.Empty.TextDecorations);
	}

	[TestMethod]
	public void HasFormatting_ReflectsAnyRequestedFormatting()
	{
		Assert.IsTrue(new TextRunStyle(Foreground: Brushes.Red, IsBold: false, IsItalic: false, TextDecorations: null).HasFormatting);
		Assert.IsTrue(new TextRunStyle(Foreground: null, IsBold: true, IsItalic: false, TextDecorations: null).HasFormatting);
		Assert.IsTrue(new TextRunStyle(Foreground: null, IsBold: false, IsItalic: true, TextDecorations: null).HasFormatting);

		Assert.IsTrue(
			new TextRunStyle(Foreground: null, IsBold: false, IsItalic: false, TextDecorations: TextDecorations.Strikethrough).HasFormatting
		);

		Assert.IsFalse(new TextRunStyle(Foreground: null, IsBold: false, IsItalic: false, TextDecorations: null).HasFormatting);
	}

	[TestMethod]
	public void HasFormatting_EmptyTextDecorationCollection_RequestsNoFormatting()
	{
		// A non-null but empty collection requests nothing, so it must not count as formatting.
		Assert.IsFalse(new TextRunStyle(Foreground: null, IsBold: false, IsItalic: false, TextDecorations: []).HasFormatting);
	}

	[TestMethod]
	public void CreateTypeface_AppliesBoldAndItalicAndPreservesBaseStyle()
	{
		var baseTypeface = new Typeface(
			fontFamily: new FontFamily("Segoe UI"),
			style: FontStyles.Normal,
			weight: FontWeights.Normal,
			stretch: FontStretches.Normal
		);

		Typeface bold = new TextRunStyle(Foreground: null, IsBold: true, IsItalic: false, TextDecorations: null).CreateTypeface(baseTypeface);
		Typeface italic = new TextRunStyle(Foreground: null, IsBold: false, IsItalic: true, TextDecorations: null).CreateTypeface(baseTypeface);

		Assert.AreEqual(FontWeights.Bold, bold.Weight);
		Assert.AreEqual(FontStyles.Normal, bold.Style);
		Assert.AreEqual(FontWeights.Normal, italic.Weight);
		Assert.AreEqual(FontStyles.Italic, italic.Style);
	}

	[TestMethod]
	public void CreateTypeface_WithBoldAndItalic_AppliesTraitsAndPreservesBaseFamilyAndStretch()
	{
		var baseTypeface = new Typeface(
			fontFamily: new FontFamily("Segoe UI"),
			style: FontStyles.Normal,
			weight: FontWeights.Normal,
			stretch: FontStretches.Condensed
		);

		Typeface derived = new TextRunStyle(Foreground: null, IsBold: true, IsItalic: true, TextDecorations: null).CreateTypeface(baseTypeface);

		Assert.AreEqual(FontWeights.Bold, derived.Weight);
		Assert.AreEqual(FontStyles.Italic, derived.Style);
		Assert.AreEqual(baseTypeface.FontFamily, derived.FontFamily);
		Assert.AreEqual(FontStretches.Condensed, derived.Stretch);
	}

	[TestMethod]
	public void CreateTypeface_WithoutFontTraits_PreservesBaseTypeface()
	{
		var baseTypeface = new Typeface(
			fontFamily: new FontFamily("Segoe UI"),
			style: FontStyles.Oblique,
			weight: FontWeights.Light,
			stretch: FontStretches.Expanded
		);

		Typeface derived = new TextRunStyle(Foreground: null, IsBold: false, IsItalic: false, TextDecorations: null).CreateTypeface(baseTypeface);

		Assert.AreEqual(baseTypeface.FontFamily, derived.FontFamily);
		Assert.AreEqual(baseTypeface.Style, derived.Style);
		Assert.AreEqual(baseTypeface.Weight, derived.Weight);
		Assert.AreEqual(baseTypeface.Stretch, derived.Stretch);
	}

#if !AVALONIA
	// Avalonia's Typeface is a value type, so its CreateTypeface takes the base typeface by value and has no null check to pin.
	[TestMethod]
	public void CreateTypeface_NullBaseTypeface_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => TextRunStyle.Empty.CreateTypeface(null!));
#endif
}
