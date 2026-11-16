namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>A process-handle factory that records requests and returns the handle that its delegate produces.</summary>
internal sealed class FakeProcessHandleFactory : IProcessHandleFactory
{
	private readonly Func<ProcessRunRequest, IProcessHandle?> _start;

	public FakeProcessHandleFactory(Func<ProcessRunRequest, IProcessHandle?> start) => _start = start;

	public ProcessRunRequest? LastRequest { get; private set; }

	public ProcessRunnerOptions? LastOptions { get; private set; }

	public int CreateCalls { get; private set; }

	/// <summary>
	/// The scope that every created handle hands out, or <see langword="null"/> for a factory that binds
	/// no descendants.
	/// </summary>
	public IDisposable? DescendantScope { get; init; }

	public IProcessHandle? Create(ProcessRunRequest request, ProcessRunnerOptions options, out IDisposable? descendantScope)
	{
		CreateCalls++;
		LastRequest = request;
		LastOptions = options;

		descendantScope = DescendantScope;

		return _start(request);
	}
}
