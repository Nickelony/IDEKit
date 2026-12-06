using Nickelony.Toolkit.SingleInstance;

// A desktop application of an install, reduced to what a request to close reaches: it owns a name, listens for the request and answers it.
// The first argument is the name. --unsaved <document> refuses to close because that document has unsaved work, --no-handler listens for no
// request, --stay agrees and keeps running, --hang never answers, and with none of them the application agrees and exits.

string appName = args[0];
string? unsavedDocument = ArgumentAfter("--unsaved");

bool listens = !args.Contains("--no-handler", StringComparer.Ordinal);
bool stays = args.Contains("--stay", StringComparer.Ordinal);
bool hangs = args.Contains("--hang", StringComparer.Ordinal);

using var exited = new ManualResetEventSlim();

Func<string, CancellationToken, Task<SingleInstanceCloseDecision>>? handler = null;

if (listens)
{
	handler = async (reason, cancellationToken) =>
	{
		Console.Out.WriteLine($"asked: {reason}");
		Console.Out.Flush();

		if (hangs)
			await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

		if (unsavedDocument is not null)
			return SingleInstanceCloseDecision.Refuse($"{unsavedDocument} has unsaved work");

		return SingleInstanceCloseDecision.Agree(stays ? static () => { } : exited.Set);
	};
}

SingleInstanceAcquireResult acquired = SingleInstanceGate.Acquire(appName, new SingleInstanceGateOptions { HandleCloseRequestAsync = handler });

if (acquired.Gate is not { } gate)
	return 1;

Console.Out.WriteLine("ready");
Console.Out.Flush();

using (gate)
{
	// The test kills the process when it is done with it, and this wait only keeps a forgotten process from running for ever.
	exited.Wait(TimeSpan.FromMinutes(2));
}

return 0;

string? ArgumentAfter(string name)
{
	int index = Array.IndexOf(args, name);
	return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
