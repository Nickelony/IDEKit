namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="MergePanelTestsBase"/> scenarios; it runs on an STA thread and shows
/// the panel in a real window.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class MergePanelTests : MergePanelTestsBase;
