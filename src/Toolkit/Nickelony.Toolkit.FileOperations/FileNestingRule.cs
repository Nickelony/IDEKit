namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// One name rule of file nesting: the pattern of a parent file name and the patterns of the names that go under it.
/// </summary>
/// <param name="Parent">
/// A file name that may hold one <c>*</c>, which matches one or more characters and is the capture of the rule,
/// such as <c>*.razor</c>; without a <c>*</c> the rule names one file, such as <c>appsettings.json</c>.
/// </param>
/// <param name="Children">
/// The patterns of the names that nest under the parent. <c>${capture}</c> stands for the text
/// the <c>*</c> of the parent matched, and a <c>*</c> of a child matches any text, empty included,
/// so <c>${capture}.razor.cs</c> names <c>Counter.razor.cs</c> under <c>Counter.razor</c>. A parent with a <c>*</c>
/// needs <c>${capture}</c> in every child, and a parent without one allows none.
/// </param>
/// <remarks>
/// The syntax follows the <c>explorer.fileNesting.patterns</c> setting of VS Code, whose children are a comma-separated
/// string where these are a list. The record compares its list by reference.
/// </remarks>
public sealed record FileNestingRule(string Parent, IReadOnlyList<string> Children);
