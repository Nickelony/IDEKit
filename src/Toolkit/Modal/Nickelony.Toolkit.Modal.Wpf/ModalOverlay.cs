using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.Modal.Wpf;

public sealed partial class ModalOverlay : Control
{
	/// <summary>Identifies the <see cref="Caption"/> dependency property.</summary>
	public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
		name: nameof(Caption),
		propertyType: typeof(string),
		ownerType: typeof(ModalOverlay),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((ModalOverlay)sender).UpdateHasCaption())
	);

	private static readonly DependencyPropertyKey s_hasCaptionKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasCaption),
		propertyType: typeof(bool),
		ownerType: typeof(ModalOverlay),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="HasCaption"/> dependency property.</summary>
	public static readonly DependencyProperty HasCaptionProperty = s_hasCaptionKey.DependencyProperty;

	/// <summary>Identifies the <see cref="Content"/> dependency property.</summary>
	public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
		name: nameof(Content),
		propertyType: typeof(object),
		ownerType: typeof(ModalOverlay),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(ModalOverlay));

	static ModalOverlay()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ModalOverlay), new FrameworkPropertyMetadata(typeof(ModalOverlay)));

		// The overlay takes the focus as the root of its modal, and Tab skips it.
		FocusableProperty.OverrideMetadata(typeof(ModalOverlay), new FrameworkPropertyMetadata(true));
		IsTabStopProperty.OverrideMetadata(typeof(ModalOverlay), new FrameworkPropertyMetadata(false));

		KeyboardNavigation.TabNavigationProperty.OverrideMetadata(
			typeof(ModalOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);

		KeyboardNavigation.ControlTabNavigationProperty.OverrideMetadata(
			typeof(ModalOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);

		KeyboardNavigation.DirectionalNavigationProperty.OverrideMetadata(
			typeof(ModalOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);
	}

	/// <summary>Creates an overlay with no caption and no content.</summary>
	public ModalOverlay()
	{
		PreviewKeyDown += HandlePreviewKeyDown;
		KeyDown += HandleKeyDown;
	}

	/// <summary>
	/// The caption that the frame shows, and the name that automation reports for the dialog;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public string? Caption
	{
		get => (string?)GetValue(CaptionProperty);
		set => SetValue(CaptionProperty, value);
	}

	/// <summary>Whether <see cref="Caption"/> holds text, so the frame shows its caption.</summary>
	public bool HasCaption => (bool)GetValue(HasCaptionProperty);

	/// <summary>
	/// The content of the modal that the overlay shows, which a data template can choose the look of;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public object? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <summary>The radius of the corners of the frame, which the default template gives its border; defaults to <c>0</c>.</summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ModalOverlayAutomationPeer(this);

	private void UpdateHasCaption() => SetValue(s_hasCaptionKey, !string.IsNullOrEmpty(Caption));

	private bool IsAncestorOfButton(Button button) => IsAncestorOf(button);

	private void HandlePreviewKeyDown(object sender, KeyEventArgs e)
	{
		if (HandleKey(e.Key, Keyboard.FocusedElement))
			e.Handled = true;
	}

	// The focused element has used a key it understands by the time the key bubbles up to here, so the overlay keeps the rest from the owner.
	private void HandleKeyDown(object sender, KeyEventArgs e)
	{
		Key key = e.Key == Key.System ? e.SystemKey : e.Key;
		bool isChord = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != ModifierKeys.None;

		if (!LetsThrough(key, isChord))
			e.Handled = true;
	}

	private sealed class ModalOverlayAutomationPeer(ModalOverlay owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Window;

		protected override string GetClassNameCore() => nameof(ModalOverlay);

		protected override bool IsDialogCore() => true;

		protected override string GetNameCore() => ((ModalOverlay)Owner).Caption ?? base.GetNameCore();
	}
}
