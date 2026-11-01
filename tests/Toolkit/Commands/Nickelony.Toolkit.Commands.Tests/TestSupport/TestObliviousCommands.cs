#nullable disable

namespace Nickelony.Toolkit.Commands.Tests;

/// <summary>Arguments written in a file without nullable annotations, as a host's older code is.</summary>
internal static class TestObliviousCommands
{
	public sealed record Arguments(string Name, int[] Ids);
}
