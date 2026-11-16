namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Groups the command callbacks a <see cref="KeyBindingDispatcher"/> invokes for a resolved chord.</summary>
/// <param name="CanRunCommand">
/// Determines whether the command with an id may currently run. A command that cannot run does not swallow its stroke,
/// and neither does the first stroke of a chord that only such commands can complete.
/// </param>
/// <param name="RunCommand">Starts the command with an id once a chord resolves to a command that can run.</param>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Bundling the callbacks prevents the dispatcher constructor from swapping them by position. The constructor rejects
/// a bundle whose callback is <see langword="null"/>, including a <see langword="default"/> instance.
/// </description>
/// </item>
/// <item>
/// <description>
/// The dispatcher calls <paramref name="CanRunCommand"/> synchronously from <c>Dispatch</c>, for the command
/// a completed chord resolves to and, when a stroke starts or continues a longer chord, for the commands that chord
/// can still complete, until one returns <see langword="true"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A stroke can therefore reach <paramref name="CanRunCommand"/> for several commands that do not run,
/// so it should stay cheap and free of side effects.
/// </description>
/// </item>
/// <item>
/// <description>
/// The dispatcher calls <paramref name="RunCommand"/> synchronously from <c>Dispatch</c> as well,
/// before <c>Dispatch</c> returns <see cref="KeyStrokeDispatchOutcome.Dispatched"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Both callbacks run on the thread that calls <c>Dispatch</c>, so a callback that does long work starts it and returns
/// instead of holding up the key event.
/// </description>
/// </item>
/// </list>
/// </remarks>
public readonly record struct KeyBindingDispatcherHooks(Func<string, bool> CanRunCommand, Action<string> RunCommand);
