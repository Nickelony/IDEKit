using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

/// <summary>Exposes one swatch of a grid as a list item that a client selects and invokes.</summary>
/// <remarks>
/// Selecting the item chooses the swatch, and invoking it commits the swatch,
/// as a click and a double click do. The item is the model of the swatch, so it stays valid while the template
/// of the grid changes. Avalonia has no event for the focus of an item that no element draws, so a client reads
/// the swatch of the keyboard from <c>HasKeyboardFocus</c>. The grid is the owner of the peer, because only a control
/// peer converts its bounds to the screen coordinates that a client reads.
/// </remarks>
internal sealed class ColorSwatchAutomationPeer : ControlAutomationPeer, ISelectionItemProvider, IInvokeProvider
{
	private readonly ColorSwatchGrid _grid;
	private readonly ColorSwatchModel _model;
	private readonly ColorSwatchGridAutomationPeer _list;

	private bool _wasSelected;

	internal ColorSwatchAutomationPeer(ColorSwatchGrid grid, ColorSwatchModel model, ColorSwatchGridAutomationPeer list)
		: base(grid)
	{
		_grid = grid;
		_model = model;
		_list = list;

		_wasSelected = model.IsSelected;
	}

	/// <inheritdoc/>
	bool ISelectionItemProvider.IsSelected => _model.IsSelected;

	/// <inheritdoc/>
	ISelectionProvider? ISelectionItemProvider.SelectionContainer => _list;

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

	/// <summary>Raises the change of selection that the grid made since the last call.</summary>
	internal void NotifyStatesChanged()
	{
		if (_wasSelected != _model.IsSelected)
		{
			RaisePropertyChangedEvent(SelectionItemPatternIdentifiers.IsSelectedProperty, _wasSelected, _model.IsSelected);
			_wasSelected = _model.IsSelected;
		}
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSwatchModel);

	/// <inheritdoc/>
	protected override string? GetNameCore() => _model.Name ?? _grid.Labels.EmptySwatchName;

	/// <inheritdoc/>
	protected override string? GetAutomationIdCore() => _model.Index.ToString(CultureInfo.InvariantCulture);

	/// <inheritdoc/>
	protected override bool HasKeyboardFocusCore() => _model.IsCurrent;

	/// <inheritdoc/>
	protected override bool IsKeyboardFocusableCore() => _grid.IsEffectivelyEnabled;

	/// <inheritdoc/>
	protected override bool IsEnabledCore() => _grid.IsEffectivelyEnabled;

	/// <inheritdoc/>
	protected override bool IsContentElementCore() => true;

	/// <inheritdoc/>
	protected override bool IsControlElementCore() => true;

	/// <inheritdoc/>
	protected override void SetFocusCore() => _grid.FocusAt(_model.Index);

	/// <inheritdoc/>
	protected override IReadOnlyList<AutomationPeer> GetOrCreateChildrenCore() => [];

	/// <inheritdoc/>
	protected override AutomationPeer? GetParentCore() => _list;

	/// <inheritdoc/>
	protected override Rect GetBoundingRectangleCore()
	{
		if (GetContainer() is not { IsVisible: true } container || TopLevel.GetTopLevel(container) is not { } root)
			return default;

		Point? origin = container.TranslatePoint(new Point(0.0, 0.0), root);

		return origin is { } point ? new Rect(point, container.Bounds.Size) : default;
	}

	/// <inheritdoc/>
	protected override bool IsOffscreenCore() => GetContainer() is not { IsVisible: true };

	/// <inheritdoc/>
	protected override string? GetAcceleratorKeyCore() => null;

	/// <inheritdoc/>
	protected override string? GetAccessKeyCore() => null;

	/// <inheritdoc/>
	protected override AutomationLandmarkType? GetLandmarkTypeCore() => null;

	/// <inheritdoc/>
	protected override AutomationPeer? GetLabeledByCore() => null;

	/// <inheritdoc/>
	protected override bool ShowContextMenuCore() => false;

	/// <inheritdoc/>
	protected override void BringIntoViewCore() => GetContainer()?.BringIntoView();

	/// <inheritdoc/>
	protected override bool TrySetParent(AutomationPeer? parent) => true;

	private void ThrowIfDisabled()
	{
		if (!_grid.IsEffectivelyEnabled)
			throw new InvalidOperationException("The swatch grid is disabled.");
	}

	private Control? GetContainer() => _grid.ItemsPart?.ContainerFromIndex(_model.Index);
}
