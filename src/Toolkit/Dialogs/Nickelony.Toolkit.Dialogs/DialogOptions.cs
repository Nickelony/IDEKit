using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Dialogs;

/// <summary>Carries how one dialog shows: in a window or as an overlay, and whether its window can be resized.</summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression. Each option
/// validates itself when assigned, so a bad value fails at the object initializer.
/// </para>
/// <para>
/// The record holds what the dialog of a view model decides for itself. The settings of the window that belong to the host
/// of every dialog, such as the startup location, are the modal options of the service.
/// </para>
/// </remarks>
public sealed record DialogOptions
{
	private ModalPresentationMode _presentation = ModalPresentationMode.Automatic;
	private double _minWidth;
	private double _minHeight;

	/// <summary>The options with the default of every option.</summary>
	public static DialogOptions Default { get; } = new();

	/// <summary>
	/// Where the dialog shows: in a window of its own, or in the overlay layer of its owner;
	/// defaults to <see cref="ModalPresentationMode.Automatic"/>.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined mode.</exception>
	public ModalPresentationMode Presentation
	{
		get => _presentation;
		init =>
			_presentation = Enum.IsDefined(value)
				? value
				: throw new ArgumentOutOfRangeException(nameof(Presentation), value, "The value is not a defined member of its enum.");
	}

	/// <summary>
	/// Whether the user can resize the window, which applies to the window presentation only;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool CanResize { get; init; }

	/// <summary>
	/// The smallest width of the window in device-independent units, which applies to the window presentation only;
	/// defaults to <c>0.0</c>, which sets no minimum.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not a finite number.</exception>
	public double MinWidth
	{
		get => _minWidth;
		init => _minWidth = ValidateSize(value, nameof(MinWidth));
	}

	/// <summary>
	/// The smallest height of the window in device-independent units, which applies to the window presentation only;
	/// defaults to <c>0.0</c>, which sets no minimum.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not a finite number.</exception>
	public double MinHeight
	{
		get => _minHeight;
		init => _minHeight = ValidateSize(value, nameof(MinHeight));
	}

	/// <summary>
	/// The native window, such as a WinForms form, that owns the window of this dialog when no WPF window owns it; defaults to
	/// <see langword="null"/>, which names none, and then the native owner of the modal options of the service applies.
	/// </summary>
	/// <remarks>
	/// The owner applies to WPF and to the window presentation only: a WPF owner wins over it, and a dialog that a native
	/// window owns shows in a window because an overlay lives in a WPF window. Avalonia has no native owner of this kind and
	/// ignores it. A <see cref="NativeWindow"/> is an owner whatever its handle: a handle of 0 or of a closed window skips the
	/// search of the application's windows and opens the dialog unowned, so a host passes <see langword="null"/> for none.
	/// </remarks>
	public NativeWindow? NativeOwner { get; init; }

	private static double ValidateSize(double value, string name)
	{
		if (!double.IsFinite(value) || value < 0.0)
			throw new ArgumentOutOfRangeException(name, value, "The value must be a finite number that is not negative.");

		return value;
	}
}
