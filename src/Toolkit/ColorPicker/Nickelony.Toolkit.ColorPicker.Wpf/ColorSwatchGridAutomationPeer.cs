using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>
/// Exposes a swatch grid as a list whose items are its swatches, each named by its hex color or as empty, so a screen
/// reader reads the swatch the arrow keys move to and a client chooses or commits one.
/// </summary>
/// <remarks>
/// The grid draws its swatches in a template that a host replaces, so the items are peers
/// of the models of the grid and not of the elements that draw them. The list takes the name that the host sets
/// with <c>AutomationProperties.Name</c>.
/// </remarks>
internal sealed class ColorSwatchGridAutomationPeer : FrameworkElementAutomationPeer, ISelectionProvider
{
	private readonly ColorSwatchGrid _grid;
	private readonly Dictionary<ColorSwatchModel, ColorSwatchAutomationPeer> _items = [];

	internal ColorSwatchGridAutomationPeer(ColorSwatchGrid owner)
		: base(owner)
	{
		_grid = owner;

		owner.ModelsChanged += HandleModelsChanged;
		owner.StatesChanged += HandleStatesChanged;
	}

	/// <inheritdoc/>
	bool ISelectionProvider.CanSelectMultiple => false;

	/// <inheritdoc/>
	bool ISelectionProvider.IsSelectionRequired => false;

	/// <inheritdoc/>
	public override object? GetPattern(PatternInterface patternInterface) =>
		patternInterface == PatternInterface.Selection ? this : base.GetPattern(patternInterface);

	/// <inheritdoc/>
	IRawElementProviderSimple[] ISelectionProvider.GetSelection()
	{
		return
		[
			.. _grid
				.Models.Where(model => model.IsSelected)
				.Select(model => ProviderFromPeer(GetItem(model)))
				.OfType<IRawElementProviderSimple>(),
		];
	}

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.List;

	/// <inheritdoc/>
	protected override string GetClassNameCore() => nameof(ColorSwatchGrid);

	/// <inheritdoc/>
	protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : ColorSwatchGrid.AutomationName;

	/// <inheritdoc/>
	protected override List<AutomationPeer> GetChildrenCore() => [.. _grid.Models.Select(GetItem)];

	internal ColorSwatchAutomationPeer GetItem(ColorSwatchModel model)
	{
		if (!_items.TryGetValue(model, out ColorSwatchAutomationPeer? peer))
		{
			peer = new ColorSwatchAutomationPeer(_grid, model, this);
			_items.Add(model, peer);
		}

		return peer;
	}

	private void HandleModelsChanged(object? sender, EventArgs e)
	{
		_items.Clear();
		ResetChildrenCache();
	}

	private void HandleStatesChanged(object? sender, EventArgs e)
	{
		foreach (ColorSwatchAutomationPeer item in _items.Values)
			item.NotifyStatesChanged();
	}
}
