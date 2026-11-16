using BenchmarkDotNet.Configs;

namespace Nickelony.Benchmarks;

/// <summary>The configuration every benchmark class runs under.</summary>
/// <remarks>
/// Results go to <c>artifacts/benchmarks</c> below the repository root, which git ignores, so a run leaves the working
/// tree clean.
/// </remarks>
internal static class BenchmarkConfiguration
{
	internal static IConfig Create() => DefaultConfig.Instance.WithArtifactsPath(ResultsFolder());

	private static string ResultsFolder()
	{
		for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
		{
			if (File.Exists(Path.Combine(directory.FullName, "Nickelony.slnx")))
				return Path.Combine(directory.FullName, "artifacts", "benchmarks");
		}

		return Path.Combine(Environment.CurrentDirectory, "BenchmarkDotNet.Artifacts");
	}
}
