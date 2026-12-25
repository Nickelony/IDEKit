using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Provides the replacement requested by a view.</summary>
/// <remarks>
/// The coordinator applies <see cref="Request"/> as a logical mutation; saving it to disk is a separate operation.
/// </remarks>
public sealed class ApplyRequestedEventArgs : EventArgs
{
	/// <param name="request">The replacement to apply.</param>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public ApplyRequestedEventArgs(DocumentReplaceRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		Request = request;
	}

	/// <summary>The replacement requested by the view.</summary>
	public DocumentReplaceRequest Request { get; }

	/// <summary>Whose typing the replacement holds, or <see langword="null"/> when the view does not say.</summary>
	internal DocumentTypingContext? Typing { get; init; }
}
