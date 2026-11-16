using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.MessageBox.Wpf;

public sealed partial class MessageBoxOverlay : Control
{
	/// <summary>Identifies the <see cref="Caption"/> dependency property.</summary>
	public static readonly DependencyProperty CaptionProperty = DependencyProperty.Register(
		name: nameof(Caption),
		propertyType: typeof(string),
		ownerType: typeof(MessageBoxOverlay),
		typeMetadata: new FrameworkPropertyMetadata(null, (sender, _) => ((MessageBoxOverlay)sender).UpdateHasCaption())
	);

	private static readonly DependencyPropertyKey s_hasCaptionKey = DependencyProperty.RegisterReadOnly(
		name: nameof(HasCaption),
		propertyType: typeof(bool),
		ownerType: typeof(MessageBoxOverlay),
		typeMetadata: new FrameworkPropertyMetadata(false)
	);

	/// <summary>Identifies the <see cref="HasCaption"/> dependency property.</summary>
	public static readonly DependencyProperty HasCaptionProperty = s_hasCaptionKey.DependencyProperty;

	/// <summary>Identifies the <see cref="Content"/> dependency property.</summary>
	public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
		name: nameof(Content),
		propertyType: typeof(MessageBoxContent),
		ownerType: typeof(MessageBoxOverlay),
		typeMetadata: new FrameworkPropertyMetadata(null)
	);

	static MessageBoxOverlay()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(MessageBoxOverlay), new FrameworkPropertyMetadata(typeof(MessageBoxOverlay)));

		KeyboardNavigation.TabNavigationProperty.OverrideMetadata(
			typeof(MessageBoxOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);

		KeyboardNavigation.ControlTabNavigationProperty.OverrideMetadata(
			typeof(MessageBoxOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);

		KeyboardNavigation.DirectionalNavigationProperty.OverrideMetadata(
			typeof(MessageBoxOverlay),
			new FrameworkPropertyMetadata(KeyboardNavigationMode.Cycle)
		);
	}

	private void UpdateHasCaption() => SetValue(s_hasCaptionKey, !string.IsNullOrEmpty(Caption));

	/// <summary>Creates an overlay with no caption and no content.</summary>
	public MessageBoxOverlay()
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

	/// <summary>The content of the box that the overlay shows; defaults to <see langword="null"/>.</summary>
	public MessageBoxContent? Content
	{
		get => (MessageBoxContent?)GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new MessageBoxOverlayAutomationPeer(this);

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

	private sealed class MessageBoxOverlayAutomationPeer(MessageBoxOverlay owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Window;

		protected override string GetClassNameCore() => nameof(MessageBoxOverlay);

		protected override string GetLocalizedControlTypeCore() => "dialog";

		protected override string GetNameCore() => ((MessageBoxOverlay)Owner).Caption ?? base.GetNameCore();
	}
}
