using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows.Controls;
using Nickelony.Toolkit.Theming.Wpf;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// A lookless button that shows a color as a swatch and opens a <see cref="ColorPicker"/> in a popup
/// when it is clicked.
/// </summary>
/// <remarks>
/// <para>
/// The default template names one part, <c>PART_Swatch</c> (a border), whose background the control
/// paints with <see cref="Color"/>; a template that lacks it logs one warning for the type. The look of the frame
/// is the standard properties of the button and the keys of <see cref="ColorPickerResourceKeys"/>.
/// </para>
/// <para>
/// A commit of the picker in the popup sets <see cref="Color"/>, and a cancel leaves it as it was. The popup opens
/// below the button, and <see cref="Picker"/> is the picker that it shows, which a host configures with its palettes
/// and its intensity.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The popup lives as long as the button and the picker that the button owns, and a control is never disposed."
)]
public sealed partial class ColorPickerButton
{
	internal const string SwatchPartName = "PART_Swatch";

	// The click that dismisses the popup of a button reaches the button too, and it would open the popup again at once.
	private const long ReopenGuardMilliseconds = 250;

	private CheckerboardSource? _checkerboard;
	private long? _closedAt;

	/// <summary>The picker that the popup shows.</summary>
	public ColorPicker Picker { get; } = new();

	/// <summary>Whether the popup is open.</summary>
	public bool IsPickerOpen => PickerPopup?.IsOpen == true;

	/// <summary>
	/// The color as hex text in the format of the hex field of the picker, which a screen reader reads as the value
	/// of the button.
	/// </summary>
	internal string AutomationValueText => Color.ToHex(includeAlpha: Picker.IsAlphaEnabled);

	/// <summary>Raised after <see cref="Color"/> changed, which the automation peer announces.</summary>
	internal event EventHandler? ColorChanged;

	/// <summary>Raised after the popup opened or closed, which the automation peer announces.</summary>
	internal event EventHandler? PickerOpenChanged;

	/// <summary>The swatch, or <see langword="null"/> while the template lacks it.</summary>
	internal Border? SwatchPart { get; private set; }

	/// <summary>The popup, or <see langword="null"/> until the picker opened once.</summary>
	internal ColorPickerPopup? PickerPopup { get; private set; }

	/// <summary>Opens the popup below the button.</summary>
	/// <remarks>
	/// The call does nothing while the popup is open, and while the click that closed it is still being delivered.
	/// </remarks>
	public void OpenPicker()
	{
		if (IsPickerOpen || (_closedAt is { } closedAt && Environment.TickCount64 - closedAt < ReopenGuardMilliseconds))
			return;

		if (PickerPopup is null)
		{
			PickerPopup = new ColorPickerPopup(this, Picker);
			PickerPopup.Closed += HandlePopupClosed;
		}

		Picker.Color = Color;
		PickerPopup.Open();

		PickerOpenChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Commits the live color and closes the popup, the way a click outside it does; does nothing while the popup
	/// is closed.
	/// </summary>
	internal void ClosePicker() => PickerPopup?.Close();

	private void InitializeButton()
	{
		Picker.ColorCommitted += HandlePickerCommitted;
		Picker.ColorCanceled += HandlePickerCanceled;
	}

	private void AttachParts(Border? swatch)
	{
		SwatchPart = swatch;

		if (swatch is null)
			MissingTemplateReporter.ReportMissingPart(this, SwatchPartName);

		UpdateSwatch();
	}

	private void HandleColorChanged()
	{
		Picker.Color = Color;
		UpdateSwatch();

		ColorChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandlePickerCommitted(object? sender, EventArgs e)
	{
		Color = Picker.Color;
		MarkClosed();
	}

	private void HandlePickerCanceled(object? sender, EventArgs e) => MarkClosed();

	private void HandlePopupClosed(object? sender, EventArgs e)
	{
		MarkClosed();
		PickerOpenChanged?.Invoke(this, EventArgs.Empty);
	}

	// The popup ends with the commit or the cancel, but the event of its close can come later, so each of them marks the moment.
	private void MarkClosed() => _closedAt = Environment.TickCount64;

	private void UpdateSwatch()
	{
		if (SwatchPart is not null)
			SwatchPart.Background = GetOrCreateCheckerboard().Paint(Color);
	}

	private CheckerboardSource GetOrCreateCheckerboard()
	{
		if (_checkerboard is null)
		{
			_checkerboard = new CheckerboardSource(this);
			_checkerboard.Changed += (_, _) => UpdateSwatch();
		}

		return _checkerboard;
	}
}
