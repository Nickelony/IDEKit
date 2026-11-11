namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>Carries the bounds of the <c>run_script</c> tool: how long a script runs and how many commands it calls.</summary>
public sealed record LuaScriptToolOptions
{
	private TimeSpan _timeout = TimeSpan.FromSeconds(30.0);
	private int _maxCommandCount = 1000;

	/// <summary>The options with every bound at its default.</summary>
	public static LuaScriptToolOptions Default { get; } = new();

	/// <summary>How long one script may run before the tool cancels it; defaults to 30 seconds.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The tool cancels the commands the script started, and a script that only computes ends at its next call into the interpreter.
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
	/// A call past the bound raises a Lua error that the script can catch, so a loop that calls a command cannot run for good.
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
}
