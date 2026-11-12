using Nickelony.CodeKit.Documents.Views.Review;
#if AVALONIAEDIT

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIAEDIT

/// <summary>Carries how the action behind an icon of an <see cref="InlineReviewPresenter"/> ended.</summary>
/// <param name="result">How the action ended.</param>
public sealed class ReviewActionCompletedEventArgs(ChangeReviewResult result) : EventArgs
{
	/// <summary>How the action ended.</summary>
	public ChangeReviewResult Result { get; } = result ?? throw new ArgumentNullException(nameof(result));
}
