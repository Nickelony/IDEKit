using Nickelony.CodeKit.Editor.Indentation;

namespace Nickelony.Samples;

/// <summary>Indents a line like the line above it.</summary>
internal sealed class PreviousLineIndentationPolicy : IIndentationPolicy
{
	public EnterAction GetEnterAction(in IndentationRequest request) => EnterAction.None;
}
