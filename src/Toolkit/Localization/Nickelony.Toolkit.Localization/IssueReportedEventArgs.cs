namespace Nickelony.Toolkit.Localization;

/// <summary>Carries a <see cref="LocalizationIssue"/> that a <see cref="Localizer"/> reported.</summary>
public sealed class IssueReportedEventArgs : EventArgs
{
	/// <param name="issue">The issue.</param>
	/// <exception cref="ArgumentNullException"><paramref name="issue"/> is <see langword="null"/>.</exception>
	public IssueReportedEventArgs(LocalizationIssue issue)
	{
		ArgumentNullException.ThrowIfNull(issue);
		Issue = issue;
	}

	/// <summary>The issue.</summary>
	public LocalizationIssue Issue { get; }
}
