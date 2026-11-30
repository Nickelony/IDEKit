#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.CodeKit.Markdown.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Chat.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.CodeKit.Markdown.Wpf;

namespace Nickelony.CodeKit.Chat.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the transcript view as a lookless control: its template finds its part, its look and the look of a message
/// come from keys, and a switch of the theme variant restyles the messages that are on show with no render of a block.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ChatTranscriptViewThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void Settle(HostWindow window)
	{
		for (int round = 0; round < 6; round++)
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
	}

	private static void SwitchToDark(HostWindow window)
	{
#if AVALONIA
		window.RequestedThemeVariant = ThemeVariant.Dark;
#else
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = ChatResourceKeys.DarkThemeUri });
#endif
		Settle(window);
	}

	private static (ChatTranscriptView View, HostWindow Window) Show(ChatTranscript transcript)
	{
		var view = new ChatTranscriptView
		{
			Width = 640.0,
			Height = 320.0,
			Transcript = transcript,
		};

		HostWindow window = TestHost.ShowInHostWindow(view);

		Settle(window);

		return (view, window);
	}

	[TestMethod]
	public void TheChatTheme_BringsTheDarkKeysOfTheMarkdownTheme_ToAHostThatIncludesOnlyTheChatTheme()
	{
#if AVALONIA
		var styles = new Styles();
		Uri chatTheme = ChatResourceKeys.ThemeUri;

		styles.Add(new StyleInclude(chatTheme) { Source = chatTheme });

		Assert.IsTrue(styles.TryGetResource(MarkdownResourceKeys.MarkdownRendererForeground, ThemeVariant.Dark, out object? foreground));
		Assert.IsTrue(styles.TryGetResource(MarkdownResourceKeys.MarkdownRendererCodeBackground, ThemeVariant.Dark, out object? codeBackground));

		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf((Brush?)foreground));
		Assert.AreEqual(Color.FromRgb(0x2D, 0x2D, 0x30), ColorOf((Brush?)codeBackground));
#else
		(ChatTranscriptView view, HostWindow window) = Show(new ChatTranscript());
		using HostWindow _ = window;

		Assert.IsNotNull(view.MessagesHostPart);

		// SwitchToDark merges the Dark file of the chat package alone.
		SwitchToDark(window);

		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf((Brush?)window.FindResource(MarkdownResourceKeys.MarkdownRendererForeground)));
		Assert.AreEqual(Color.FromRgb(0x2D, 0x2D, 0x30), ColorOf((Brush?)window.FindResource(MarkdownResourceKeys.MarkdownRendererCodeBackground)));
#endif // AVALONIA
	}

	[TestMethod]
	public void Realize_FindsThePartOfTheDefaultTemplate_AndShowsTheListInIt()
	{
		var view = new ChatTranscriptView();

		using (TestHost.Realize(view))
		{
			Assert.IsNotNull(view.MessagesHostPart!.Content);
			Assert.AreEqual(1, view.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Realize_GivesTheViewTheLightValueOfItsBackgroundKey()
	{
		var view = new ChatTranscriptView();

		using (TestHost.Realize(view))
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(view.Background));
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnTheView_ChangesTheBackgroundWithoutATemplate()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var view = new ChatTranscriptView();

		view.Resources[ChatResourceKeys.ChatTranscriptViewBackground] = background;

		using (TestHost.Realize(view))
			Assert.AreSame(background, view.Background);
	}

	[TestMethod]
	public void AVariantSwitch_RestylesTheFrameAndTheHeaderOfAClosedMessage_WithNoRenderOfABlock()
	{
		var transcript = new ChatTranscript();

		transcript.AddMessage(ChatRole.User, "Show me the file");

		ChatMessage answer = transcript.BeginAnswer();

		transcript.Append(answer, "Here it is:\n\n```lua\nprint(1)\n```\n\nDone.");
		transcript.Complete(answer);

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		ChatMessage user = transcript.Messages[0];

		Border frame = TestHost.FindVisualDescendants<Border>(view.RealizedElements[user]).First();
		TextBlock header = TestHost.FindVisualDescendants<TextBlock>(view.RealizedElements[user]).First();

		int closed = view.ClosedBlockRenderCount;
		int open = view.OpenBlockRenderCount;

		Assert.AreEqual(Color.FromRgb(0xF0, 0xF0, 0xF0), ColorOf(frame.Background));
		Assert.AreEqual(Color.FromRgb(0x73, 0x73, 0x73), ColorOf(header.Foreground));

		SwitchToDark(window);

		Assert.AreEqual(Color.FromRgb(0x2D, 0x2D, 0x30), ColorOf(frame.Background), "The frame of a user message follows the variant.");
		Assert.AreEqual(Color.FromRgb(0x9D, 0x9D, 0x9D), ColorOf(header.Foreground), "The header follows the variant.");
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(view.Background), "The frame of the view follows the variant.");

		Assert.AreEqual(closed, view.ClosedBlockRenderCount, "No closed block was rendered again.");
		Assert.AreEqual(open, view.OpenBlockRenderCount);
	}

	[TestMethod]
	public void Streaming_AnAnswerOfThousandsOfChunks_AppliesTheTemplateOfTheViewAndOfTheMessageOnce()
	{
		var transcript = new ChatTranscript();
		ChatMessage answer = transcript.BeginAnswer();

		(ChatTranscriptView view, HostWindow window) = Show(transcript);
		using HostWindow _ = window;

		for (int chunk = 0; chunk < 2_000; chunk++)
		{
			transcript.Append(answer, chunk % 20 == 19 ? "end of paragraph.\n\n" : $"word{chunk} ");

			if (chunk % 100 == 0)
				Settle(window);
		}

		Settle(window);

		Assert.AreEqual(1, view.TemplateApplyCount);

		Assert.AreEqual(
			1,
			view.RealizedElements[answer].TemplateApplyCount,
			"A token updates the children of the message and never applies its template again."
		);
	}
}
