using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The rules of a language that only code can express, bundled for a <see cref="LanguageServerProfile"/>.
/// </summary>
/// <remarks>
/// No delegate runs while the provider is constructed: each runs lazily on the thread
/// that triggers it, including connection, watcher and scheduler threads. Every property has a default, so a language
/// sets only the rules it has: <see cref="Default"/> holds a language that has no configuration file, sends an empty
/// settings document and an empty object as the initialization options, and sends no session-start notifications.
/// A rule added later is an optional init-only property with a default,
/// never a <see langword="required"/> one, so an initializer compiled against these hooks still builds.
/// </remarks>
public sealed class LanguageServerProfileHooks
{
	private static readonly Func<string, bool> s_noConfigurationPath = static _ => false;
	private static readonly Func<JsonNode> s_emptySettings = static () => new JsonObject();
	private static readonly Func<object?> s_emptyInitializationOptions = static () => new { };

	private readonly Func<string, bool> _isConfigurationPath = s_noConfigurationPath;
	private readonly Func<JsonNode> _settingsFactory = s_emptySettings;
	private readonly Func<object?> _initializationOptionsFactory = s_emptyInitializationOptions;

	/// <summary>
	/// The hooks of a language with no configuration file, an empty settings document and an empty object as the
	/// initialization options.
	/// </summary>
	public static LanguageServerProfileHooks Default { get; } = new();

	/// <summary>
	/// Reports whether a normalized changed workspace path is a configuration file of the language, so the provider
	/// asks the client to push the settings before it forwards the change.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A throwing delegate is contained
	/// and counts as <see langword="false"/>. The default reports no path. A configuration file that a file
	/// name identifies belongs in <see cref="LanguageServerProfile.ConfigurationFileNames"/>, which takes its case rule
	/// from the provider; this hook is for a rule that only code can decide.
	/// </remarks>
	public Func<string, bool> IsConfigurationPath
	{
		get => _isConfigurationPath;
		init => _isConfigurationPath = value ?? throw new ArgumentNullException(nameof(IsConfigurationPath));
	}

	/// <summary>Builds the settings document that the client serves and pushes.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// It runs only for a client that the provider creates, and a throw is contained by the client. The default builds
	/// an empty object.
	/// </remarks>
	public Func<JsonNode> SettingsFactory
	{
		get => _settingsFactory;
		init => _settingsFactory = value ?? throw new ArgumentNullException(nameof(SettingsFactory));
	}

	/// <summary>
	/// Builds the settings document of one resource for a configuration request that names a <c>scopeUri</c>,
	/// or <see langword="null"/> to answer every request from <see cref="SettingsFactory"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It runs only for a client that the provider creates, and a throw is contained by the client.
	/// A resource that has no settings of its own returns <see langword="null"/>, which the global settings
	/// then answer.
	/// </para>
	/// <para>
	/// It reaches a client that the provider creates as <see cref="LanguageServerClientOptions.ResourceSettingsFactory"/>,
	/// which describes the argument (the <c>scopeUri</c> as the server sent it, a raw resource URI that is not
	/// necessarily a document), the thread (a pool thread of the connection, so the factory must be cheap and must not
	/// block) and the answer.
	/// </para>
	/// <para>
	/// The returned document answers the whole item, so a section that it leaves out answers <see langword="null"/>,
	/// not the global value.
	/// </para>
	/// </remarks>
	public Func<string, JsonNode?>? ResourceSettingsFactory { get; init; }

	/// <summary>
	/// Builds the language-specific initialization options of the <c>initialize</c> request;
	/// a factory that returns <see langword="null"/> sends none.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// It runs only for a client that the provider creates. The default builds an empty object, which is sent as the
	/// options, so a language that wants none assigns a factory that returns <see langword="null"/>.
	/// </remarks>
	public Func<object?> InitializationOptionsFactory
	{
		get => _initializationOptionsFactory;
		init => _initializationOptionsFactory = value ?? throw new ArgumentNullException(nameof(InitializationOptionsFactory));
	}

	/// <summary>
	/// Builds the notifications sent right after <c>initialized</c> on every session start, from the normalized
	/// workspace roots and a token that is canceled when the start is canceled; <see langword="null"/> sends none.
	/// </summary>
	/// <remarks>
	/// It runs only for a client
	/// that the provider creates, on each start of its session, a restart included. The client contains a throw,
	/// as <see cref="LanguageServerClientOptions.SessionStartNotificationsFactory"/> describes.
	/// </remarks>
	public Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>>? SessionStartNotificationsFactory { get; init; }

	/// <summary>
	/// Builds the actions that the provider offers in place of a code action whose command the server does not execute;
	/// <see langword="null"/> offers none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The server does not execute such a command, because the client is to interpret it. It runs on a connection
	/// thread for each such action of a response. It returns <see langword="null"/> or an empty list
	/// to omit the action, and a throw is logged and omits it too.
	/// </para>
	/// <para>
	/// It runs, and the actions it builds resolve, only against a server that advertises <c>codeAction/resolve</c>,
	/// also for an entry whose <see cref="ClientCodeAction.ResolveMethod"/> names another request.
	/// </para>
	/// <para>
	/// The result takes the place of the server's action, in the same position. A menu that cannot show a submenu
	/// cannot present an entry with <see cref="ClientCodeAction.Children"/>, so a profile sets the hook only for a host
	/// that opts in.
	/// </para>
	/// </remarks>
	public Func<ClientCodeActionCommand, IReadOnlyList<ClientCodeAction>?>? ClientCodeActionsFactory { get; init; }

	/// <summary>
	/// Builds the edit that the provider commits in place of a completion item's own edit, from the item's command;
	/// <see langword="null"/> commits the item by its own edit.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The server does not execute such a command,
	/// because the client is to interpret it. A <see langword="null"/> result commits the item by its own edit,
	/// and no command runs for it. It runs on a connection thread for each such command of an item, in the list
	/// answer and in the resolved item. It returns <see langword="null"/> for a command it does not know, and a throw
	/// is logged and counts as <see langword="null"/>.
	/// </para>
	/// <para>
	/// A server can attach the command to the resolved item only, so an item takes the edit
	/// when the host resolves it. The commit of a host that resolves no item inserts the edit of the listed item.
	/// </para>
	/// </remarks>
	public Func<ClientCompletionCommand, ClientCompletionEdit?>? ClientCompletionEditFactory { get; init; }
}
