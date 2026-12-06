using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Covers the hover controller's request at an offset of the host, which no pointer addresses, and the rest delay
/// that the controller forwards to its pointer source.
/// </summary>
public sealed partial class HoverControllerTests
{
	private static HoverDecision RequestAt(int offset) =>
		new()
		{
			ShouldRequestHover = true,
			RequestOffset = offset,
			CanShowHoverContent = true,
		};

	[TestMethod]
	public async Task RequestAsync_AtAnOffset_AsksTheProviderThereAndNeverReadsThePointer()
	{
		using var host = new HoverTestHost { BuildDecision = RequestAt };
		using HoverController controller = host.CreateController();

		await controller.RequestAsync(12, CancellationToken.None);

		Assert.AreSequenceEqual([12], host.RequestOffsets);
		Assert.HasCount(1, host.DisplayCalls);
		Assert.AreEqual("hover", host.DisplayCalls[0].HoverInfo?.Content);
		Assert.AreSequenceEqual([12], [.. host.DisplayOffsets]);
		Assert.AreEqual(0, host.PointerSource.ReadCount);
	}

	[TestMethod]
	public void RequestAsync_AtAnOffset_ShowsTheResultWhileThePointerIsAway()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var host = new HoverTestHost { BuildDecision = RequestAt, RequestHoverAsync = (_, _) => completion.Task };

		// The pointer reports no offset all the time, and the request does not depend on it.
		host.PointerSource.Offset = static () => null;

		using HoverController controller = host.CreateController();

		Task hoverTask = controller.RequestAsync(7, CancellationToken.None);

		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => hoverTask.IsCompleted);
		hoverTask.GetAwaiter().GetResult();

		Assert.HasCount(1, host.DisplayCalls);
		Assert.AreEqual("hover", host.DisplayCalls[0].HoverInfo?.Content);
		Assert.AreEqual(0, host.PointerSource.ReadCount);
	}

	[TestMethod]
	public void RequestAsync_AtAnOffset_RejectsTheResultOfAChangedContext()
	{
		var completion = new TaskCompletionSource<HoverInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);
		int contextVersion = 1;

		using var host = new HoverTestHost
		{
			BuildDecision = RequestAt,
			RequestHoverAsync = (_, _) => completion.Task,
			GetContextVersion = () => contextVersion,
		};

		using HoverController controller = host.CreateController();

		Task hoverTask = controller.RequestAsync(7, CancellationToken.None);

		// The text moved while the provider worked, so the result describes text that is gone.
		contextVersion = 2;

		completion.TrySetResult(new HoverInformation("hover") { SymbolName = "symbol" });
		host.Dispatcher.PumpUntil(() => hoverTask.IsCompleted);
		hoverTask.GetAwaiter().GetResult();

		Assert.AreSequenceEqual(Array.Empty<(HoverInformation?, Diagnostic?)>(), host.DisplayCalls);
	}

	[TestMethod]
	public async Task RequestAsync_AtAnOffsetWithoutARequest_ShowsTheDiagnosticFallbackAtThatOffset()
	{
		var diagnostic = new Diagnostic(DiagnosticSeverity.Warning, "Careful", new TextRange(3, 2));

		using var host = new HoverTestHost
		{
			BuildDecision = offset => new HoverDecision
			{
				ShouldRequestHover = false,
				RequestOffset = offset,
				CanShowDiagnosticFallback = true,
				Diagnostic = diagnostic,
			},
		};

		using HoverController controller = host.CreateController();

		await controller.RequestAsync(3, CancellationToken.None);

		Assert.AreSequenceEqual([], host.RequestOffsets);
		Assert.HasCount(1, host.DisplayCalls);
		Assert.AreSame(diagnostic, host.DisplayCalls[0].Diagnostic);
		Assert.AreEqual(0, host.PointerSource.ReadCount);
	}

	[TestMethod]
	public async Task RequestAsync_AtANegativeOffset_FaultsWithoutADecision()
	{
		using var host = new HoverTestHost { BuildDecision = RequestAt };
		using HoverController controller = host.CreateController();

		await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() => controller.RequestAsync(-1, CancellationToken.None));

		Assert.IsEmpty(host.DisplayCalls);
		Assert.IsEmpty(host.RequestOffsets);
	}

	[TestMethod]
	public async Task RequestAsync_AtAnOffsetForACanceledToken_EndsCanceledWithoutADecision()
	{
		using var host = new HoverTestHost { BuildDecision = RequestAt };
		using HoverController controller = host.CreateController();
		using var cancellation = new CancellationTokenSource();

		cancellation.Cancel();

		await Assert.ThrowsAsync<OperationCanceledException>(() => controller.RequestAsync(4, cancellation.Token));

		Assert.IsEmpty(host.DisplayCalls);
		Assert.IsEmpty(host.RequestOffsets);
	}

	[TestMethod]
	public async Task RequestAsync_AtAnOffsetWhosePointerIsAway_ShowsTheDiagnosticFallbackAfterAProviderFailure()
	{
		using var host = new HoverTestHost
		{
			BuildDecision = offset => CreateState(requestOffset: offset, canShowDiagnosticFallback: true, diagnosticInfo: CreateDiagnostic()),
			RequestHoverAsync = (_, _) => throw new InvalidOperationException("Hover failed."),
		};

		host.PointerSource.Offset = static () => null;

		using HoverController controller = host.CreateController();

		await controller.RequestAsync(7, CancellationToken.None);

		// The failure fallback is checked against the offset of the host, so the pointer being away does not drop it.
		Assert.HasCount(1, host.DisplayCalls);
		Assert.IsNull(host.DisplayCalls[0].HoverInfo);
		Assert.AreEqual("diagnostic", host.DisplayCalls[0].Diagnostic?.Message);
		Assert.AreEqual(0, host.PointerSource.ReadCount);
	}

	[TestMethod]
	public void RequestAsync_AtAnOffsetOffTheDispatcherThread_FaultsWithInvalidOperationException()
	{
		using var host = new HoverTestHost { BuildDecision = RequestAt };
		using HoverController controller = host.CreateController();

		Exception? failure = CaptureOffThreadFailure(() => controller.RequestAsync(4, CancellationToken.None).GetAwaiter().GetResult());

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
		Assert.IsEmpty(host.DisplayCalls);
	}

	[TestMethod]
	public async Task RequestAsync_AtAnOffsetAfterDisposal_ReportsNoDecision()
	{
		using var host = new HoverTestHost { BuildDecision = RequestAt };
		using HoverController controller = host.CreateController();

		controller.Dispose();
		await controller.RequestAsync(4, CancellationToken.None);

		Assert.IsEmpty(host.DisplayCalls);
		Assert.IsEmpty(host.RequestOffsets);
	}

	[TestMethod]
	public void RestDelay_ForwardsToThePointerSource()
	{
		using var host = new HoverTestHost();
		using HoverController controller = host.CreateController();

		Assert.IsNull(controller.RestDelay);

		controller.RestDelay = TimeSpan.FromMilliseconds(250.0);

		Assert.AreEqual(TimeSpan.FromMilliseconds(250.0), host.PointerSource.RestDelay);
		Assert.AreEqual(TimeSpan.FromMilliseconds(250.0), controller.RestDelay);

		controller.RestDelay = null;

		Assert.IsNull(host.PointerSource.RestDelay);
	}

	[TestMethod]
	public void RestDelay_Negative_ThrowsAndLeavesTheDelay()
	{
		using var host = new HoverTestHost();
		using HoverController controller = host.CreateController();

		controller.RestDelay = TimeSpan.FromMilliseconds(250.0);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => controller.RestDelay = TimeSpan.FromMilliseconds(-1.0));
		Assert.AreEqual(TimeSpan.FromMilliseconds(250.0), host.PointerSource.RestDelay);
	}

	[TestMethod]
	public void RestDelay_OffTheDispatcherThread_ThrowsInvalidOperationExceptionAndChangesNothing()
	{
		using var host = new HoverTestHost();
		using HoverController controller = host.CreateController();

		Exception? failure = CaptureOffThreadFailure(() => controller.RestDelay = TimeSpan.FromMilliseconds(250.0));

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
		Assert.IsNull(host.PointerSource.RestDelay);
	}

	[TestMethod]
	public void RestDelay_AfterDisposal_ChangesNothing()
	{
		using var host = new HoverTestHost();
		using HoverController controller = host.CreateController();

		controller.RestDelay = TimeSpan.FromMilliseconds(250.0);
		controller.Dispose();
		controller.RestDelay = TimeSpan.FromMilliseconds(900.0);

		Assert.AreEqual(TimeSpan.FromMilliseconds(250.0), host.PointerSource.RestDelay);

		// A disposed controller ignores the assignment on any thread, as its requests return without effect.
		Assert.IsNull(CaptureOffThreadFailure(() => controller.RestDelay = TimeSpan.FromMilliseconds(900.0)));
	}

	[TestMethod]
	public void RestDelay_OfASourceThatRequestsNothingItself_ReadsNullAndIgnoresTheAssignment()
	{
		using var host = new HoverTestHost();

		using var controller = new HoverController(new PointerOnlySource(), provider: null, host.CreateHooks(), host.Dispatcher);

		controller.RestDelay = TimeSpan.FromMilliseconds(250.0);

		Assert.IsNull(controller.RestDelay);
	}

	private sealed class PointerOnlySource : IHoverPointerSource
	{
		public int? GetHoveredOffset() => 5;

		public void Dispose() { }
	}
}
