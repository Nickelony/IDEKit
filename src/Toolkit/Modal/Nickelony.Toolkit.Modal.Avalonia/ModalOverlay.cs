using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.Modal.Avalonia;

public sealed partial class ModalOverlay : TemplatedControl
{
	/// <summary>Identifies the <see cref="Caption"/> styled property.</summary>
	public static readonly StyledProperty<string?> CaptionProperty = AvaloniaProperty.Register<ModalOverlay, string?>(nameof(Caption));

	/// <summary>Identifies the <see cref="Content"/> styled property.</summary>
	public static readonly StyledProperty<object?> ContentProperty = AvaloniaProperty.Register<ModalOverlay, object?>(nameof(Content));

	/// <summary>Identifies the <see cref="HasCaption"/> direct property.</summary>
	public static readonly DirectProperty<ModalOverlay, bool> HasCaptionProperty = AvaloniaProperty.RegisterDirect<ModalOverlay, bool>(
		nameof(HasCaption),
		overlay => overlay.HasCaption
	);

	private bool _hasCaption;

	static ModalOverlay()
	{
		// The overlay takes the focus as the root of its modal, and Tab skips it.
		FocusableProperty.OverrideDefaultValue<ModalOverlay>(true);
		IsTabStopProperty.OverrideDefaultValue<ModalOverlay>(false);
		KeyboardNavigation.TabNavigationProperty.OverrideDefaultValue<ModalOverlay>(KeyboardNavigationMode.Cycle);
		CaptionProperty.Changed.AddClassHandler<ModalOverlay>((overlay, _) => overlay.UpdateHasCaption());
	}

	/// <summary>Creates an overlay with no caption and no content.</summary>
	public ModalOverlay()
	{
		AddHandler(KeyDownEvent, HandlePreviewKeyDown, RoutingStrategies.Tunnel);
		AddHandler(KeyDownEvent, HandleKeyDown, RoutingStrategies.Bubble);
	}

	/// <summary>
	/// The caption that the frame shows, and the name that automation reports for the dialog;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public string? Caption
	{
		get => GetValue(CaptionProperty);
		set => SetValue(CaptionProperty, value);
	}

	/// <summary>Whether <see cref="Caption"/> holds text, so the frame shows its caption.</summary>
	public bool HasCaption => _hasCaption;

	/// <summary>
	/// The content of the modal that the overlay shows, which a data template can choose the look of;
	/// defaults to <see langword="null"/>.
	/// </summary>
	public object? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, ModalResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ModalOverlayAutomationPeer(this);

	private void UpdateHasCaption()
	{
		SetAndRaise(HasCaptionProperty, ref _hasCaption, !string.IsNullOrEmpty(Caption));
		PseudoClasses.Set(":has-caption", _hasCaption);
	}

	private bool IsAncestorOfButton(Button button) => this.IsVisualAncestorOf(button);

	private void HandlePreviewKeyDown(object? sender, KeyEventArgs e)
	{
		object? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

		if (HandleKey(e.Key, focused))
			e.Handled = true;
	}

	// The focused element has used a key it understands by the time the key bubbles up to here, so the overlay keeps the rest from the owner.
	private void HandleKeyDown(object? sender, KeyEventArgs e)
	{
		bool isChord = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != KeyModifiers.None;

		if (!LetsThrough(e.Key, isChord))
			e.Handled = true;
	}

	private sealed class ModalOverlayAutomationPeer(ModalOverlay owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Window;

		protected override string GetClassNameCore() => nameof(ModalOverlay);

		protected override string? GetNameCore() => ((ModalOverlay)Owner).Caption ?? base.GetNameCore();
	}
}
