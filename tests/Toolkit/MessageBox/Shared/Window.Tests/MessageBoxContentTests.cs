#if AVALONIA
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
using IconSource = Avalonia.Media.IImage;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Nickelony.Testing;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
using IconSource = System.Windows.Media.ImageSource;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless content of a box: the default template finds every part, the theme gives the Light
/// and Dark values, a key set by the host wins without touching the template, the icon kind selects its glyph,
/// and the buttons answer by one path.
/// </summary>
[STATestClass]
public sealed class MessageBoxContentTests
{
	private enum SaveKind
	{
		None = 0,
		Save = 1,
		Discard = 2,
	}

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		var content = new MessageBoxContent();

		using IDisposable scope = TestHost.Realize(content);

		Assert.IsNotNull(content.IconHostPart);
		Assert.IsNotNull(content.IconGlyphPart);
		Assert.IsNotNull(content.IconPicturePart);
		Assert.IsNotNull(content.MessagePart);
		Assert.IsNotNull(content.InputPart);
		Assert.IsNotNull(content.InputMessagePart);
		Assert.IsNotNull(content.ButtonsPart);
	}

	[TestMethod]
	public void TheText_OfTheMessageAndTheButtons_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		var content = new MessageBoxContent { Icon = MessageBoxIcon.Question, Message = "Text" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("Yes", MessageBoxOutcome.Yes), new("No", MessageBoxOutcome.No) },
			_ => { }
		);

		using IDisposable scope = TestHost.Realize(content);

		TextBlockStyleTestHelpers.LayOut(content);

		Assert.IsTrue(TestHost.FindVisualDescendants<TextBlock>(content).Any(static block => block.Text == "Text"), "The message draws as text.");
		Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(content), "The text takes the foreground of the content.");
	}

#if AVALONIA
	[TestMethod]
	public void AMessageTextBlockThatANewMessageReplaces_IsReleasedWithItsForegroundSubscription()
	{
		var content = new MessageBoxContent { Message = "First" };

		using IDisposable scope = TestHost.Realize(content);

		WeakReference replaced = ReplaceTheMessage(content);

		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);

		for (int pass = 0; pass < 3; pass++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		Assert.IsFalse(replaced.IsAlive, "The content still holds the text block of the replaced message.");
		Assert.AreEqual("Second", Assert.IsInstanceOfType<TextBlock>(content.MessagePart!.Content).Text);
	}

	// The call stays out of line, so no local of the test keeps the replaced text block alive.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference ReplaceTheMessage(MessageBoxContent content)
	{
		var replaced = new WeakReference(content.MessagePart!.Content);

		content.Message = "Second";

		return replaced;
	}
#endif // AVALONIA

#if !AVALONIA
	[TestMethod]
	public void AButtonLabel_KeepsItsAccessKey_AndDrawsNoUnderscore()
	{
		var content = new MessageBoxContent { Message = "Text" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("_Yes", MessageBoxOutcome.Yes), new("N_o", MessageBoxOutcome.No) },
			_ => { }
		);

		using IDisposable scope = TestHost.Realize(content);

		TextBlockStyleTestHelpers.LayOut(content);

		Assert.AreSequenceEqual(["_Yes", "N_o"], TestHost.FindVisualDescendants<AccessText>(content).Select(static access => access.Text));

		// An access text parses the underscore itself, which a plain text block never does.
		Assert.IsEmpty(
			TestHost
				.FindVisualDescendants<TextBlock>(content)
				.Where(static block => block.Text.Contains('_') && VisualTreeHelper.GetParent(block) is not AccessText),

			"A label with an access key is drawn as plain text."
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public void AnAccessKey_PressedInAShownBox_ChoosesItsButton()
	{
		MessageBoxOutcome? answered = null;
		var content = new MessageBoxContent { Message = "Text" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("_Yes", MessageBoxOutcome.Yes), new("N_o", MessageBoxOutcome.No) },
			outcome => answered = outcome
		);

		// An access text registers its key only while a window shows it.
		using HostWindow window = TestHost.ShowInHostWindow(content);

		PresentationSource source = PresentationSource.FromVisual(window) ?? throw new InvalidOperationException("The host window has no presentation source.");

		Assert.IsTrue(AccessKeyManager.IsKeyRegistered(source, "Y"));
		Assert.IsTrue(AccessKeyManager.IsKeyRegistered(source, "O"));

		_ = AccessKeyManager.ProcessKey(source, "o", isMultiple: false);

		Assert.AreEqual(MessageBoxOutcome.No, answered);
	}

	[TestMethod]
	public void AnAccessKey_PressedOverAMessageOnlySource_ChoosesItsButton()
	{
		MessageBoxOutcome? answered = null;
		var content = new MessageBoxContent { Message = "Text" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("_Yes", MessageBoxOutcome.Yes), new("N_o", MessageBoxOutcome.No) },
			outcome => answered = outcome
		);

		using IDisposable scope = TestHost.Realize(content);

		// A message-only window gives the content the presentation source that registers its access keys, and it shows nothing, so no desktop
		// is needed.
		using var source = new HwndSource(
			new HwndSourceParameters("MessageBoxAccessKeyTest") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0 }
		)
		{
			RootVisual = content,
		};

		content.Measure(new Size(300.0, 200.0));
		content.Arrange(new Rect(0.0, 0.0, 300.0, 200.0));
		content.UpdateLayout();

		Assert.IsTrue(AccessKeyManager.IsKeyRegistered(source, "Y"));
		Assert.IsTrue(AccessKeyManager.IsKeyRegistered(source, "O"));

		_ = AccessKeyManager.ProcessKey(source, "o", isMultiple: false);

		Assert.AreEqual(MessageBoxOutcome.No, answered);
	}
#endif // !AVALONIA

	[TestMethod]
	public void ABox_AppliesItsTemplateOnce_AndAPropertyChangeUpdatesTheSameParts()
	{
		var content = new MessageBoxContent { Icon = MessageBoxIcon.Question, Message = "Text" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("Yes", MessageBoxOutcome.Yes), new("No", MessageBoxOutcome.No) },
			_ => { }
		);

		int applications = 0;

#if AVALONIA
		content.TemplateApplied += (_, _) => applications++;
#endif // AVALONIA

		using IDisposable scope = TestHost.Realize(content);

		object?[] parts = [content.IconHostPart, content.IconGlyphPart, content.IconPicturePart, content.MessagePart, content.ButtonsPart];

		content.Icon = MessageBoxIcon.Error;
		content.Message = "Other text";
		content.MinButtonWidth = 120;
		content.ButtonSpacing = 3;
		content.IconImage = MessageBoxWindowTestHelpers.CreateImage();

		Assert.AreSequenceEqual(
			parts,
			[content.IconHostPart, content.IconGlyphPart, content.IconPicturePart, content.MessagePart, content.ButtonsPart]
		);

#if AVALONIA
		Assert.AreEqual(1, applications, "A rebind sets properties and never applies the template again.");
#else
		Assert.IsFalse(content.ApplyTemplate(), "The template of a control that is realized is not applied again.");
		Assert.AreEqual(0, applications);
#endif // AVALONIA
	}

	[TestMethod]
	public void TheLightTheme_GivesTheLightValuesOfTheKeys()
	{
		var content = new MessageBoxContent();

		using IDisposable scope = TestHost.Realize(content);

		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(content.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(content.Foreground));
		Assert.AreEqual(Color.FromRgb(0xF0, 0xF0, 0xF0), ColorOf(content.ButtonsPanelBackground));
	}

	[TestMethod]
	public void TheDarkTheme_GivesTheDarkValuesOfTheKeys()
	{
		AssertDarkValues(MessageBoxResourceKeys.MessageBoxContentBackground, Color.FromRgb(0x25, 0x25, 0x26));
		AssertDarkValues(MessageBoxResourceKeys.MessageBoxContentForeground, Color.FromRgb(0xD4, 0xD4, 0xD4));
		AssertDarkValues(MessageBoxResourceKeys.MessageBoxContentButtonsPanelBackground, Color.FromRgb(0x2D, 0x2D, 0x30));
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		var brush = new SolidColorBrush(Colors.Magenta);

		var content = new MessageBoxContent();

		content.Resources[MessageBoxResourceKeys.MessageBoxContentBackground] = brush;

		using IDisposable scope = TestHost.Realize(content);

		Assert.AreEqual(Colors.Magenta, ColorOf(content.Background));
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(content.Foreground), "Only the overridden key changes.");
	}

	[TestMethod]
	public void APropertyOfTheHost_WinsOverTheTheme()
	{
		var content = new MessageBoxContent { Background = new SolidColorBrush(Colors.Orange) };

		using IDisposable scope = TestHost.Realize(content);

		Assert.AreEqual(Colors.Orange, ColorOf(content.Background));
	}

	[TestMethod]
	[DataRow(MessageBoxIcon.Question)]
	[DataRow(MessageBoxIcon.Error)]
	[DataRow(MessageBoxIcon.Warning)]
	[DataRow(MessageBoxIcon.Information)]
	public void TheIconKind_SelectsItsGlyphAndItsBrushFromTheKeys(MessageBoxIcon icon)
	{
		var content = new MessageBoxContent { Icon = icon };

		using IDisposable scope = TestHost.Realize(content);

		(object geometryKey, object brushKey) = KeysOf(icon);

		Assert.IsTrue(IsShown(content.IconGlyphPart!));
		Assert.IsFalse(IsShown(content.IconPicturePart!));
		Assert.AreSame(Lookup(content, geometryKey), content.IconGlyphPart!.Data);
		Assert.AreEqual(ColorOf((Brush?)Lookup(content, brushKey)), ColorOf(content.IconGlyphPart.Fill));
	}

	[TestMethod]
	public void TheIconKind_ChangesTheGlyphOfAnAppliedTemplate()
	{
		var content = new MessageBoxContent { Icon = MessageBoxIcon.Question };

		using IDisposable scope = TestHost.Realize(content);

		content.Icon = MessageBoxIcon.Error;

		Assert.AreSame(Lookup(content, MessageBoxResourceKeys.MessageBoxContentErrorIconGeometry), content.IconGlyphPart!.Data);
	}

	[TestMethod]
	public void NoIcon_CollapsesTheIconArea()
	{
		var content = new MessageBoxContent { Icon = MessageBoxIcon.None };

		using IDisposable scope = TestHost.Realize(content);

		Assert.IsFalse(IsShown(content.IconHostPart!));
	}

	[TestMethod]
	public void AnIconImage_ShowsInPlaceOfTheGlyph_EvenWithoutAnIcon()
	{
		IconSource image = MessageBoxWindowTestHelpers.CreateImage();
		var content = new MessageBoxContent { Icon = MessageBoxIcon.None, IconImage = image };

		using IDisposable scope = TestHost.Realize(content);

		Assert.IsTrue(IsShown(content.IconHostPart!));
		Assert.IsTrue(IsShown(content.IconPicturePart!));
		Assert.IsFalse(IsShown(content.IconGlyphPart!));
		Assert.AreSame(image, content.IconPicturePart!.Source);
	}

	[TestMethod]
	public void ATextMessage_WrapsAtTheMaxTextWidth_AndAnObjectIsShownAsContent()
	{
		var text = new MessageBoxContent { Message = "A long message", MaxTextWidth = 123.0 };

		using IDisposable textScope = TestHost.Realize(text);

		var block = (TextBlock)text.MessagePart!.Content!;

		Assert.AreEqual("A long message", block.Text);
		Assert.AreEqual(123.0, block.MaxWidth);
		Assert.AreEqual(TextWrapping.Wrap, block.TextWrapping);

		var element = new Border();
		var other = new MessageBoxContent { Message = element };

		using IDisposable otherScope = TestHost.Realize(other);

		Assert.AreSame(element, other.MessagePart!.Content);
	}

	[TestMethod]
	public void AnAnswer_ComesOnceFromTheFirstButtonOrKey()
	{
		var content = new MessageBoxContent();
		List<SaveKind> answers = [];

		content.SetButtons(
			new MessageBoxButton<SaveKind>[]
			{
				new("Save", SaveKind.Save, MessageBoxButtonRoles.Default),
				new("Discard", SaveKind.Discard, MessageBoxButtonRoles.Cancel),
			},

			answers.Add
		);

		using IDisposable scope = TestHost.Realize(content);

		MessageBoxWindowTestHelpers.Click(content.Buttons[1]);
		MessageBoxWindowTestHelpers.Click(content.Buttons[0]);

		content.Dismiss();

		Assert.AreSequenceEqual([SaveKind.Discard], answers);
	}

	[TestMethod]
	public void TryCancel_AnswersTheCancelButton_AndDoesNothingWhenTheSetHasNone()
	{
		var withCancel = new MessageBoxContent();
		var withoutCancel = new MessageBoxContent();

		List<SaveKind> answers = [];
		bool closed = false;

		withCancel.CloseHost = () => closed = true;

		withCancel.SetButtons(
			new MessageBoxButton<SaveKind>[] { new("Save", SaveKind.Save), new("Discard", SaveKind.Discard, MessageBoxButtonRoles.Cancel) },
			answers.Add
		);

		withoutCancel.SetButtons(new MessageBoxButton<SaveKind>[] { new("Save", SaveKind.Save) }, answers.Add);

		Assert.IsFalse(withoutCancel.TryCancel());
		Assert.IsEmpty(answers);

		Assert.IsTrue(withCancel.TryCancel());
		Assert.AreSequenceEqual([SaveKind.Discard], answers);
		Assert.IsTrue(closed, "An answer asks its host to close the box.");
	}

	[TestMethod]
	public void Dismiss_AnswersTheCancelButton_OrTheDefaultOutcome_WithoutClosingTheHost()
	{
		var content = new MessageBoxContent();

		List<SaveKind> answers = [];
		bool closed = false;

		content.CloseHost = () => closed = true;
		content.SetButtons(new MessageBoxButton<SaveKind>[] { new("Save", SaveKind.Save) }, answers.Add);

		content.Dismiss();

		Assert.AreSequenceEqual([SaveKind.None], answers);
		Assert.IsFalse(closed, "A host that is already closing is not asked to close again.");
	}

	[TestMethod]
	public void TheDefaultRole_MarksTheButtonThatAnswersEnter()
	{
		var content = new MessageBoxContent();

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[]
			{
				new("Yes", MessageBoxOutcome.Yes),
				new("No", MessageBoxOutcome.No, MessageBoxButtonRoles.Default),
			},

			_ => { }
		);

		Assert.AreSame(content.Buttons[1], content.DefaultButton);
		Assert.AreSequenceEqual([false, true], content.Buttons.Select(button => button.IsDefault));
	}

	[TestMethod]
	public void Buttons_SetBeforeTheTemplate_AreAddedOnceItIsApplied_AndAgainWhenItIsAppliedAnew()
	{
		var content = new MessageBoxContent();

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("Yes", MessageBoxOutcome.Yes), new("No", MessageBoxOutcome.No) },
			_ => { }
		);

		using IDisposable scope = TestHost.Realize(content);

		Assert.AreEqual(2, content.ButtonsPart!.Children.Count);

		content.SetButtons(new MessageBoxButton<MessageBoxOutcome>[] { new("OK", MessageBoxOutcome.OK) }, _ => { });

		Assert.AreEqual(1, content.ButtonsPart.Children.Count);
	}

	private static void AssertDarkValues(object key, Color expected)
	{
#if AVALONIA
		var content = new MessageBoxContent();

		using IDisposable scope = TestHost.Realize(content);

		content.TryFindResource(key, ThemeVariant.Dark, out object? value);

		Assert.AreEqual(expected, ColorOf((IBrush?)value));
#else
		var dark = new ResourceDictionary { Source = MessageBoxResourceKeys.DarkThemeUri };

		Assert.AreEqual(expected, ColorOf((Brush?)dark[key]));
#endif // AVALONIA
	}

	private static (object Geometry, object Brush) KeysOf(MessageBoxIcon icon)
	{
		return icon switch
		{
			MessageBoxIcon.Question => (
				MessageBoxResourceKeys.MessageBoxContentQuestionIconGeometry,
				MessageBoxResourceKeys.MessageBoxContentQuestionIconBrush
			),

			MessageBoxIcon.Error => (
				MessageBoxResourceKeys.MessageBoxContentErrorIconGeometry,
				MessageBoxResourceKeys.MessageBoxContentErrorIconBrush
			),

			MessageBoxIcon.Warning => (
				MessageBoxResourceKeys.MessageBoxContentWarningIconGeometry,
				MessageBoxResourceKeys.MessageBoxContentWarningIconBrush
			),

			_ => (MessageBoxResourceKeys.MessageBoxContentInformationIconGeometry, MessageBoxResourceKeys.MessageBoxContentInformationIconBrush),
		};
	}

	private static object? Lookup(MessageBoxContent content, object key)
	{
#if AVALONIA
		content.TryFindResource(key, content.ActualThemeVariant, out object? value);
		return value;
#else
		return content.TryFindResource(key);
#endif // AVALONIA
	}

	private static bool IsShown(Element element)
	{
#if AVALONIA
		return element.IsVisible;
#else
		return element.Visibility == Visibility.Visible;
#endif // AVALONIA
	}

	private static Color ColorOf(Brush? brush)
	{
#if AVALONIA
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIA
	}
}
