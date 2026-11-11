namespace Nickelony.Toolkit.Localization;

/// <summary>Carries a <see cref="LocalizationProblem"/> that a <see cref="Localizer"/> reported.</summary>
public sealed class ProblemReportedEventArgs : EventArgs
{
	/// <param name="problem">The problem.</param>
	/// <exception cref="ArgumentNullException"><paramref name="problem"/> is <see langword="null"/>.</exception>
	public ProblemReportedEventArgs(LocalizationProblem problem)
	{
		ArgumentNullException.ThrowIfNull(problem);
		Problem = problem;
	}

	/// <summary>The problem.</summary>
	public LocalizationProblem Problem { get; }
}
