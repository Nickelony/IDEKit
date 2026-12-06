using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Localization;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using ResourceKey = string;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using ResourceKey = System.Windows.ComponentResourceKey;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ChangeReviewPanelTests
{
	private const string FirstText = "one\ntwo\nthree\nfour\nfive\n";
	private const string FirstProposal = "ONE\ntwo\nthree\nfour\nFIVE\n";
	private const string SecondText = "alpha\nbeta\n";
	private const string SecondProposal = "alpha\nbeta\ngamma\n";

	private static readonly DocumentOpenOptions s_openOptions = new() { NoBomEncodings = [TextEncoding.Utf8] };

	private static readonly ChangeReviewLabels s_german = ChangeReviewLabels.Default with
	{
		AutomationName = "Pruefung",
		AcceptAllCaption = "_Alle annehmen",
		RejectAllCaption = "_Alle ablehnen",
		UndoAcceptedCaption = "_Angenommenes zuruecknehmen",
		PreviousChangeCaption = "_Vorherige",
		NextChangeCaption = "_Naechste",
		NoChangeStatus = "Nichts mehr zu pruefen.",
		PendingChangesFormat = new PluralText("de", "{0} Aenderungen") { One = "{0} Aenderung" },
		PendingFilesFormat = new PluralText("de", "in {0} Dateien") { One = "in {0} Datei" },
		RebasedStatusFormat = "Eine Datei hat sich geaendert. {0}",
		DocumentClosedStatusFormat = "Eine Datei wurde geschlossen. {0}",
		ErrorStatusFormat = "Pruefung fehlgeschlagen: {0}",
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Session_Assigned_ShowsTheFirstDocumentWithAPendingHunkAndItsProposal()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);
		Assert.AreEqual(FirstProposal, panel.DiffPanel.ModifiedText);
		Assert.Contains("3 changes to review in 2 files", panel.StatusText);
	}

	[TestMethod]
	public void AcceptAllAsync_AppliesEveryProposalAndRaisesResolved()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };
		int resolved = 0;

		panel.Resolved += (_, _) => resolved++;

		panel.AcceptAllAsync().GetAwaiter().GetResult();

		Assert.AreEqual(1, resolved);
		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
		Assert.Contains("No change is left", panel.StatusText);
	}

	[TestMethod]
	public void TheActions_ACanceledToken_ChangeNoDocumentRaiseNothingAndNeverFault()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };
		int resolved = 0;

		panel.Resolved += (_, _) => resolved++;

		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		Task[] actions =
		[
			panel.AcceptAllAsync(cancellation.Token),
			panel.RejectAllAsync(cancellation.Token),
			panel.RestoreAsync(cancellation.Token),
			panel.RefreshAsync(cancellation.Token),
		];

		Task.WhenAll(actions).GetAwaiter().GetResult();

		Assert.IsTrue(actions.All(action => action.Status == TaskStatus.RanToCompletion));
		Assert.AreEqual(0, resolved);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.Contains("3 changes to review in 2 files", panel.StatusText);
	}

	[TestMethod]
	public void RejectAllAsync_ChangesNoDocumentAndRaisesResolved()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };
		int resolved = 0;

		panel.Resolved += (_, _) => resolved++;

		panel.RejectAllAsync().GetAwaiter().GetResult();

		Assert.AreEqual(1, resolved);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
	}

	[TestMethod]
	public void RestoreAsync_BringsTheAcceptedHunksBack()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		panel.AcceptAllAsync().GetAwaiter().GetResult();
		panel.RestoreAsync().GetAwaiter().GetResult();

		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		Assert.AreEqual(FirstProposal, panel.DiffPanel.ModifiedText);
	}

	[TestMethod]
	public void RefreshAsync_ADocumentChangedMeanwhile_ShowsTheNewTextAndSaysSo()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		host.Type(host.First, "zero\n" + FirstText);

		panel.RefreshAsync().GetAwaiter().GetResult();

		Assert.AreEqual("zero\n" + FirstText, panel.DiffPanel.OriginalText);
		Assert.Contains("recomputed", panel.StatusText);
	}

	[TestMethod]
	public void AcceptAllAsync_AfterADocumentClosed_AcceptsTheOthersAndSaysSo()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };
		int resolved = 0;

		panel.Resolved += (_, _) => resolved++;

		host.Close(host.First);

		panel.AcceptAllAsync().GetAwaiter().GetResult();

		Assert.AreEqual(1, resolved, "The review is resolved once the others took the action.");
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
		Assert.Contains("closed", panel.StatusText);
		Assert.Contains("No change is left", panel.StatusText);
		Assert.AreEqual(SecondProposal, panel.DiffPanel.OriginalText, "The panel shows the document that is still in the review.");
	}

	[TestMethod]
	public void HunkIcons_AcceptAndRejectThroughTheSession_AndLeaveThePanelTextsToIt()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using HostWindow window = TestHost.ShowInHostWindow(panel);

		DiffHunkMargin stage = panel.DiffPanel.OriginalEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single();
		TextView original = panel.DiffPanel.OriginalEditor.TextArea.TextView;

		Assert.IsNotEmpty(original.VisualLines);

		VisualLine line = original.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 1);

		Assert.IsTrue(stage.TryHandleClickAt(new Point(2.0, line.VisualTop - original.VerticalOffset + 2.0)));

		Assert.AreEqual(1, host.Session.Documents[0].AcceptedHunkCount);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\n", host.ContentOf(host.First));
	}

	[TestMethod]
	public void TheText_OfThePanel_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using HostWindow window = TestHost.ShowInHostWindow(panel);

		Assert.IsTrue(TestHost.FindVisualDescendants<TextBlock>(panel).Any(), "The status line and the buttons draw text.");
		Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(panel), "The text takes its foreground from the panel.");
	}

	[TestMethod]
	public void ADecisionMadeThroughTheSession_UpdatesThePanelWithoutAnActionOfThePanel()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);

		host.Session.AcceptHunkAsync(TestDocumentUris.Of(host.First), host.Session.Documents[0].Diff.Hunks[0]).GetAwaiter().GetResult();

		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\n", panel.DiffPanel.OriginalText, "The panel shows the document the decision left.");
		Assert.Contains("2 changes to review in 2 files", panel.StatusText);
	}

	[TestMethod]
	public void UndoAccepted_IsEnabledWhereADocumentDiffersFromItsOriginalText_AndNotOnceARefreshTookTheTypedTextAsTheOriginal()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using (TestHost.Realize(panel))
		{
			Button undo = panel.RestorePart!;

			Assert.IsFalse(undo.IsEnabled);

			panel.AcceptAllAsync().GetAwaiter().GetResult();

			Assert.IsTrue(undo.IsEnabled);

			host.Type(host.First, "ONE\ntwo\nthree typed\nfour\nFIVE\n");
			host.Type(host.Second, "alpha typed\nbeta\ngamma\n");

			panel.RefreshAsync().GetAwaiter().GetResult();

			Assert.AreEqual(2, host.Session.Documents[0].AcceptedHunkCount, "The acceptances still hold.");
			Assert.IsFalse(undo.IsEnabled, "A refresh takes the typed text as the original text, so a restore would change nothing.");
		}
	}

	[TestMethod]
	public void HunkIcon_AfterTheSessionLeftTheShownTextsBehind_DecidesNothingAndShowsTheReviewAgain()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using HostWindow window = TestHost.ShowInHostWindow(panel);

		DocumentUri uri = TestDocumentUris.Of(host.First);

		// A decision of another thread reaches the panel through its dispatcher, which this thread does not run before the click.
		Task.Run(() => host.Session.AcceptHunkAsync(uri, host.Session.Documents[0].Diff.Hunks[0])).GetAwaiter().GetResult();

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText, "The panel still shows the texts of the older diff.");

		DiffHunkMargin stage = panel.DiffPanel.OriginalEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single();
		TextView original = panel.DiffPanel.OriginalEditor.TextArea.TextView;

		Assert.IsNotEmpty(original.VisualLines);

		VisualLine fifth = original.VisualLines.First(visualLine => visualLine.FirstDocumentLine.LineNumber == 5);

		Assert.IsTrue(stage.TryHandleClickAt(new Point(2.0, fifth.VisualTop - original.VerticalOffset + 2.0)));

		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\n", host.ContentOf(host.First), "The click on the older hunk decided nothing.");
		Assert.AreEqual(1, host.Session.Documents[0].AcceptedHunkCount);
		Assert.AreEqual("ONE\ntwo\nthree\nfour\nfive\n", panel.DiffPanel.OriginalText, "The panel shows the review as the session has it now.");
		Assert.Contains("already settled", panel.StatusText);
	}

	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static bool IsShown(Control control) =>
#if AVALONIA
		control.IsVisible;
#else
		control.Visibility == Visibility.Visible;
#endif

	private static string NameOf(Control element) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(element).GetName();
#else
		UIElementAutomationPeer.CreatePeerForElement(element).GetName();
#endif

	private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

	[TestMethod]
	public void Realize_FindsThePartsOfTheDefaultTemplate_AndShowsTheDiffPanelInItsHost()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			Assert.IsNotNull(panel.AcceptAllPart);
			Assert.IsNotNull(panel.RejectAllPart);
			Assert.IsNotNull(panel.RestorePart);
			Assert.IsNotNull(panel.PreviousPart);
			Assert.IsNotNull(panel.NextPart);
			Assert.IsNotNull(panel.DocumentListPart);
			Assert.AreSame(panel.DiffPanel, panel.DiffHostPart!.Content);
			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Realize_GivesThePanelAndItsButtonsTheLightValuesOfTheirKeys()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(panel.Background));
			Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(panel.Foreground));
			Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(panel.AcceptAllPart!.Background));
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(panel.DocumentListPart!.Background));
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnThePanel_ChangesAPartWithoutATemplate()
	{
		Brush button = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		var panel = new ChangeReviewPanel();

		panel.Resources[DocumentViewsResourceKeys.ChangeReviewPanelButtonBackground] = button;

		using (TestHost.Realize(panel))
			Assert.AreSame(button, panel.AcceptAllPart!.Background);
	}

	// The resource that a key resolves to for the panel, which is never null for a key that the theme defines.
	private static object? ResourceOf(ChangeReviewPanel panel, ResourceKey key)
	{
#if AVALONIA
		Assert.IsTrue(panel.TryFindResource(key, panel.ActualThemeVariant, out object? value));
		return value;
#else
		return panel.TryFindResource(key);
#endif
	}

	private static CornerRadius ButtonRadiusOf(ChangeReviewPanel panel) =>
#if AVALONIA
		panel.AcceptAllPart!.CornerRadius;
#else
		ChromeOf(panel.AcceptAllPart!).CornerRadius;
#endif

#if !AVALONIA
	// The border that the template of a button names Chrome, once the button applied its template.
	private static Border ChromeOf(Button button)
	{
		button.ApplyTemplate();
		return (Border)button.Template.FindName("Chrome", button);
	}
#endif

	[TestMethod]
	public void Realize_GivesTheButtonsTheDefaultCornerRadiusOfThree()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
			Assert.AreEqual(new CornerRadius(3), ButtonRadiusOf(panel));
	}

	[TestMethod]
	public void Realize_WithTheRadiusKeyOverriddenOnThePanel_RoundsTheButtonsByIt()
	{
		var panel = new ChangeReviewPanel();

		panel.Resources[DocumentViewsResourceKeys.ChangeReviewPanelButtonCornerRadius] = new CornerRadius(0);

		using (TestHost.Realize(panel))
			Assert.AreEqual(new CornerRadius(0), ButtonRadiusOf(panel));
	}

	[TestMethod]
	public void Realize_TheButtonsCarryTheStyleThatAHostReplaces()
	{
		var panel = new ChangeReviewPanel();
#if AVALONIA
		using (TestHost.Realize(panel))
		{
			Assert.IsTrue(panel.AcceptAllPart!.Classes.Contains(DocumentViewsResourceKeys.ChangeReviewPanelButtonStyleClass));
			Assert.IsTrue(panel.DocumentListPart!.Classes.Contains(DocumentViewsResourceKeys.ChangeReviewPanelListStyleClass));
		}
#else
		var buttonStyle = new Style(typeof(Button));
		var rowStyle = new Style(typeof(ListBoxItem));

		panel.Resources[DocumentViewsResourceKeys.ChangeReviewPanelButtonStyle] = buttonStyle;
		panel.Resources[DocumentViewsResourceKeys.ChangeReviewPanelListRowStyle] = rowStyle;

		using (TestHost.Realize(panel))
		{
			Assert.AreSame(buttonStyle, panel.AcceptAllPart!.Style);
			Assert.AreSame(buttonStyle, panel.NextPart!.Style);
			Assert.AreSame(rowStyle, panel.DocumentListPart!.ItemContainerStyle);
		}
#endif
	}

	[TestMethod]
	public void Realize_WithoutAHostStyle_TheButtonsKeepThePackageLook()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			// The package style under the key is what the buttons wear, so the look of the panel did not change with the key.
			Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(panel.AcceptAllPart!.Background));
			Assert.AreEqual(new Thickness(0, 0, 6, 0), panel.AcceptAllPart.Margin);
			Assert.AreEqual(new Thickness(10, 2, 10, 2), panel.AcceptAllPart.Padding);
		}
	}

	[TestMethod]
	public void Realize_ThePressedAndRowHoverKeysResolveToTheValuesThatTodaysLookHas()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			// Pressed shows what hover shows, and a row shows no hover, so the default look of the panel is the look before the keys.
			object? pressed = ResourceOf(panel, DocumentViewsResourceKeys.ChangeReviewPanelButtonBackgroundPressed);
			object? hover = ResourceOf(panel, DocumentViewsResourceKeys.ChangeReviewPanelButtonBackgroundHover);
			object? pressedText = ResourceOf(panel, DocumentViewsResourceKeys.ChangeReviewPanelButtonForegroundPressed);
			object? hoverText = ResourceOf(panel, DocumentViewsResourceKeys.ChangeReviewPanelButtonForegroundHover);
			object? rowHover = ResourceOf(panel, DocumentViewsResourceKeys.ChangeReviewPanelListRowBackgroundHover);

			Assert.AreEqual(ColorOf((Brush?)hover), ColorOf((Brush?)pressed));
			Assert.AreEqual(ColorOf((Brush?)hoverText), ColorOf((Brush?)pressedText));
			Assert.AreEqual(Colors.Transparent, ColorOf((Brush?)rowHover));
		}
	}

	[TestMethod]
	public void Session_OfTwoDocuments_ShowsTheListAndTheStatusInTheParts()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			Assert.IsFalse(panel.HasSeveralDocuments);
			Assert.IsFalse(IsShown(panel.DocumentListPart!));

			panel.Session = host.Session;

			Assert.IsTrue(panel.HasSeveralDocuments);
			Assert.IsTrue(IsShown(panel.DocumentListPart!));
			Assert.AreEqual(2, panel.DocumentListPart!.Items.Count);
			Assert.AreEqual(0, panel.DocumentListPart.SelectedIndex);
			Assert.IsTrue(TestHost.FindVisualDescendants<TextBlock>(panel).Any(block => block.Text == panel.StatusText));
			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Session_AssignedBeforeTheTemplateIsApplied_GivesThePartsTheirStateWhenItIs()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using (TestHost.Realize(panel))
		{
			Assert.AreEqual(2, panel.DocumentListPart!.Items.Count);
			Assert.AreEqual(0, panel.DocumentListPart.SelectedIndex);
			Assert.IsFalse(panel.RestorePart!.IsEnabled);
			Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);
		}
	}

	[TestMethod]
	public void SelectingADocumentInTheList_ShowsItInTheDiffPanel()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using (TestHost.Realize(panel))
		{
			panel.DocumentListPart!.SelectedIndex = 1;

			Assert.AreEqual(SecondText, panel.DiffPanel.OriginalText);
			Assert.AreEqual(SecondProposal, panel.DiffPanel.ModifiedText);
		}
	}

	[TestMethod]
	public void TheButtons_WhenClicked_AcceptAndRejectTheReview()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using (TestHost.Realize(panel))
		{
			Click(panel.AcceptAllPart!);

			Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
			Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));

			Click(panel.RestorePart!);

			Assert.AreEqual(FirstText, host.ContentOf(host.First));
			Assert.AreEqual(SecondText, host.ContentOf(host.Second));
		}
	}

	[TestMethod]
	public void Labels_ByDefault_AreTheEnglishDefaults()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			Assert.AreSame(ChangeReviewLabels.Default, panel.Labels);
			Assert.AreEqual("Change review", NameOf(panel));

			Assert.AreEqual("_Accept all", panel.AcceptAllPart!.Content);
			Assert.AreEqual("_Reject all", panel.RejectAllPart!.Content);
			Assert.AreEqual("_Previous change", panel.PreviousPart!.Content);
			Assert.AreEqual("_Next change", panel.NextPart!.Content);

			panel.Session = host.Session;

			Assert.AreEqual("_Undo accepted", panel.RestorePart!.Content);
			Assert.AreEqual("3 changes to review in 2 files.", panel.StatusText);
		}
	}

	[TestMethod]
	public void Labels_Assigned_WordTheCaptionsTheStatusAndTheAutomationName()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Labels = s_german };

		using (TestHost.Realize(panel))
		{
			Assert.AreEqual("Pruefung", NameOf(panel));
			Assert.AreEqual("_Alle annehmen", panel.AcceptAllPart!.Content);
			Assert.AreEqual("_Alle ablehnen", panel.RejectAllPart!.Content);
			Assert.AreEqual("_Vorherige", panel.PreviousPart!.Content);
			Assert.AreEqual("_Naechste", panel.NextPart!.Content);

			panel.Session = host.Session;

			Assert.AreEqual("_Angenommenes zuruecknehmen", panel.RestorePart!.Content);
			Assert.AreEqual("3 Aenderungen in 2 Dateien.", panel.StatusText);

			host.Type(host.First, "zero\n" + FirstText);

			panel.RefreshAsync().GetAwaiter().GetResult();

			Assert.StartsWith("Eine Datei hat sich geaendert. ", panel.StatusText);
		}
	}

	[TestMethod]
	public void Labels_WithPluralForms_WordTheCountsOfTheStatusInTheFormOfEachCount()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		ChangeReviewLabels polish = ChangeReviewLabels.Default with
		{
			PendingChangesFormat = new PluralText("pl", "{0} zmiany do przejrzenia (inna liczba)")
			{
				One = "{0} zmiana do przejrzenia",
				Few = "{0} zmiany do przejrzenia",
				Many = "{0} zmian do przejrzenia",
			},
			PendingFilesFormat = new PluralText("pl", "w {0} plikach (inna liczba)")
			{
				One = "w {0} pliku",
				Few = "w {0} plikach",
				Many = "w {0} plikow",
			},
		};

		var panel = new ChangeReviewPanel { Labels = polish };

		using (TestHost.Realize(panel))
		{
			panel.Session = host.Session;

			Assert.AreEqual("3 zmiany do przejrzenia w 2 plikach.", panel.StatusText);
		}
	}

	[TestMethod]
	public void Labels_Assigned_WordTheStatusAfterADocumentClosed()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Labels = s_german, Session = host.Session };

		host.Close(host.First);

		panel.AcceptAllAsync().GetAwaiter().GetResult();

		Assert.AreEqual("Eine Datei wurde geschlossen. Nichts mehr zu pruefen.", panel.StatusText);
	}

	[TestMethod]
	public void Labels_ChangedWhileThePanelIsShown_WordTheStatusTheRestoreButtonAndTheCaptionsAgain()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		using (TestHost.Realize(panel))
		{
			host.Type(host.First, "zero\n" + FirstText);

			panel.RefreshAsync().GetAwaiter().GetResult();

			Assert.Contains("recomputed", panel.StatusText);

			panel.Labels = s_german;

			Assert.StartsWith("Eine Datei hat sich geaendert. ", panel.StatusText);
			Assert.AreEqual("Pruefung", NameOf(panel));
			Assert.AreEqual("_Alle annehmen", panel.AcceptAllPart!.Content);
			Assert.AreEqual("_Angenommenes zuruecknehmen", panel.RestorePart!.Content);

			panel.Labels = ChangeReviewLabels.Default;

			Assert.Contains("recomputed", panel.StatusText);
			Assert.AreEqual("Change review", NameOf(panel));
			Assert.AreEqual("_Accept all", panel.AcceptAllPart.Content);
			Assert.AreEqual("_Undo accepted", panel.RestorePart.Content);
		}
	}

	[TestMethod]
	public void Labels_AnActionThatThrew_WordTheFailureWithTheFormatOfTheLabels()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		host.Session.Dispose();

		panel.AcceptAllAsync().GetAwaiter().GetResult();

		Assert.StartsWith("The review failed: ", panel.StatusText);

		panel.Labels = s_german;

		Assert.StartsWith("Pruefung fehlgeschlagen: ", panel.StatusText);
	}

	[TestMethod]
	public void Labels_ChangedWhileATemplatedPanelShowsNoSession_WordTheRestoreButtonToo()
	{
		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			Assert.AreEqual("_Undo accepted", panel.RestorePart!.Content);

			panel.Labels = s_german;

			Assert.AreEqual("_Alle annehmen", panel.AcceptAllPart!.Content);
			Assert.AreEqual("_Angenommenes zuruecknehmen", panel.RestorePart.Content);
			Assert.AreEqual(string.Empty, panel.StatusText);
		}
	}

	[TestMethod]
	public void Labels_OfAPanelThatShowsNoReview_LeaveTheStatusEmpty()
	{
		var panel = new ChangeReviewPanel { Labels = s_german };

		Assert.AreEqual(string.Empty, panel.StatusText);
	}

	[TestMethod]
	public void Labels_AssignedNull_IsRejected() =>
		Assert.ThrowsExactly<ArgumentException>(() => new ChangeReviewPanel { Labels = null! });

	[TestMethod]
	public void ShowingOtherReviews_NeverAppliesTheTemplateAgain()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel();

		using (TestHost.Realize(panel))
		{
			for (int round = 0; round < 10; round++)
			{
				panel.Session = host.Session;
				panel.Session = null;
			}

			Assert.AreEqual(1, panel.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Session_AnAppliedChange_ShowsTheBeforeTextOnTheOriginalSideAndTheDocumentOnTheModifiedSide()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken, applied: true);

		var panel = new ChangeReviewPanel { Session = host.Session };

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);
		Assert.AreEqual(FirstProposal, panel.DiffPanel.ModifiedText);
		Assert.Contains("3 changes to review in 2 files", panel.StatusText);
	}

	[TestMethod]
	public void RejectAllAsync_OnAnAppliedChange_GivesEveryDocumentItsBeforeText_AndRestoreBringsTheChangeBack()
	{
		using var host = ReviewHost.Create(TestContext.CancellationToken, applied: true);

		var panel = new ChangeReviewPanel { Session = host.Session };
		int resolved = 0;

		panel.Resolved += (_, _) => resolved++;

		panel.RejectAllAsync().GetAwaiter().GetResult();

		Assert.AreEqual(1, resolved);
		Assert.AreEqual(FirstText, host.ContentOf(host.First));
		Assert.AreEqual(SecondText, host.ContentOf(host.Second));

		panel.RestoreAsync().GetAwaiter().GetResult();

		Assert.AreEqual(FirstProposal, host.ContentOf(host.First));
		Assert.AreEqual(SecondProposal, host.ContentOf(host.Second));
	}

	// Two open files, each with a view that holds its text, a coordinator whose dispatcher runs each action inline, and a review of both.
	private sealed class ReviewHost : IDisposable
	{
		private readonly TemporaryFolder _directory = new();
		private readonly DocumentStore _store = new(new LocalDocumentFileSystem());
		private readonly Dictionary<string, StringView> _views = [];

		private DocumentViewCoordinator? _coordinator;

		private ReviewHost()
		{
			First = _directory.GetFilePath("first.txt");
			Second = _directory.GetFilePath("second.txt");
		}

		internal string First { get; }

		internal string Second { get; }

		internal ChangeReviewSession Session { get; private set; } = null!;

		// The body runs to its end on the calling thread, which the test must stay on because the panel belongs to it.
		internal static ReviewHost Create(CancellationToken cancellationToken, bool applied = false)
		{
			var host = new ReviewHost();

			File.WriteAllText(host.First, FirstText);
			File.WriteAllText(host.Second, SecondText);

			var dispatcher = new FakeUiDispatcher();

			host._coordinator = new DocumentViewCoordinator(host._store, dispatcher);

			host.Open(host.First, dispatcher, cancellationToken);
			host.Open(host.Second, dispatcher, cancellationToken);

			if (applied)
			{
				host.Type(host.First, FirstProposal);
				host.Type(host.Second, SecondProposal);

				host.Session = Started(
					ChangeReviewSession
						.StartAppliedAsync(
							host._coordinator,

							[
								new AppliedChange(TestDocumentUris.Of(host.First), FirstText),
								new AppliedChange(TestDocumentUris.Of(host.Second), SecondText),
							],

							cancellationToken
						)
						.GetAwaiter()
						.GetResult()
				);

				return host;
			}

			host.Session = Started(
				ChangeReviewSession
					.StartAsync(
						host._coordinator,

						[
							new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal),
							new ChangeProposal(TestDocumentUris.Of(host.Second), SecondProposal),
						],

						cancellationToken
					)
					.GetAwaiter()
					.GetResult()
			);

			return host;
		}

		private static ChangeReviewSession Started(ChangeReviewStartResult result) =>
			result.Session ?? throw new AssertFailedException($"The review did not start: {result.Outcome}.");

		internal string ContentOf(string path)
		{
			return _store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
				? snapshot.Content
				: throw new AssertFailedException($"{path} is not open.");
		}

		// Closes a document as a host does: the last view detaches, and the store stops tracking the document.
		internal void Close(string path)
		{
			_coordinator!.DetachView(_views[path]);

			Assert.IsTrue(_store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? closing));
			_coordinator.CloseAsync(new DocumentCloseRequest(closing.Identity)).GetAwaiter().GetResult();
		}

		// Changes a document in the store directly, as the publication of another view does.
		internal void Type(string path, string text)
		{
			Assert.IsTrue(_store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot));

			Assert.AreEqual(
				DocumentMutationOutcome.Changed,
				_store.Replace(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)).Outcome
			);
		}

		private void Open(string path, IUiDispatcher dispatcher, CancellationToken cancellationToken)
		{
			var view = new StringView(path, dispatcher);

			_views[path] = view;
			_coordinator!.OpenWithViewAsync(filePath: path, view, options: s_openOptions, cancellationToken).GetAwaiter().GetResult();
		}

		public void Dispose()
		{
			Session.Dispose();

			_coordinator?.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_store.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_directory.Dispose();
		}
	}

	// A view over a string, which the coordinator keeps in step with the store.
	private sealed class StringView(string viewId, IUiDispatcher dispatcher) : DocumentTextViewBase(viewId, dispatcher, publishDebounceDelay: null)
	{
		private string _text = string.Empty;

		protected override bool IsReadOnly { get; set; }

		protected override string ReadText() => _text;

		protected override void ReplaceText(string text)
		{
			_text = text;
			HandleTextChanged();
		}
	}
}
