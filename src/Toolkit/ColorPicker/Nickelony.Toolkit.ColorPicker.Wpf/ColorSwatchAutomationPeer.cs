using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>Exposes one swatch of a grid as a list item that a client selects and invokes.</summary>
/// <remarks>
/// Selecting the item chooses the swatch, and invoking it commits the swatch,
/// as a click and a double click do. The item is the model of the swatch, so it stays valid while the template
/// of the grid changes.
/// </remarks>
internal sealed class ColorSwatchAutomationPeer : AutomationPeer, ISelectionItemProvider, IInvokeProvider
{
	private readonly ColorSwatchGrid _grid;
	private readonly ColorSwatchModel _model;
	private readonly ColorSwatchGridAutomationPeer _list;

	private bool _wasSelected;
	private bool _wasCurrent;

	internal ColorSwatchAutomationPeer(ColorSwatchGrid grid, ColorSwatchModel model, ColorSwatchGridAutomationPeer list)
	{
		_grid = grid;
		_model = model;
		_list = list;

		_wasSelected = model.IsSelected;
		_wasCurrent = model.IsCurrent;
	}

	/// <inheritdoc/>
	bool ISelectionItemProvider.IsSelected => _model.IsSelected;

	/// <inheritdoc/>
	IRawElementProviderSimple? ISelectionItemProvider.SelectionContainer => ProviderFromPeer(_list);

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface)
	{
		return patternInterface switch
		{
			PatternInterface.SelectionItem => this,
			PatternInterface.Invoke => this,
			_ => null,
		};
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.Select()
	{
		ThrowIfDisabled();
		_grid.ChooseAt(_model.Index);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.AddToSelection()
	{
		ThrowIfDisabled();

		if (!_model.IsSelected)
			_grid.ChooseAt(_model.Index);
	}

	/// <inheritdoc/>
	void ISelectionItemProvider.RemoveFromSelection()
	{
		// A color picker always shows one color, so a swatch is left by choosing another one.
	}

	/// <inheritdoc/>
	void IInvokeProvider.Invoke()
	{
		ThrowIfDisabled();
		_grid.CommitAt(_model.Index);
	}

	/// <summary>Raises the changes of selection and focus that the grid made since the last call.</summary>
	internal void NotifyStatesChanged()
	{
		if (_wasSelected != _model.IsSelected)
		{
			RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, _wasSelected, _model.IsSelected);
			_wasSelected = _model.IsSelected;
		}

		if (_wasCurrent == _model.IsCurrent)
			return;

		_wasCurrent = _model.IsCurrent;

		if (_model.IsCurrent)
			RaiseAutomationEvent(AutomationEvents.AutomationFocusChanged);
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSwatchModel);

	/// <inheritdoc/>
	protected override string GetNameCore() => _model.Name ?? _grid.Labels.EmptySwatchName;

	/// <inheritdoc/>
	protected override string GetAutomationIdCore() => _model.Index.ToString(CultureInfo.InvariantCulture);

	/// <inheritdoc/>
	protected override bool HasKeyboardFocusCore() => _model.IsCurrent;

	/// <inheritdoc/>
	protected override bool IsKeyboardFocusableCore() => _grid.IsEnabled;

	/// <inheritdoc/>
	protected override bool IsEnabledCore() => _grid.IsEnabled;

	/// <inheritdoc/>
	protected override bool IsOffscreenCore() => GetContainer() is null;

	/// <inheritdoc/>
	protected override bool IsContentElementCore() => true;

	/// <inheritdoc/>
	protected override bool IsControlElementCore() => true;

	/// <inheritdoc/>
	protected override bool IsPasswordCore() => false;

	/// <inheritdoc/>
	protected override bool IsRequiredForFormCore() => false;

	/// <inheritdoc/>
	protected override void SetFocusCore() => _grid.FocusAt(_model.Index);

	/// <inheritdoc/>
	protected override AutomationOrientation GetOrientationCore() => AutomationOrientation.None;

	/// <inheritdoc/>
	protected override string GetAcceleratorKeyCore() => string.Empty;

	/// <inheritdoc/>
	protected override string GetAccessKeyCore() => string.Empty;

	/// <inheritdoc/>
	protected override string GetHelpTextCore() => string.Empty;

	/// <inheritdoc/>
	protected override string GetItemStatusCore() => string.Empty;

	/// <inheritdoc/>
	protected override string GetItemTypeCore() => string.Empty;

	/// <inheritdoc/>
	protected override AutomationPeer? GetLabeledByCore() => null;

	/// <inheritdoc/>
	protected override List<AutomationPeer>? GetChildrenCore() => null;

	/// <inheritdoc/>
	protected override Point GetClickablePointCore()
	{
		Rect bounds = GetBoundingRectangleCore();
		return bounds.IsEmpty ? new Point(double.NaN, double.NaN) : new Point(bounds.Left + (bounds.Width / 2.0), bounds.Top + (bounds.Height / 2.0));
	}

	/// <inheritdoc/>
	protected override Rect GetBoundingRectangleCore()
	{
		if (GetContainer() is not { IsVisible: true } container || PresentationSource.FromVisual(container) is null)
			return Rect.Empty;

		Point origin = container.PointToScreen(new Point(0.0, 0.0));
		Point corner = container.PointToScreen(new Point(container.ActualWidth, container.ActualHeight));

		return new Rect(origin, corner);
	}

	private void ThrowIfDisabled()
	{
		if (!_grid.IsEnabled)
			throw new ElementNotEnabledException();
	}

	private FrameworkElement? GetContainer() => _grid.ItemsPart?.ItemContainerGenerator.ContainerFromIndex(_model.Index) as FrameworkElement;
}
