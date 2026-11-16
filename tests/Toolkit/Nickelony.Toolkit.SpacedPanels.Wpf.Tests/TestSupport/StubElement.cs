using System.Windows;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// A child of fixed size that never asks for more than it is offered, and that records how it was measured
/// and how often it was arranged.
/// </summary>
internal sealed class StubElement(double width, double height) : FrameworkElement
{
	internal Size LastConstraint { get; private set; }

	internal int ArrangeCount { get; set; }

	protected override Size MeasureOverride(Size availableSize)
	{
		LastConstraint = availableSize;
		return new Size(Math.Min(width, availableSize.Width), Math.Min(height, availableSize.Height));
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		ArrangeCount++;
		return finalSize;
	}
}
