namespace Nickelony.CodeKit.Documents.Views.Layout;

/// <summary>The open tabs that one group of a saved state takes.</summary>
/// <param name="SavedGroupId">The <see cref="EditorGroup.Id"/> that the saved state gave the group.</param>
/// <param name="Tabs">The tabs in strip order.</param>
/// <param name="RecentTabs">The same tabs from the one shown most recently to the one shown least recently.</param>
internal sealed record EditorGroupPlacement(string SavedGroupId, IReadOnlyList<EditorTab> Tabs, IReadOnlyList<EditorTab> RecentTabs);
