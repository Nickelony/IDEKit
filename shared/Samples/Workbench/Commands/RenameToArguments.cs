using System.ComponentModel;

namespace Nickelony.Samples;

/// <summary>
/// The arguments of the command that renames the symbol at the caret, which the rename window collects.
/// </summary>
/// <param name="NewName">The name the symbol takes.</param>
internal sealed record RenameToArguments([property: Description("The new name of the symbol at the caret.")] string NewName);
