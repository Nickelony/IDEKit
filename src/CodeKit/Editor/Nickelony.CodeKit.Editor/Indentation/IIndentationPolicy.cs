namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Decides the indentation of a new line and the text that follows it for the consumer's indentation strategy.
/// </summary>
/// <remarks>
/// Implementations are supplied by the host or language layer. The strategy places the line
/// at the indentation of the line above, adjusted by the returned <see cref="EnterAction"/>, and replaces the leading
/// whitespace of the line with it; <see cref="EnterActionKind.LeaveUnchanged"/> leaves the line untouched.
/// A strategy of a host that turns smart indentation off applies <see cref="EnterAction.None"/> itself and does not
/// ask the policy, so an implementation applies its rules without a check for it; a document's first line
/// is never presented to a policy.
/// Members added after 1.0 arrive as default interface members, so a policy that the host wrote keeps compiling.
/// </remarks>
public interface IIndentationPolicy
{
	/// <summary>Decides how the line described by <paramref name="request"/> is indented.</summary>
	/// <remarks>
	/// <see cref="IndentationRequest.CurrentLineText"/> holds
	/// the text after the caret when a line break created the line.
	/// Only that case honors <see cref="EnterAction.AppendText"/> and <see cref="EnterActionKind.IndentOutdent"/>.
	/// A range
	/// that is re-indented applies the indentation alone, and <see cref="EnterActionKind.IndentOutdent"/> counts
	/// as <see cref="EnterActionKind.None"/> there, because the text of the line ends up on the outdented line.
	/// </remarks>
	EnterAction GetEnterAction(in IndentationRequest request);
}
