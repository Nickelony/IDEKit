using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

/// <summary>
/// The AvalonEdit binding of the shared <see cref="LineStatusMarginBaseTestsBase"/> margin scenarios;
/// it supplies the WPF draw pass, arranged-width, and dispatcher-pump hooks.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class LineStatusMarginBaseTests : LineStatusMarginBaseTestsBase
{
	protected override void RunDrawPass(TextEditor editor, LineStatusMarginBase margin) => TestBitmapRendering.RenderToBitmap(editor);

	protected override double GetArrangedWidth(LineStatusMarginBase margin) => margin.ActualWidth;

	protected override void PumpRenderFrame() => WpfTestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Render);
}
