using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Commands;

/// <summary>Names the commands a runner can run and finds one by id.</summary>
/// <remarks>
/// <see cref="CommandCatalog"/> is the fixed implementation, and <see cref="MutableCommandCatalog"/> serves
/// a host whose commands change while it runs, such as one that loads scripts or plugins that register commands.
/// A host with other needs implements the interface itself. The runner looks the command up once per run, so a command
/// that leaves the catalog during a run still finishes. The runner reads the catalog on the thread of its caller
/// and the agent bridge on pool threads, so an implementation synchronizes itself.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface ICommandCatalog
{
	/// <summary>The commands in the catalog now, in the order the catalog lists them.</summary>
	IReadOnlyList<CommandDescriptor> Descriptors { get; }

	/// <summary>Tries to get the command with an id.</summary>
	/// <param name="id">
	/// The id to look up, compared ordinally. A former id (<see cref="CommandDescriptor.FormerIds"/>)
	/// finds the command too.
	/// </param>
	/// <param name="descriptor">
	/// The command when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the catalog holds the command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An implementation resolves a former id to the command that now has it, so a stored request keeps running
	/// after a rename.
	/// </remarks>
	bool TryGetDescriptor(string id, [NotNullWhen(true)] out CommandDescriptor? descriptor);
}
