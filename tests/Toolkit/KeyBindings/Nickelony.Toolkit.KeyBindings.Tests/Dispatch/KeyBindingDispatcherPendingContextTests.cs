using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers the context a buffered chord was started under, which a host with its own routing policy reads.
/// </summary>
[TestClass]
public sealed class KeyBindingDispatcherPendingContextTests
{
	[TestMethod]
	public void PendingContext_FollowsTheContextOfTheBufferedChord_AndClearsWhenTheChordEnds()
	{
		KeyBindingService service = CreateChordService();
		var dispatcher = new KeyBindingDispatcher(service, new KeyBindingDispatcherHooks(_ => true, _ => { }));

		Assert.IsNull(dispatcher.PendingContext);

		KeyStrokeDispatchOutcome first = dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), GeometryContext);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, first);
		Assert.AreEqual(GeometryContext, dispatcher.PendingContext);

		dispatcher.CancelPendingChord();

		Assert.IsNull(dispatcher.PendingContext);
	}
}
