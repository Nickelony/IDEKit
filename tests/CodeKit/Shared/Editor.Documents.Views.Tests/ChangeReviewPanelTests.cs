using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Review;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diff;

namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
using System.Windows;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;

namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIAEDIT

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ChangeReviewPanelTests
{
	private const string FirstText = "one\ntwo\nthree\nfour\nfive\n";
	private const string FirstProposal = "ONE\ntwo\nthree\nfour\nFIVE\n";
	private const string SecondText = "alpha\nbeta\n";
	private const string SecondProposal = "alpha\nbeta\ngamma\n";

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
	};

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Session_Assigned_ShowsTheFirstDocumentWithAPendingHunkAndItsProposal()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);
		Assert.AreEqual(FirstProposal, panel.DiffPanel.ModifiedText);
		Assert.Contains("3 change(s) to review in 2 file(s)", panel.StatusText);
	}

	[TestMethod]
	public void AcceptAllAsync_AppliesEveryProposalAndRaisesResolved()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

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
	public void RejectAllAsync_ChangesNoDocumentAndRaisesResolved()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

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
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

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
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

		var panel = new ChangeReviewPanel { Session = host.Session };

		host.Type(host.First, "zero\n" + FirstText);

		panel.RefreshAsync().GetAwaiter().GetResult();

		Assert.AreEqual("zero\n" + FirstText, panel.DiffPanel.OriginalText);
		Assert.Contains("recomputed", panel.StatusText);
	}

	[TestMethod]
	public void AcceptAllAsync_AfterADocumentClosed_AcceptsTheOthersAndSaysSo()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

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
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken);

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
	public void Session_AnAppliedChange_ShowsTheTextBeforeOnTheOriginalSideAndTheDocumentOnTheModifiedSide()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken, applied: true);

		var panel = new ChangeReviewPanel { Session = host.Session };

		Assert.AreEqual(FirstText, panel.DiffPanel.OriginalText);
		Assert.AreEqual(FirstProposal, panel.DiffPanel.ModifiedText);
		Assert.Contains("3 change(s) to review in 2 file(s)", panel.StatusText);
	}

	[TestMethod]
	public void RejectAllAsync_OnAnAppliedChange_GivesEveryDocumentItsTextBefore_AndRestoreBringsTheChangeBack()
	{
		using ReviewHost host = ReviewHost.Create(TestContext.CancellationToken, applied: true);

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

	// Two tracked files, a coordinator whose dispatcher runs each action inline, and a review of both.
	private sealed class ReviewHost : IDisposable
	{
		private readonly TemporaryDirectory _directory = new();
		private readonly DocumentStore _store = new(new LocalDocumentFileSystem());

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

			host._coordinator = new DocumentViewCoordinator(host._store, new FakeUiDispatcher());

			host._coordinator.OpenAsync(host.First, s_openOptions, cancellationToken).GetAwaiter().GetResult();
			host._coordinator.OpenAsync(host.Second, s_openOptions, cancellationToken).GetAwaiter().GetResult();

			if (applied)
			{
				host.Type(host.First, FirstProposal);
				host.Type(host.Second, SecondProposal);

				host.Session = ChangeReviewSession.StartAppliedAsync(
					host._coordinator,
					[new AppliedChange(TestDocumentUris.Of(host.First), FirstText), new AppliedChange(TestDocumentUris.Of(host.Second), SecondText)],
					cancellationToken
				).GetAwaiter().GetResult();

				return host;
			}

			host.Session = ChangeReviewSession.StartAsync(
				host._coordinator,
				[new ChangeProposal(TestDocumentUris.Of(host.First), FirstProposal), new ChangeProposal(TestDocumentUris.Of(host.Second), SecondProposal)],
				cancellationToken
			).GetAwaiter().GetResult();

			return host;
		}

		internal string ContentOf(string path)
		{
			return _store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot)
				? snapshot.Content
				: throw new AssertFailedException($"{path} is not open.");
		}

		// Closes a document that no view shows, so the store stops tracking it.
		internal void Close(string path)
		{
			Assert.IsTrue(_store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? closing));
			_coordinator!.ReleaseAsync(new DocumentReleaseRequest(closing.Identity)).GetAwaiter().GetResult();
		}

		// Changes a document in the store directly, as the publication of another view does.
		internal void Type(string path, string text)
		{
			Assert.IsTrue(_store.TryGetSnapshot(TestDocumentUris.Of(path), out DocumentSnapshot? snapshot));
			Assert.AreEqual(DocumentMutationOutcome.Changed, _store.Replace(new DocumentReplaceRequest(snapshot.Identity, text, snapshot.FileFormat)).Outcome);
		}

		public void Dispose()
		{
			Session.Dispose();

			if (_coordinator is not null)
				_coordinator.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_store.DisposeAsync().AsTask().GetAwaiter().GetResult();

			_directory.Dispose();
		}
	}
}
