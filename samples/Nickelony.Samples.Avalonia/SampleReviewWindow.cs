using Avalonia.Controls;
using Nickelony.CodeKit.Documents.Views.Avalonia;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// A window that shows a proposed change in a <see cref="ChangeReviewPanel"/>, where the person accepts or rejects
/// each hunk.
/// </summary>
internal sealed class SampleReviewWindow : Window
{
	private readonly ReviewRequestedEventArgs _request;

	/// <param name="request">
	/// The review to show; the window tells the command that proposed it when the window closes.
	/// </param>
	internal SampleReviewWindow(ReviewRequestedEventArgs request)
	{
		_request = request;

		Title = request.Title;
		Width = 1100;
		Height = 700;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		Panel.Session = request.Session;
		Panel.Resolved += (_, _) => Close();

		Content = Panel;
	}

	/// <summary>The panel that shows the review, which a test reads.</summary>
	internal ChangeReviewPanel Panel { get; } = new();

	protected override void OnClosed(EventArgs e)
	{
		base.OnClosed(e);
		_request.NotifyClosed();
	}
}
