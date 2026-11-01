using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>The arguments of the command that shows a file in a tab.</summary>
/// <param name="Path">The file to show. A relative path is taken from the working directory.</param>
internal sealed record OpenFileArguments([property: Description("The file to open, as a path.")] string Path);
