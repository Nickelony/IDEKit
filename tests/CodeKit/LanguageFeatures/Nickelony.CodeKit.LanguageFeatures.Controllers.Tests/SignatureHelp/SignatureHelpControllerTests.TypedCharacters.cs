using Nickelony.CodeKit.LanguageFeatures.Controllers.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.Testing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

public sealed partial class SignatureHelpControllerTests
{
	private static readonly SignatureHelpControllerOptions s_oneMillisecondDebounce = SignatureHelpControllerOptions.Default with
	{
		RequestDebounceDelay = TimeSpan.FromMilliseconds(1.0),
	};

	[TestMethod]
	public void HandleCharacterTyped_TriggerCharacter_SchedulesATriggerCharacterRequestAtTheCaret()
	{
		using var host = new SignatureHelpTestHost { GetCurrentCaretOffset = () => 7 };
		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["(", ","]);

		controller.HandleCharacterTyped('(');

		Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));

		Assert.AreSequenceEqual([7], host.RequestOffsets);
		Assert.AreEqual(SignatureHelpTriggerKind.TriggerCharacter, host.Contexts[0].TriggerKind);
		Assert.AreEqual("(", host.Contexts[0].TriggerCharacter);
		Assert.IsFalse(host.Contexts[0].IsRetrigger);
	}

	[TestMethod]
	public void HandleCharacterTyped_CharacterTheProviderDoesNotName_SchedulesNothing()
	{
		using var host = new SignatureHelpTestHost();
		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["("], retriggerCharacters: [","]);

		controller.HandleCharacterTyped('x');

		// A retrigger character does nothing while nothing is visible, so the comma is not named for this state either.
		controller.HandleCharacterTyped(',');

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));

		Assert.AreSequenceEqual([], host.RequestOffsets);
	}

	[TestMethod]
	public void HandleCharacterTyped_ProviderThatThrowsWhileNamingItsCharacters_SchedulesNothingAndLogsTheFault()
	{
		var logger = new RecordingLogger();
		using var host = new SignatureHelpTestHost();

		using var controller = new SignatureHelpController(
			getCaretOffset: () => host.GetCurrentCaretOffset(),
			provider: new ThrowingCharacterProvider(),
			hooks: host.CreateHooks(),
			dispatcher: host.Dispatcher,
			options: s_oneMillisecondDebounce,
			logger
		);

		controller.HandleCharacterTyped('(');

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
		Assert.HasCount(1, logger.Entries);
	}

	[TestMethod]
	public void ScheduleRequest_CaretReaderThatThrows_SchedulesNothingAndLogsTheFault()
	{
		var logger = new RecordingLogger();

		using var host = new SignatureHelpTestHost
		{
			GetCurrentCaretOffset = () => throw new InvalidOperationException("The editor is closing."),
		};

		using SignatureHelpController controller = host.CreateController(logger: logger);

		controller.ScheduleRequest();

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
		Assert.HasCount(1, logger.Entries);
	}

	[TestMethod]
	public async Task HandleCharacterTyped_RetriggerCharacterWhileVisible_RefreshesTheSignatureHelp()
	{
		using var host = new SignatureHelpTestHost
		{
			GetCurrentCaretOffset = () => 5,
			RequestSignatureHelpAsync = (_, _, _) => Task.FromResult<SignatureHelpInformation?>(CreateDefaultSignatureHelp()),
		};

		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["("], retriggerCharacters: [","]);

		await controller.RequestAsync(5, cancellationToken: TestContext.CancellationToken);

		Assert.IsTrue(controller.CurrentPresentation.IsVisible);

		controller.HandleCharacterTyped(',');
		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));

		// The refresh is marked as a retrigger of the visible payload, and it carries the typed character.
		Assert.HasCount(2, host.Contexts);
		Assert.AreEqual(SignatureHelpTriggerKind.TriggerCharacter, host.Contexts[1].TriggerKind);
		Assert.AreEqual(",", host.Contexts[1].TriggerCharacter);
		Assert.IsTrue(host.Contexts[1].IsRetrigger);
	}

	[TestMethod]
	public async Task HandleCharacterTyped_TriggerCharacterWhileVisible_RefreshesTheSignatureHelp()
	{
		using var host = new SignatureHelpTestHost
		{
			GetCurrentCaretOffset = () => 5,
			RequestSignatureHelpAsync = (_, _, _) => Task.FromResult<SignatureHelpInformation?>(CreateDefaultSignatureHelp()),
		};

		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["("]);

		await controller.RequestAsync(5, cancellationToken: TestContext.CancellationToken);

		controller.HandleCharacterTyped('(');
		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));

		Assert.HasCount(2, host.Contexts);
		Assert.AreEqual("(", host.Contexts[1].TriggerCharacter);
		Assert.IsTrue(host.Contexts[1].IsRetrigger);
	}

	[TestMethod]
	public void HandleCharacterTyped_EntryLongerThanOneCharacter_NeverMatches()
	{
		using var host = new SignatureHelpTestHost();
		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["(("]);

		controller.HandleCharacterTyped('(');

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_ProviderWithoutTriggerCharacters_DoesNothing()
	{
		using var host = new SignatureHelpTestHost();
		using SignatureHelpController controller = host.CreateController(s_oneMillisecondDebounce);

		controller.HandleCharacterTyped('(');

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_CharactersThatArriveLater_AreReadWhenTheCharacterIsTyped()
	{
		using var host = new SignatureHelpTestHost();

		var provider = new CharacterProvider(host, triggerCharacters: []);

		using SignatureHelpController controller = CreateController(host, provider);

		controller.HandleCharacterTyped('(');

		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);

		provider.TriggerCharacters = ["("];

		controller.HandleCharacterTyped('(');

		Assert.IsTrue(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_AfterDisposal_SchedulesNothingFromAnyThread()
	{
		using var host = new SignatureHelpTestHost();

		SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["("]);
		controller.Dispose();

		Exception? failure = CaptureOffThreadFailure(() => controller.HandleCharacterTyped('('));

		Assert.IsNull(failure);
		Assert.IsFalse(controller.CurrentPresentation.IsRequestScheduled);
	}

	[TestMethod]
	public void HandleCharacterTyped_OffTheDispatcherThread_ThrowsInvalidOperationException()
	{
		using var host = new SignatureHelpTestHost();
		using SignatureHelpController controller = CreateControllerOverCharacters(host, triggerCharacters: ["("]);

		Exception? failure = CaptureOffThreadFailure(() => controller.HandleCharacterTyped('('));

		Assert.IsInstanceOfType<InvalidOperationException>(failure);
	}

	private static SignatureHelpController CreateControllerOverCharacters(
		SignatureHelpTestHost host,
		IReadOnlyList<string> triggerCharacters,
		IReadOnlyList<string>? retriggerCharacters = null
	)
	{
		return CreateController(host, new CharacterProvider(host, triggerCharacters, retriggerCharacters ?? []));
	}

	private static SignatureHelpController CreateController(SignatureHelpTestHost host, ISignatureHelpProvider provider)
	{
		return new SignatureHelpController(
			getCaretOffset: () => host.GetCurrentCaretOffset(),
			provider,
			hooks: host.CreateHooks(),
			dispatcher: host.Dispatcher,
			options: s_oneMillisecondDebounce
		);
	}

	private sealed class ThrowingCharacterProvider : ISignatureHelpProvider, ISignatureHelpTriggerCharacters
	{
		public IReadOnlyList<string> TriggerCharacters => throw new InvalidOperationException("The server is not ready.");

		public IReadOnlyList<string> RetriggerCharacters => [];

		public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default) =>
			Task.FromResult<SignatureHelpInformation?>(null);
	}

	// Answers through the host and names the characters, so the typed-character decision runs without an editor.
	private sealed class CharacterProvider(
		SignatureHelpTestHost host,
		IReadOnlyList<string> triggerCharacters,
		IReadOnlyList<string>? retriggerCharacters = null
	) : ISignatureHelpProvider, ISignatureHelpTriggerCharacters
	{
		public IReadOnlyList<string> TriggerCharacters { get; set; } = triggerCharacters;

		public IReadOnlyList<string> RetriggerCharacters { get; } = retriggerCharacters ?? [];

		public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default) =>
			host.GetSignatureHelpAsync(request, cancellationToken);
	}
}
