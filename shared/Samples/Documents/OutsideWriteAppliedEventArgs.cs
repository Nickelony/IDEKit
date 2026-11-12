using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>The document that a write of another program replaced, and the text it held before.</summary>
/// <param name="documentUri">The document whose file changed.</param>
/// <param name="textBefore">The text the document held before the reload.</param>
internal sealed class OutsideWriteAppliedEventArgs(DocumentUri documentUri, string textBefore) : EventArgs
{
	internal DocumentUri DocumentUri { get; } = documentUri;
	internal string TextBefore { get; } = textBefore;
}
