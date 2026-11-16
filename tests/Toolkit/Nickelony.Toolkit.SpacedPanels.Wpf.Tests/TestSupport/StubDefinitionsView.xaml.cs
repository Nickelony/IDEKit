using System.Windows.Controls;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>
/// A compiled XAML page whose grids take the shorthand definitions and the element form, so a test sees the markup
/// compiler accept both.
/// </summary>
public partial class StubDefinitionsView : UserControl
{
	public StubDefinitionsView() => InitializeComponent();

	internal SpacedGrid Shorthand => Definitions;

	internal SpacedGrid ElementForm => Elements;
}
