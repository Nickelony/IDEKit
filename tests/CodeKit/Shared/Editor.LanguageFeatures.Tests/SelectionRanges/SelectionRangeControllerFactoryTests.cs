using Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Verifies that the selection of a text editor grows and shrinks along the ranges of a provider.</summary>
/// <remarks>
/// The editors are never shown in a window, so the class also runs in a headless leg.
/// </remarks>
[STATestClass]
public sealed class SelectionRangeControllerFactoryTests
{
	private const string Source = "print(add(1, two))";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("selection-wiring-test.lua");

	[TestMethod]
	public async Task ExpandAsync_SelectsTheEnclosingRangesOfTheProviderOneStepAtATime_AndShrinkGoesBack()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 15;
		var provider = new ScriptedProvider(new TextRange(14, 3), new TextRange(10, 7), new TextRange(0, 18));

		using SelectionRangeController controller = SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), DocumentUri, provider);

		Assert.IsTrue(await controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual((14, 3), (editor.SelectionStart, editor.SelectionLength));
		Assert.AreEqual(Source, provider.LastRequest?.DocumentText);
		Assert.AreEqual(15, provider.LastRequest?.Offset);

		Assert.IsTrue(await controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual((10, 7), (editor.SelectionStart, editor.SelectionLength));

		Assert.IsTrue(controller.Shrink());
		Assert.AreEqual((14, 3), (editor.SelectionStart, editor.SelectionLength));

		Assert.IsTrue(controller.Shrink());
		Assert.IsTrue(editor.TextArea.Selection.IsEmpty);
		Assert.AreEqual(15, editor.CaretOffset);
	}

	[TestMethod]
	public async Task AnEditOfTheDocument_EndsTheSteps()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 15;
		var provider = new ScriptedProvider(new TextRange(14, 3), new TextRange(0, 18));

		using SelectionRangeController controller = SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), DocumentUri, provider);

		await controller.ExpandAsync(TestContext.CancellationToken);
		Assert.IsTrue(controller.CanShrink);

		editor.Document.Insert(0, " ");

		Assert.IsFalse(controller.CanShrink);
	}

	[TestMethod]
	public async Task ReplacingTheDocument_RetiresTheController_AndDisposeDetaches()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		editor.CaretOffset = 15;
		var provider = new ScriptedProvider(new TextRange(14, 3));

		SelectionRangeController controller = SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), DocumentUri, provider);

		editor.Document = new TextDocument(Source);
		editor.CaretOffset = 15;

		Assert.IsFalse(await controller.ExpandAsync(TestContext.CancellationToken));
		Assert.IsNull(provider.LastRequest);

		controller.Dispose();
		controller.Dispose();
	}

	[TestMethod]
	public void Create_RejectsMissingArguments()
	{
		TextEditor editor = TestHost.CreateEditor(Source);
		var provider = new ScriptedProvider();

		Assert.ThrowsExactly<ArgumentNullException>(() => SelectionRangeControllerFactory.Create(null!, DocumentUri, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), null!, provider));
		Assert.ThrowsExactly<ArgumentNullException>(() => SelectionRangeControllerFactory.Create(editor.GetCodeEditor(), DocumentUri, null!));
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed class ScriptedProvider(params TextRange[] chain) : ISelectionRangeProvider
	{
		internal SelectionRangeRequest? LastRequest { get; private set; }

		public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default)
		{
			LastRequest = request;
			return Task.FromResult<IReadOnlyList<TextRange>>(chain);
		}
	}
}
