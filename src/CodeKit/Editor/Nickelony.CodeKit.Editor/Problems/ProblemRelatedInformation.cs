using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>
/// Points from a problem to another place that explains it, such as the first declaration of a duplicate name.
/// </summary>
/// <param name="DocumentUri">
/// The document that holds the related place, which can be the document of the problem.
/// </param>
/// <param name="Range">The zero-based lines and characters of the related place.</param>
/// <param name="Message">What the related place says about the problem; empty when the tool gave no message.</param>
public sealed record ProblemRelatedInformation(DocumentUri DocumentUri, TextPositionRange Range, string Message);
