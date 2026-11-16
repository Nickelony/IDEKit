using System.Collections;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Nickelony.Toolkit.MessageBox.Wpf;

/// <summary>
/// Puts a <see cref="MessageBoxOverlay"/> into the adorner layer of a window, sized to the element it adorns.
/// </summary>
/// <remarks>
/// The adorner layer accepts only adorners, and a templated control inside an adorner follows a change of the theme,
/// so the overlay is a visual and logical child of this adorner instead of an adorner itself.
/// </remarks>
internal sealed class MessageBoxOverlayAdorner : Adorner
{
	private readonly MessageBoxOverlay _overlay;

	internal MessageBoxOverlayAdorner(UIElement adornedElement, MessageBoxOverlay overlay)
		: base(adornedElement)
	{
		_overlay = overlay;

		AddVisualChild(overlay);
		AddLogicalChild(overlay);
	}

	/// <inheritdoc/>
	protected override int VisualChildrenCount => 1;

	/// <inheritdoc/>
	protected override IEnumerator LogicalChildren
	{
		get { yield return _overlay; }
	}

	/// <summary>Takes the overlay out of the visual and logical trees of this adorner.</summary>
	internal void Detach()
	{
		RemoveLogicalChild(_overlay);
		RemoveVisualChild(_overlay);
	}

	/// <inheritdoc/>
	protected override Visual GetVisualChild(int index) => _overlay;

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size constraint)
	{
		_overlay.Measure(AdornedElement.RenderSize);
		return AdornedElement.RenderSize;
	}

	/// <inheritdoc/>
	protected override Size ArrangeOverride(Size finalSize)
	{
		_overlay.Arrange(new Rect(finalSize));
		return finalSize;
	}
}
