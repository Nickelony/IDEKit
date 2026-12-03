using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class StickyScrollControllerTests
{
	// Lines of the host text: 0 "-- header", 1 "function f()", 2-3 its body, 4 "end", 5 "function g()", 6 its body, 7 "end".

	[TestMethod]
	public void HandleViewportChanged_InsideAFunction_ShowsItsHeader()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleViewportChanged(2);

		IReadOnlyList<StickyScrollHeader> headers = Assert.ContainsSingle(shown.Headers);

		Assert.HasCount(2, headers);
		Assert.AreEqual("function f()", headers[0].Text);
		Assert.AreEqual(1, headers[0].LineIndex);
		Assert.AreEqual("  local inner = 1", headers[1].Text);
		Assert.AreEqual(2, headers[1].LineIndex);
	}

	[TestMethod]
	public void HandleViewportChanged_WithinTheSameScope_ShowsNothingNew()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleViewportChanged(3);
		shown.Controller.HandleViewportChanged(4);

		Assert.HasCount(1, shown.Headers);
	}

	[TestMethod]
	public void HandleViewportChanged_OutOfTheScope_ShowsNoHeaders()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleViewportChanged(3);
		shown.Controller.HandleViewportChanged(0);

		Assert.HasCount(2, shown.Headers);
		Assert.IsEmpty(shown.Headers[1]);
	}

	[TestMethod]
	public void Pick_ShownHeader_ScrollsToItsLine()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleViewportChanged(3);

		Assert.IsTrue(shown.Controller.Pick(shown.Headers[0][0]));
		Assert.AreEqual(1, Assert.ContainsSingle(shown.Scrolls));
	}

	[TestMethod]
	public void Pick_ANestedHeader_LandsBelowTheHeadersOfTheScopesAroundIt()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleViewportChanged(2);

		// The nested header is on line 2 and one header stays pinned above it, so the view scrolls to line 1.
		Assert.IsTrue(shown.Controller.Pick(shown.Headers[0][1]));
		Assert.AreEqual(1, Assert.ContainsSingle(shown.Scrolls));
	}

	[TestMethod]
	public void Pick_HeaderThatIsNotShown_ScrollsNothing()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		Assert.IsFalse(shown.Controller.Pick(new StickyScrollHeader(host.G, LineIndex: 5, Text: "function g()")));
		Assert.IsEmpty(shown.Scrolls);
	}

	[TestMethod]
	public void Options_MaxLines_LimitsTheHeaders()
	{
		using var host = new DocumentSymbolControllerTestHost();
		var headers = new List<IReadOnlyList<StickyScrollHeader>>();

		using var controller = new StickyScrollController(
			host.Controller,
			new StickyScrollControllerHooks(headers.Add, _ => { }),

			StickyScrollControllerOptions.Default with
			{
				MaxLines = 1,
			}
		);

		controller.HandleViewportChanged(3);

		Assert.HasCount(1, Assert.ContainsSingle(headers));
	}

	[TestMethod]
	public void Options_MaxLines_RejectsAValueThatIsNotPositive()
	{
		Assert.AreEqual(5, StickyScrollControllerOptions.Default.MaxLines);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StickyScrollControllerOptions.Default with { MaxLines = 0 });
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheSymbols_AndCallsDetachOnce()
	{
		using var host = new DocumentSymbolControllerTestHost();
		var shown = new Shown(host);

		shown.Controller.Dispose();
		shown.Controller.Dispose();

		shown.Controller.HandleViewportChanged(3);

		Assert.IsEmpty(shown.Headers);
		Assert.AreEqual(1, shown.DetachCount);
	}

	[TestMethod]
	public void Creation_NullArguments_Throw()
	{
		using var host = new DocumentSymbolControllerTestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() => new StickyScrollController(null!, new StickyScrollControllerHooks(_ => { }, _ => { })));
		Assert.ThrowsExactly<ArgumentNullException>(() => new StickyScrollController(host.Controller, default));
	}

	private sealed class Shown : IDisposable
	{
		internal Shown(DocumentSymbolControllerTestHost host)
		{
			Controller = new StickyScrollController(
				host.Controller,
				new StickyScrollControllerHooks(Headers.Add, Scrolls.Add, Detach: () => DetachCount++)
			);
		}

		internal StickyScrollController Controller { get; }

		internal List<IReadOnlyList<StickyScrollHeader>> Headers { get; } = [];

		internal List<int> Scrolls { get; } = [];

		internal int DetachCount { get; private set; }

		public void Dispose() => Controller.Dispose();
	}
}
