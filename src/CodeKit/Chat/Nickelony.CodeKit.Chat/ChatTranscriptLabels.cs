namespace Nickelony.CodeKit.Chat;

/// <summary>The words a transcript view shows around the messages, so a host translates them.</summary>
/// <remarks>
/// The defaults are English. Every label is a non-blank text.
/// </remarks>
public sealed record ChatTranscriptLabels
{
	private static readonly Dictionary<ChatToolCallState, string> s_defaultToolCallStates = new()
	{
		[ChatToolCallState.AwaitingApproval] = "waiting for your approval",
		[ChatToolCallState.Approved] = "approved",
		[ChatToolCallState.Denied] = "denied",
		[ChatToolCallState.Running] = "running",
		[ChatToolCallState.Completed] = "done",
		[ChatToolCallState.Failed] = "failed",
		[ChatToolCallState.Canceled] = "stopped",
	};

	private string _user = "You";
	private string _assistant = "Assistant";
	private string _system = "System";
	private string _streaming = "writing...";
	private string _canceled = "stopped";
	private string _failed = "failed";
	private string _stop = "Stop";
	private string _approve = "Approve";
	private string _deny = "Deny";
	private string _copy = "Copy";
	private string _insert = "Insert at caret";
	private string _propose = "Propose as change";

	private Dictionary<ChatToolCallState, string> _toolCallStates = new(s_defaultToolCallStates);

	/// <summary>The labels a view uses when a host sets none.</summary>
	public static ChatTranscriptLabels Default { get; } = new();

	/// <summary>The name above a message of the user.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string User
	{
		get => _user;
		init => _user = Require(value, nameof(User));
	}

	/// <summary>The name above an answer.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Assistant
	{
		get => _assistant;
		init => _assistant = Require(value, nameof(Assistant));
	}

	/// <summary>The name above a notice of the application.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string System
	{
		get => _system;
		init => _system = Require(value, nameof(System));
	}

	/// <summary>The note beside the name of an answer that streams.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Streaming
	{
		get => _streaming;
		init => _streaming = Require(value, nameof(Streaming));
	}

	/// <summary>The note beside the name of an answer that the user stopped.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Canceled
	{
		get => _canceled;
		init => _canceled = Require(value, nameof(Canceled));
	}

	/// <summary>The note beside the name of an answer whose stream failed, before the reason.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Failed
	{
		get => _failed;
		init => _failed = Require(value, nameof(Failed));
	}

	/// <summary>The button that stops an answer that streams.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Stop
	{
		get => _stop;
		init => _stop = Require(value, nameof(Stop));
	}

	/// <summary>The button that approves a tool call.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Approve
	{
		get => _approve;
		init => _approve = Require(value, nameof(Approve));
	}

	/// <summary>The button that denies a tool call.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Deny
	{
		get => _deny;
		init => _deny = Require(value, nameof(Deny));
	}

	/// <summary>The button that copies a code block.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Copy
	{
		get => _copy;
		init => _copy = Require(value, nameof(Copy));
	}

	/// <summary>The button that inserts a code block at the caret.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Insert
	{
		get => _insert;
		init => _insert = Require(value, nameof(Insert));
	}

	/// <summary>The button that proposes a code block as a change.</summary>
	/// <exception cref="ArgumentException">The assigned text is blank.</exception>
	public string Propose
	{
		get => _propose;
		init => _propose = Require(value, nameof(Propose));
	}

	/// <summary>
	/// The note beside the name of a tool call, by its state; a state without an entry keeps its English default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned dictionary or one of its entries is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">An entry is blank.</exception>
	/// <remarks>
	/// The assigned entries replace the defaults of their states, so the getter returns the host's entries together with
	/// the defaults of the other states.
	/// </remarks>
	public IReadOnlyDictionary<ChatToolCallState, string> ToolCallStates
	{
		get => _toolCallStates;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(ToolCallStates));

			var merged = new Dictionary<ChatToolCallState, string>(s_defaultToolCallStates);

			foreach ((ChatToolCallState state, string text) in value)
				merged[state] = Require(text, nameof(ToolCallStates));

			_toolCallStates = merged;
		}
	}

	/// <summary>Returns the note for a state of a tool call.</summary>
	/// <param name="state">The state.</param>
	/// <returns>
	/// The entry of <see cref="ToolCallStates"/>, or the name of the state when the host and the defaults have none.
	/// </returns>
	public string DescribeToolCallState(ChatToolCallState state) => _toolCallStates.TryGetValue(state, out string? text) ? text : state.ToString();

	private static string Require(string value, string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
		return value;
	}
}
