using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>The document that a write of another program replaced, and the text it held before.</summary>
/// <param name="documentUri">The document whose file changed.</param>
/// <param name="beforeText">The text the document held before the reload.</param>
internal sealed class OutsideWriteAppliedEventArgs(DocumentUri documentUri, string beforeText) : EventArgs
{
	internal DocumentUri DocumentUri { get; } = documentUri;
	internal string BeforeText { get; } = beforeText;
}
