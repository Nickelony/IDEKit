namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs an action on the coordinator's dispatcher, such as the UI thread, and returns a task that completes
/// after the action has run.
/// </summary>
/// <param name="action">
/// The action that reads or changes the coordinator's state or the members of a view without a dispatcher of its own.
/// </param>
internal delegate Task ViewActionDispatcher(Action action);
