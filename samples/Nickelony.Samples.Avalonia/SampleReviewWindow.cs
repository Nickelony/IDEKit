using Avalonia.Controls;
using Nickelony.CodeKit.Documents.Views.Avalonia;

namespace Nickelony.Samples.Avalonia;

/// <summary>A window that shows a proposed change in a <see cref="ChangeReviewPanel"/>, where the person accepts or rejects each hunk.</summary>
internal sealed class SampleReviewWindow : Window
{
	private readonly ChangeReviewPanel _panel = new();
	private readonly ReviewRequestedEventArgs _request;

	/// <param name="request">The review to show; the window tells the command that proposed it when the window closes.</param>
	internal SampleReviewWindow(ReviewRequestedEventArgs request)
	{
		_request = request;

		Title = request.Title;
		Width = 1100;
		Height = 700;
		ShowInTaskbar = false;
		WindowStartupLocation = WindowStartupLocation.CenterOwner;

		_panel.Session = request.Session;
		_panel.Resolved += (_, _) => Close();

		Content = _panel;
	}

	/// <summary>The panel that shows the review, which a test reads.</summary>
	internal ChangeReviewPanel Panel => _panel;

	protected override void OnClosed(EventArgs e)
	{
		base.OnClosed(e);
		_request.NotifyClosed();
	}
}
