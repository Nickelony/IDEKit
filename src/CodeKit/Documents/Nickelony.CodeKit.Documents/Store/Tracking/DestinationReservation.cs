using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Represents a destination reserved by an in-progress file or folder move or save-as operation.</summary>
internal sealed class DestinationReservation(DocumentUri destinationUri)
{
	internal DocumentUri DestinationUri { get; } = destinationUri;
	internal TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
