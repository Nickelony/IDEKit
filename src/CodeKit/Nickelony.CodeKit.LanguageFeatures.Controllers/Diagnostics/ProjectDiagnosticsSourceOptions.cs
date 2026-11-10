using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Stores the options used by a project diagnostics source.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression; each option validates itself when assigned,
/// so an invalid value fails at the offending expression rather than at source construction.
/// </remarks>
public sealed record ProjectDiagnosticsSourceOptions
{
	private readonly TimeSpan _settleDelay = TimeSpan.FromMilliseconds(500.0);

	/// <summary>
	/// How long the project must stay unchanged after a reported change before the source analyzes it; defaults to 500 milliseconds.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every reported change restarts the delay, so typing analyzes once, after the last keystroke.
	/// </remarks>
	public TimeSpan SettleDelay
	{
		get => _settleDelay;
		init => _settleDelay = NumericValidation.NonNegative(value, nameof(SettleDelay));
	}

	/// <summary>
	/// Compares the document URIs of the analysis result with the URIs that <see cref="ProjectDiagnosticsSource.GetDiagnostics"/> receives,
	/// or <see langword="null"/> to use the comparer of the default <see cref="DocumentIdentityPolicy"/>.
	/// </summary>
	/// <remarks>
	/// A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy, so an editor that spells a path
	/// in another case still finds its document on a case-insensitive volume. URIs of one result that the comparer treats as equal name one document,
	/// and the source adds up their diagnostics under the first spelling. An editor's subscription compares URIs with its own comparer,
	/// which the <c>documentUriComparer</c> parameter of <c>Subscribe</c> and <see cref="DiagnosticsControllerOptions.DocumentUriComparer"/> set.
	/// </remarks>
	public IEqualityComparer<DocumentUri>? DocumentUriComparer { get; init; }

	public static ProjectDiagnosticsSourceOptions Default { get; } = new();
}
