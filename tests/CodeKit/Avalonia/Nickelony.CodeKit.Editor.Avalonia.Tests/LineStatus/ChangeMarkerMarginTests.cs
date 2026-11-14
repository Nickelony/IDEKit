using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// The AvaloniaEdit binding of the shared <see cref="ChangeMarkerMarginTestsBase"/> change-marker margin scenarios; it supplies the arranged-width
/// and marker-bounds hooks and adds the styled-property registration scenarios.
/// </summary>
[AvaloniaTestClass]
public sealed class ChangeMarkerMarginTests : ChangeMarkerMarginTestsBase
{
	[TestMethod]
	public void MarginWidthProperty_EffectiveDefaultIsFourDip_BaseRegistrationIsSixteenDip()
	{
		// The property is registered on LineStatusMarginBase; ChangeMarkerMargin overrides its default value.
		Assert.AreEqual(16.0, LineStatusMarginBase.MarginWidthProperty.GetDefaultValue(typeof(LineStatusMarginBase)));

		// Creating the margin runs ChangeMarkerMargin's static registration (the metadata override), so the
		// default-value read below does not depend on another test having created an instance first.
		ChangeMarkerMargin margin = CreateMargin();

		Assert.AreEqual(4.0, ChangeMarkerMargin.MarginWidthProperty.GetDefaultValue(typeof(ChangeMarkerMargin)));

		Assert.AreEqual(4.0, margin.MarginWidth);

		// Avalonia has no FrameworkPropertyMetadata AffectsMeasure/AffectsRender flags. The base
		// registration calls AffectsMeasure<LineStatusMarginBase>(MarginWidthProperty), which the behavioral
		// check below pins instead of reading the flag.
		margin.Measure(new Size(100.0, 100.0));

		Assert.IsTrue(margin.IsMeasureValid);

		margin.MarginWidth = 8.0;

		Assert.IsFalse(margin.IsMeasureValid, "Changing MarginWidth must invalidate the margin's measure.");
	}

	[TestMethod]
	public void MarkerBrushProperty_WithoutATheme_IsTheImmutableBlueFallback()
	{
		IBrush brush = new ChangeMarkerMargin(new StubLineStatusSource(() => null, [])).MarkerBrush;

		Assert.AreEqual(Color.FromRgb(0x1E, 0x90, 0xFF), ((ISolidColorBrush)brush).Color);

		// Avalonia has no Freeze; the fallback is an immutable (frozen-equivalent) brush.
		Assert.IsInstanceOfType<ImmutableSolidColorBrush>(brush);
	}

	protected override double GetArrangedWidth(LineStatusMarginBase margin) => margin.Bounds.Width;

	protected override Rect CaptureMarkerBounds(LineStatusMarginBase margin, VisualLine visualLine)
	{
		var drawing = new DrawingGroup();

		using (DrawingContext drawingContext = drawing.Open())
			margin.DrawMarker(drawingContext, visualLine, 0.0);

		return drawing.GetBounds();
	}
}
