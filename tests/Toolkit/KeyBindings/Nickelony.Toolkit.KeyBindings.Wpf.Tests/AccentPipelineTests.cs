using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Nickelony.Toolkit.KeyBindings.Testing;

using static Nickelony.Toolkit.KeyBindings.Testing.KeyBindingTestHelpers;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

/// <summary>
/// Drives the input pipeline of WPF with the raw reports that its window procedure would build for a dead key, so the
/// marking of the keys pressed while an accent is pending comes from WPF itself and not from a test helper.
/// </summary>
/// <remarks>
/// The reports go straight to <see cref="InputManager.ProcessInput"/> of a hidden window, which creates no window message and
/// moves no focus. WPF still reads the modifier state with <c>GetKeyState</c> on the test thread, and nothing else of the
/// machine. The report types are internal to WPF, so the test reaches them by reflection and fails with a clear message when
/// their shape changes.
/// </remarks>
[STATestClass]
public sealed class AccentPipelineTests
{
	private const int VirtualKeyCircumflex = 0xDD;
	private const int ScanCodeCircumflex = 0x1A;
	private const int VirtualKeyF5 = 0x74;
	private const int ScanCodeF5 = 0x3F;
	private const int VirtualKeyE = 0x45;
	private const int ScanCodeE = 0x12;

	private const char Circumflex = '^';
	private const char EWithCircumflex = '\u00EA';

	[TestMethod]
	public void TheKeysAfterAnUnconsumedDeadKey_ReachABindingAndTheNextCharacterStillComposes()
	{
		(KeyBindingDispatcher dispatcher, List<string> ran, _) = CreateDispatcher(CreateBoundService(KeyCode.F5));
		var outcomes = new List<KeyStrokeDispatchOutcome>();

		using var pipeline = new Pipeline();

		// The host handler: the key-down that WPF is about to route goes to the dispatcher, as a window handler would do it.
		pipeline.KeyDown += e =>
		{
			pipeline.Seen.Add((e.Key, e.GetPressedKey()));
			outcomes.Add(dispatcher.HandleKeyDown(e, context: null));
		};

		// The dead key itself carries its own key, and nothing binds it, so the accent starts.
		pipeline.PressKey(VirtualKeyCircumflex, ScanCodeCircumflex);
		pipeline.TypeCharacter(Circumflex, isDead: true);
		pipeline.ReleaseKey(VirtualKeyCircumflex, ScanCodeCircumflex);

		Assert.AreEqual((Key.OemCloseBrackets, Key.OemCloseBrackets), pipeline.Seen[0]);
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcomes[0]);

		// F5 types nothing, so the accent stays pending and WPF reports the key as DeadCharProcessed, each time.
		pipeline.PressKey(VirtualKeyF5, ScanCodeF5);
		pipeline.ReleaseKey(VirtualKeyF5, ScanCodeF5);
		pipeline.PressKey(VirtualKeyF5, ScanCodeF5);
		pipeline.ReleaseKey(VirtualKeyF5, ScanCodeF5);

		Assert.AreEqual((Key.DeadCharProcessed, Key.F5), pipeline.Seen[1]);
		Assert.AreEqual((Key.DeadCharProcessed, Key.F5), pipeline.Seen[2]);
		Assert.AreSequenceEqual([TestCommand.Build, TestCommand.Build], ran);

		// A key with no binding is left alone, so the character that Windows composes for it reaches the text input.
		pipeline.PressKey(VirtualKeyE, ScanCodeE);

		Assert.AreEqual((Key.DeadCharProcessed, Key.E), pipeline.Seen[3]);
		Assert.AreEqual(KeyStrokeDispatchOutcome.NotHandled, outcomes[3]);

		// The message loop translates a key-down into WM_CHAR only when nothing handled it, so the report follows the outcome.
		if (outcomes[3] == KeyStrokeDispatchOutcome.NotHandled)
			pipeline.TypeCharacter(EWithCircumflex, isDead: false);

		pipeline.ReleaseKey(VirtualKeyE, ScanCodeE);

		Assert.AreSequenceEqual([TestCommand.Build, TestCommand.Build], ran);
		Assert.IsTrue(pipeline.TextInputs.Contains(EWithCircumflex.ToString()), "The composed character reaches the text input.");
	}

	private static KeyBindingService CreateBoundService(KeyCode key)
	{
		return CreateService(
			catalog: new KeyBindingCatalog([
				new KeyBindingDescriptor(TestCommand.Build, KeyBindingRemappingPolicy.Remappable, new KeyStroke(key, KeyModifiers.None)),
			])
		);
	}

	/// <summary>A hidden window, and the helpers that feed it raw keyboard and text reports.</summary>
	private sealed class Pipeline : IDisposable
	{
		private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

		private readonly HwndSource _source;

		private readonly Type _rawKeyboardReport = GetCoreType("RawKeyboardInputReport");
		private readonly Type _rawTextReport = GetCoreType("RawTextInputReport");
		private readonly Type _rawKeyboardActions = GetCoreType("RawKeyboardActions");
		private readonly Type _reportArgs = GetCoreType("InputReportEventArgs");

		private readonly RoutedEvent _previewInputReport;

		internal Pipeline()
		{
			_source = new HwndSource(new HwndSourceParameters("AccentPipelineTests") { WindowStyle = 0 });
			_source.RootVisual = new Canvas();

			InputManager.Current.PostProcessInput += OnPostProcessInput;

			_previewInputReport = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", AnyMember)!.GetValue(null)!;
		}

		/// <summary>Raised for each key-down that WPF is about to route, after WPF marked it, so a handler reads what a host reads.</summary>
		internal event Action<KeyEventArgs>? KeyDown;

		/// <summary>The text of each text-input event that WPF composed.</summary>
		internal List<string> TextInputs { get; } = [];

		/// <summary>The key of each key-down as the event reports it, then as <see cref="KeyEventArgsExtensions.GetPressedKey"/> reads it.</summary>
		internal List<(Key Key, Key Pressed)> Seen { get; } = [];

		internal void PressKey(int virtualKey, int scanCode) => SendKey(virtualKey, scanCode, "Activate, KeyDown");
		internal void ReleaseKey(int virtualKey, int scanCode) => SendKey(virtualKey, scanCode, "KeyUp");

		internal void TypeCharacter(char character, bool isDead)
		{
			ConstructorInfo constructor = _rawTextReport.GetConstructors(AnyMember)[0];
			Send(constructor.Invoke([_source, InputMode.Foreground, Environment.TickCount, isDead, false, false, character]));
		}

		public void Dispose()
		{
			InputManager.Current.PostProcessInput -= OnPostProcessInput;

			// Only a Deactivate report clears the active source of the keyboard device, which would otherwise outlive the window.
			SendKey(0, 0, "Deactivate");

			_source.Dispose();
		}

		private void OnPostProcessInput(object sender, ProcessInputEventArgs e)
		{
			if (e.StagingItem.Input is KeyEventArgs keyArgs && keyArgs.RoutedEvent == Keyboard.PreviewKeyDownEvent)
				KeyDown?.Invoke(keyArgs);
			else if (e.StagingItem.Input is TextCompositionEventArgs textArgs && textArgs.RoutedEvent == TextCompositionManager.TextInputEvent)
				TextInputs.Add(textArgs.Text);
		}

		private void SendKey(int virtualKey, int scanCode, string actions)
		{
			ConstructorInfo constructor = _rawKeyboardReport.GetConstructors(AnyMember)[0];
			object action = Enum.Parse(_rawKeyboardActions, actions);

			Send(constructor.Invoke([_source, InputMode.Foreground, Environment.TickCount, action, scanCode, false, false, virtualKey, IntPtr.Zero]));
		}

		private void Send(object report)
		{
			ConstructorInfo constructor = _reportArgs.GetConstructors(AnyMember)[0];
			var args = (InputEventArgs)constructor.Invoke([null, report]);

			args.RoutedEvent = _previewInputReport;
			InputManager.Current.ProcessInput(args);
		}

		private static Type GetCoreType(string name)
		{
			Type? type = typeof(Keyboard).Assembly.GetType($"System.Windows.Input.{name}");

			Assert.IsNotNull(type, $"WPF's {name} internals changed.");

			return type;
		}
	}
}
