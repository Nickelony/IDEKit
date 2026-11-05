namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs an action where view access is legal, such as on the UI thread, and returns a task that completes after the action has run.
/// </summary>
/// <param name="action">The action that reads or changes view members.</param>
internal delegate Task ViewActionDispatcher(Action action);
