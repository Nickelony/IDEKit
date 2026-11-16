using Nickelony.Toolkit.KeyBindings.Testing;
using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins how a gesture binds and dispatches through the service, its contexts and its conflict rules
/// like any other chord.
/// </summary>
[TestClass]
public sealed class KeyBindingDispatcherGestureTests
{
	private static readonly KeyStroke s_controlClick = new(KeyCode.MouseLeft, KeyModifiers.Control);
	private static readonly KeyStroke s_middleClick = new(KeyCode.MouseMiddle, KeyModifiers.None);
	private static readonly KeyStroke s_doubleShift = new(KeyCode.ShiftDoubleTap, KeyModifiers.None);

	private static KeyBindingCatalog CreateGestureCatalog()
	{
		return new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.GoToDefinition, KeyBindingRemappingPolicy.Remappable, s_controlClick, s_middleClick),
			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, s_doubleShift),
			new KeyBindingDescriptor(TestCommand.Save, KeyBindingRemappingPolicy.Remappable, new KeyStroke(KeyCode.S, KeyModifiers.Control)),

			new KeyBindingDescriptor(
				TestCommand.SaveAll,
				KeyBindingRemappingPolicy.Remappable,
				new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.None))
			),
		]);
	}

	[TestMethod]
	public void Dispatch_AGestureBoundToACommand_RunsIt()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(catalog: CreateGestureCatalog()));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(s_controlClick, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(s_middleClick, null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(s_doubleShift, null));

		Assert.AreSequenceEqual([TestCommand.GoToDefinition, TestCommand.GoToDefinition, TestCommand.Find], ran);
	}

	[TestMethod]
	public void Dispatch_AnUnboundGesture_IsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(catalog: CreateGestureCatalog()));

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Alt), null));
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.MouseLeft, KeyModifiers.None), null));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_AGestureThatCannotRun_IsNotHandled()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(catalog: CreateGestureCatalog()), canRun: _ => false);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(s_controlClick, null));
		Assert.IsEmpty(ran);
	}

	[TestMethod]
	public void Dispatch_AGestureInTheMiddleOfAChord_EndsTheChordAndResolvesAlone()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(catalog: CreateGestureCatalog()));

		Assert.AreEqual(KeyStrokeDispatchOutcome.Pending, dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null));
		Assert.IsTrue(dispatcher.HasPendingChord);

		Assert.AreEqual(KeyStrokeDispatchOutcome.Dispatched, dispatcher.Dispatch(s_middleClick, null));
		Assert.IsFalse(dispatcher.HasPendingChord);
		Assert.AreSequenceEqual([TestCommand.GoToDefinition], ran);

		// The chord that the click ended does not complete from its second stroke.
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.S, KeyModifiers.None), null));
	}

	[TestMethod]
	public void Dispatch_AnUnboundGestureInTheMiddleOfAChord_AlsoEndsIt()
	{
		(KeyBindingDispatcher dispatcher, _, _) = CreateDispatcher(CreateService(catalog: CreateGestureCatalog()));

		dispatcher.Dispatch(new KeyStroke(KeyCode.K, KeyModifiers.Control), null);

		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, dispatcher.Dispatch(new KeyStroke(KeyCode.MouseRight, KeyModifiers.None), null));
		Assert.IsFalse(dispatcher.HasPendingChord);
	}

	[TestMethod]
	public void TheSameGestureInTwoContexts_IsLegal_AndEachContextRunsItsOwnCommand()
	{
		var catalog = new KeyBindingCatalog([
			new KeyBindingDescriptor(TestCommand.GoToDefinition, KeyBindingRemappingPolicy.Remappable, s_middleClick) { Context = GeometryContext },
			new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, s_middleClick) { Context = TextureContext },
		]);

		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateService(catalog: catalog));

		dispatcher.Dispatch(s_middleClick, GeometryContext);
		dispatcher.Dispatch(s_middleClick, TextureContext);
		dispatcher.Dispatch(s_middleClick, null);

		Assert.AreSequenceEqual([TestCommand.GoToDefinition, TestCommand.Find], ran);
	}

	[TestMethod]
	public void ADefaultGestureTwoCommandsClaimInCoActiveContexts_IsRefusedByTheCatalog()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.GoToDefinition, KeyBindingRemappingPolicy.Remappable, s_controlClick),
				new KeyBindingDescriptor(TestCommand.Find, KeyBindingRemappingPolicy.Remappable, s_controlClick) { Context = GeometryContext },
			])
		);
	}

	[TestMethod]
	public async Task ApplyAsync_AGestureAnotherCommandOwns_IsAConflictUnlessTheCallerTakesItOver()
	{
		KeyBindingService service = CreateService(catalog: CreateGestureCatalog());

		Assert.AreEqual(KeyBindingOutcome.Conflict, service.Validate(TestCommand.Save, [s_controlClick]));
		Assert.AreEqual(KeyBindingOutcome.Conflict, await service.ApplyAsync(TestCommand.Save, [s_controlClick]));

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Save, [s_controlClick], KeyBindingConflictPolicy.Replace));
		Assert.IsTrue(service.TryGetCommandId(s_controlClick, null, out string? owner));
		Assert.AreEqual(TestCommand.Save, owner);
		Assert.AreSequenceEqual([s_middleClick], service.GetBindings(TestCommand.GoToDefinition).Select(chord => chord.Strokes[0]));
	}

	[TestMethod]
	public async Task ApplyAsync_AGestureForAnotherCommand_BindsItAndPersistsIt()
	{
		KeyBindingOverrides? saved = null;

		KeyBindingService service = CreateService(saveOverrides: snapshot =>
		{
			saved = snapshot;
			return true;
		});

		var alt = new KeyStroke(KeyCode.MouseLeft, KeyModifiers.Alt);

		Assert.AreEqual(KeyBindingOutcome.Succeeded, await service.ApplyAsync(TestCommand.Build, [alt]));
		Assert.IsTrue(service.TryGetCommandId(alt, null, out string? commandId));
		Assert.AreEqual(TestCommand.Build, commandId);
		Assert.AreEqual("MouseLeft", saved?.Entries.Single().Bindings.Single().Strokes.Single().KeyName);
	}
}
