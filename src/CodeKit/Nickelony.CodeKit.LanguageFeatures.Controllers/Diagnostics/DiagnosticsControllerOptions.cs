using Nickelony.CodeKit.Text.Validation;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Stores the options used by a diagnostics controller.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression; each option validates itself when assigned,
/// so an invalid value fails at the offending expression rather than at controller construction.
/// </remarks>
public sealed record DiagnosticsControllerOptions
{
	private readonly TimeSpan _settleDelay = TimeSpan.FromMilliseconds(300.0);

	/// <summary>How long the text must stay unchanged after an edit before the controller pulls diagnostics; defaults to 300 milliseconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// Every edit restarts the delay, so typing pulls once, after the last keystroke.
	/// </remarks>
	public TimeSpan SettleDelay
	{
		get => _settleDelay;
		init => _settleDelay = NumericValidation.NonNegative(value, nameof(SettleDelay));
	}

	/// <summary>
	/// Compares the document URIs of a source's updates with the controller's document URI, or <see langword="null"/> to use the comparer
	/// of the default <see cref="DocumentIdentityPolicy"/>.
	/// </summary>
	/// <remarks>
	/// A host passes the <see cref="DocumentIdentityPolicy.Comparer"/> of its own policy, so the controller matches an update that spells
	/// the document in another case on a case-insensitive volume.
	/// </remarks>
	public IEqualityComparer<DocumentUri>? DocumentUriComparer { get; init; }

	public static DiagnosticsControllerOptions Default { get; } = new();
}
