#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Owner = Avalonia.Controls.Control;
using Pen = Avalonia.Media.IPen;
using ResourceKey = string;
#else
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using Owner = System.Windows.FrameworkElement;
using Pen = System.Windows.Media.Pen;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Themes;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Themes;

#endif // AVALONIAEDIT

/// <summary>A pen for a drawn surface, built from the brush and the thickness that theme keys resolve to.</summary>
/// <remarks>
/// A pen is two keys, because a brush resource carries no thickness. The surface reads <see cref="Value"/> in its draw call and invalidates its layer
/// when <see cref="Changed"/> is raised, so no draw call looks a resource up. A pen whose thickness is no key keeps the thickness and the dash
/// pattern that its geometry is sized for.
/// </remarks>
internal sealed class ThemePenSource
{
	private readonly ThemeResourceSource<Brush> _brush;
	private readonly ThemeResourceSource<double>? _thickness;
	private readonly double _fixedThickness;
	private readonly double[]? _dashPattern;

	/// <summary>Creates a pen whose thickness the surface fixes.</summary>
	/// <param name="owner">The element of the tree whose resources resolve the key.</param>
	/// <param name="brushKey">The key of the brush.</param>
	/// <param name="fallbackBrush">The brush while no resource answers the key.</param>
	/// <param name="thickness">The thickness of the pen.</param>
	/// <param name="dashPattern">The dash pattern as multiples of the thickness, or <see langword="null"/> for a solid line.</param>
	internal ThemePenSource(Owner owner, ResourceKey brushKey, Brush fallbackBrush, double thickness, double[]? dashPattern = null)
	{
		_brush = new ThemeResourceSource<Brush>(owner, brushKey, fallbackBrush);
		_fixedThickness = thickness;
		_dashPattern = dashPattern;

		Value = Build();
		Subscribe();
	}

	/// <summary>Creates a pen whose thickness is a key.</summary>
	/// <param name="owner">The element of the tree whose resources resolve the keys.</param>
	/// <param name="brushKey">The key of the brush.</param>
	/// <param name="fallbackBrush">The brush while no resource answers the key.</param>
	/// <param name="thicknessKey">The key of the thickness, a <see cref="double"/>.</param>
	/// <param name="fallbackThickness">The thickness while no resource answers the key.</param>
	internal ThemePenSource(Owner owner, ResourceKey brushKey, Brush fallbackBrush, ResourceKey thicknessKey, double fallbackThickness)
	{
		_brush = new ThemeResourceSource<Brush>(owner, brushKey, fallbackBrush);
		_thickness = new ThemeResourceSource<double>(owner, thicknessKey, fallbackThickness);

		Value = Build();
		Subscribe();
	}

	/// <summary>Raised after <see cref="Value"/> changed, which a switch of the theme variant or an override causes.</summary>
	internal event EventHandler? Changed;

	/// <summary>The pen for the brush and the thickness that the keys resolve to now.</summary>
	internal Pen Value { get; private set; }

	private void Subscribe()
	{
		_brush.Changed += (_, _) => Rebuild();

		if (_thickness is not null)
			_thickness.Changed += (_, _) => Rebuild();
	}

	private void Rebuild()
	{
		Value = Build();
		Changed?.Invoke(this, EventArgs.Empty);
	}

	private Pen Build()
	{
		// A thickness that a host overrides with a negative number draws as no stroke instead of failing the draw.
		double thickness = Math.Max(0.0, _thickness?.Value ?? _fixedThickness);

#if AVALONIAEDIT
		return _dashPattern is null
			? BrushAndPenFactory.CreatePen(_brush.Value, thickness)
			: BrushAndPenFactory.CreateDashedPen(_brush.Value, thickness, _dashPattern);
#else
		var pen = new Pen(_brush.Value, thickness);

		if (_dashPattern is not null)
		{
			pen.DashStyle = new DashStyle(_dashPattern, 0.0);
			pen.StartLineCap = PenLineCap.Round;
			pen.EndLineCap = PenLineCap.Round;
		}

		// A brush that a host animates or binds cannot freeze, and the pen then stays as it is.
		if (pen.CanFreeze)
			pen.Freeze();

		return pen;
#endif // AVALONIAEDIT
	}
}
