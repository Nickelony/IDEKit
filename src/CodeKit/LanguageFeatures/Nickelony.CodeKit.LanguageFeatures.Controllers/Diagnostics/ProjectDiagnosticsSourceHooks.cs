using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Groups the required host hook used by the <see cref="ProjectDiagnosticsSource"/>.</summary>
/// <param name="AnalyzeAsync">
/// Analyzes the whole project and returns the diagnostics of each document, keyed by document URI;
/// a document that is omitted or empty has none. The source cancels its token when a later change supersedes the run
/// or the source is disposed.
/// </param>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The source calls the hook on the dispatcher thread, on the turn that starts the run, and does not move
/// the call off the dispatcher. The hook captures synchronously the text it needs, such as the text of the editors,
/// which an editor allows only on its own thread, and then offloads the work itself. The source knows no paths
/// and no buffers.
/// </description>
/// </item>
/// <item>
/// <description>
/// The source does not call the hook again until the task of the earlier call completes,
/// even when it canceled that call. So a hook that ignores its token never runs twice at once and needs no reentrancy.
/// </description>
/// </item>
/// <item>
/// <description>
/// A result that is <see langword="null"/>, a <see langword="null"/> list
/// or entry in it, a <see langword="null"/> task, a thrown exception, and an <see cref="OperationCanceledException"/>
/// without a canceled token all make a failed analysis.
/// </description>
/// </item>
/// <item>
/// <description>
/// A result for document URIs that the comparer of the options treats as equal adds up under the first URI.
/// </description>
/// </item>
/// <item>
/// <description>
/// The source rejects a <see langword="null"/> hook with an <see cref="ArgumentNullException"/>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public readonly record struct ProjectDiagnosticsSourceHooks(
	Func<CancellationToken, Task<IReadOnlyDictionary<DocumentUri, IReadOnlyList<Diagnostic>>>> AnalyzeAsync
);
