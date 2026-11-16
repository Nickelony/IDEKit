namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Carries the bounds of the <c>run_script</c> tool: how long a script runs, how many commands it calls
/// and how much it may build.
/// </summary>
public sealed record LuaScriptToolOptions
{
	private const long DefaultMaxMemoryBytes = 256L * 1024 * 1024;

	private const int DefaultMaxJsonBytes = 1024 * 1024;

	private TimeSpan _timeout = TimeSpan.FromSeconds(30.0);
	private int _maxCommandCount = 1000;
	private long _maxMemoryBytes = DefaultMaxMemoryBytes;
	private int _maxJsonBytes = DefaultMaxJsonBytes;

	/// <summary>The options with every bound at its default.</summary>
	public static LuaScriptToolOptions Default { get; } = new();

	/// <summary>How long one script may run before the tool cancels it; defaults to 30 seconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The tool cancels the commands the script started. The interpreter checks the time
	/// between instructions and the pattern functions check it while they match, so a script that only computes
	/// ends within a few milliseconds of the bound. A command ends when its handler honors its token.
	/// The time that the script waits for the person to approve a command is not counted.
	/// </remarks>
	public TimeSpan Timeout
	{
		get => _timeout;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_timeout = value;
		}
	}

	/// <summary>The most commands one script may call; defaults to 1000.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// A call past the bound raises a Lua error that the script can catch, so a loop that calls a command cannot run
	/// for good.
	/// </remarks>
	public int MaxCommandCount
	{
		get => _maxCommandCount;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_maxCommandCount = value;
		}
	}

	/// <summary>
	/// How far the managed heap of the process may grow while one script runs
	/// before the tool cancels it; defaults to 256 MiB.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// <para>
	/// The interpreter reports no allocation, so the tool samples the heap every few instructions and reads
	/// the growth as the script's own. It collects once to tell garbage from growth before it cancels, and a host
	/// whose other threads grow the heap by the bound in the same time can see a script canceled for it.
	/// </para>
	/// <para>
	/// <c>string.rep</c>, <c>table.concat</c> and <c>string.gsub</c> refuse a string above a sixteenth
	/// of the bound in bytes. The check runs between instructions, so one that allocates much, such as a concatenation
	/// that doubles a string, can take the heap past the bound by a small factor before the script ends.
	/// A script cannot call <c>collectgarbage</c>.
	/// </para>
	/// </remarks>
	public long MaxMemoryBytes
	{
		get => _maxMemoryBytes;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_maxMemoryBytes = value;
		}
	}

	/// <summary>
	/// The most bytes of JSON text that one value may write when the tool sends the arguments of a command
	/// or the result of the script; defaults to 1 MiB.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The conversion counts the bytes as it writes, so a table that holds another table twice, which has far
	/// more paths than nodes, ends the script with an error and never builds the text. The error is a Lua error
	/// for the arguments of a command and ends the script for its result.
	/// </remarks>
	public int MaxJsonBytes
	{
		get => _maxJsonBytes;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			_maxJsonBytes = value;
		}
	}
}
