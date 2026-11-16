using System.Windows;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// A child that behaves like wrapping text: 1000 device-independent pixels of text, 20 high per line,
/// wrapped at the width it is offered.
/// </summary>
internal sealed class StubWrappingElement : FrameworkElement
{
	internal Size LastConstraint { get; private set; }

	protected override Size MeasureOverride(Size availableSize)
	{
		LastConstraint = availableSize;

		double width = double.IsInfinity(availableSize.Width) ? 1000 : Math.Min(1000, availableSize.Width);

		return new Size(width, Math.Ceiling(1000 / Math.Max(1, width)) * 20);
	}
}
