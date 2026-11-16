using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

public sealed partial class MessageBoxOverlay : TemplatedControl
{
	/// <summary>Identifies the <see cref="Caption"/> styled property.</summary>
	public static readonly StyledProperty<string?> CaptionProperty = AvaloniaProperty.Register<MessageBoxOverlay, string?>(nameof(Caption));

	/// <summary>Identifies the <see cref="Content"/> styled property.</summary>
	public static readonly StyledProperty<MessageBoxContent?> ContentProperty = AvaloniaProperty.Register<MessageBoxOverlay, MessageBoxContent?>(
		nameof(Content)
	);

	/// <summary>Identifies the <see cref="HasCaption"/> direct property.</summary>
	public static readonly DirectProperty<MessageBoxOverlay, bool> HasCaptionProperty = AvaloniaProperty.RegisterDirect<MessageBoxOverlay, bool>(
		nameof(HasCaption),
		overlay => overlay.HasCaption
	);

	private bool _hasCaption;

	static MessageBoxOverlay()
	{
		KeyboardNavigation.TabNavigationProperty.OverrideDefaultValue<MessageBoxOverlay>(KeyboardNavigationMode.Cycle);
		CaptionProperty.Changed.AddClassHandler<MessageBoxOverlay>((overlay, _) => overlay.UpdateHasCaption());
	}

	/// <summary>Creates an overlay with no caption and no content.</summary>
	public MessageBoxOverlay()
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

	/// <summary>The content of the box that the overlay shows; defaults to <see langword="null"/>.</summary>
	public MessageBoxContent? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	private void UpdateHasCaption()
	{
		SetAndRaise(HasCaptionProperty, ref _hasCaption, !string.IsNullOrEmpty(Caption));
		PseudoClasses.Set(":has-caption", _hasCaption);
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, MessageBoxResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MessageBoxOverlayAutomationPeer(this);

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

	private sealed class MessageBoxOverlayAutomationPeer(MessageBoxOverlay owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Window;

		protected override string GetClassNameCore() => nameof(MessageBoxOverlay);

		protected override string? GetNameCore() => ((MessageBoxOverlay)Owner).Caption ?? base.GetNameCore();
	}
}
