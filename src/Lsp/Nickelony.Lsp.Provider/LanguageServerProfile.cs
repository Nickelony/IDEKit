using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>The data and rules that make <c>LanguageServerFeatureProvider</c> serve one language.</summary>
/// <remarks>
/// <para>
/// A language package ships a factory that returns a profile, and the host hands the profile to the provider
/// with its workspace roots and the server executable path. The names appear in the provider's log and diagnostic text,
/// and the failure messages default to sentences built from them.
/// </para>
/// <para>
/// The profile validates its values as they are assigned and copies its lists. The provider checks each watch
/// specification when it is constructed.
/// </para>
/// <para>
/// A member added later is an optional init-only property with a default,
/// never a <see langword="required"/> one, so a profile factory compiled against the profile still builds.
/// </para>
/// </remarks>
public sealed record LanguageServerProfile
{
	private readonly string _languageId = string.Empty;
	private readonly ReadOnlyDictionary<string, string> _languageIdsByExtension = ReadOnlyDictionary<string, string>.Empty;

	private readonly string _languageDisplayName = string.Empty;
	private readonly string _serverDisplayName = string.Empty;

	private readonly IReadOnlyList<FileWatchSpecification> _watchSpecifications = [];

	private readonly IReadOnlyList<string> _configurationFileNames = [];
	private readonly IReadOnlyList<string> _documentSchemes = Array.AsReadOnly(["file"]);

	private readonly LineTerminatorMode _serverLineTerminators = LineTerminatorMode.Standard;
	private readonly LanguageServerLaunchOptions _launch = LanguageServerLaunchOptions.Default;
	private readonly LanguageServerProfileHooks _hooks = LanguageServerProfileHooks.Default;
	private readonly LanguageServerClientCapabilitiesOptions _clientCapabilities = LanguageServerClientCapabilitiesOptions.Default;

	private readonly string? _transientStartupFailureMessage;
	private readonly string? _persistentStartupFailureMessage;
	private readonly string? _clientUnavailableFailureMessage;
	private readonly string? _restartLimitReachedFailureMessage;

	/// <summary>
	/// The language identifier sent as the <c>languageId</c> of opened documents, for example <c>"lua"</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	/// <remarks>
	/// A document whose extension <see cref="LanguageIdsByExtension"/> names is opened with that identifier instead.
	/// </remarks>
	public required string LanguageId
	{
		get => _languageId;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_languageId = value;
		}
	}

	/// <summary>
	/// The language identifier of the documents that end in a file extension, which a server
	/// of several languages needs; empty by default, so every document is opened with <see cref="LanguageId"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">
	/// The value, or one of its keys or values, is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A key is not a single extension that starts with a dot, a value is blank, or two keys differ only in case.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The key is the last extension of a file name with its dot,
	/// such as <c>".vb"</c>, and the provider compares it without regard to case, as a file name on Windows compares.
	/// A document with another extension, or none, is opened with <see cref="LanguageId"/>. The profile copies the map.
	/// </para>
	/// <para>
	/// The identifier is read when a document is opened, and the provider opens it again with the identifier of its new
	/// name after a rename.
	/// </para>
	/// </remarks>
	public IReadOnlyDictionary<string, string> LanguageIdsByExtension
	{
		get => _languageIdsByExtension;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			var copy = new Dictionary<string, string>(value.Count, StringComparer.OrdinalIgnoreCase);

			foreach ((string? extension, string? languageId) in value)
			{
				if (extension is null || languageId is null)
					throw new ArgumentNullException(nameof(value), "The map holds a null extension or language identifier.");

				if (extension.Length < 2 || extension[0] != '.' || extension.AsSpan(1).IndexOfAny(['.', '/', '\\', ':', ' ']) >= 0)
					throw new ArgumentException($"'{extension}' is no file extension with its dot.", nameof(value));

				ArgumentException.ThrowIfNullOrWhiteSpace(languageId, nameof(value));

				if (!copy.TryAdd(extension, languageId))
					throw new ArgumentException($"The extension '{extension}' appears twice.", nameof(value));
			}

			_languageIdsByExtension = new ReadOnlyDictionary<string, string>(copy);
		}
	}

	/// <summary>
	/// The name of the language in log and diagnostic text, for example <c>"Lua"</c>,
	/// <c>"C#"</c> or <c>"Visual Basic"</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	public required string LanguageDisplayName
	{
		get => _languageDisplayName;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_languageDisplayName = value;
		}
	}

	/// <summary>
	/// The name of the language server in log and diagnostic text, for example <c>"Lua language server"</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
	public required string ServerDisplayName
	{
		get => _serverDisplayName;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_serverDisplayName = value;
		}
	}

	/// <summary>
	/// The file patterns mirrored to the language server and tracked for recovery snapshots; an empty list disables
	/// workspace watching.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The accepted pattern grammar is defined by <see cref="FileWatchSpecification"/>.
	/// </remarks>
	public required IReadOnlyList<FileWatchSpecification> WatchSpecifications
	{
		get => _watchSpecifications;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_watchSpecifications = Array.AsReadOnly([.. value]);
		}
	}

	/// <summary>
	/// The file names that configure the language server, such as <c>.luarc.json</c>; none by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value, or one of its entries, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// An entry is blank, is <c>.</c> or <c>..</c>, or holds a directory separator.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A change to one of them makes the provider ask the client to push the settings
	/// before it forwards the change. A name matches a changed file anywhere in the workspace, and the file
	/// name is compared under the case rule of <see cref="LanguageServerFeatureProviderOptions.IdentityPolicy"/>
	/// (its <see cref="DocumentIdentityPolicy.DefaultPathComparison"/>), the rule the workspace watchers apply.
	/// The names add to <see cref="LanguageServerProfileHooks.IsConfigurationPath"/>, which stays the home of a rule
	/// that only code can decide.
	/// </para>
	/// <para>
	/// Naming a file here does not watch it: <see cref="WatchSpecifications"/> must select it as well.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> ConfigurationFileNames
	{
		get => _configurationFileNames;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			foreach (string? name in value)
			{
				ArgumentNullException.ThrowIfNull(name, nameof(value));

				if (
					string.IsNullOrWhiteSpace(name)
					|| name is "." or ".."
					|| name.Contains(Path.DirectorySeparatorChar)
					|| name.Contains(Path.AltDirectorySeparatorChar)
				)
				{
					throw new ArgumentException($"'{name}' is no file name.", nameof(value));
				}
			}

			_configurationFileNames = Array.AsReadOnly([.. value]);
		}
	}

	/// <summary>
	/// The URI schemes of the documents the language server serves, as the <c>scheme</c> of an LSP document
	/// selector names them; <c>file</c> alone by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value, or one of its entries, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The list is empty, or an entry is no URI scheme.</exception>
	/// <remarks>
	/// <para>
	/// The provider synchronizes and serves a document whose scheme the list names,
	/// and ignores a call about any other. A language package widens the list only for a scheme its server handles,
	/// such as <c>untitled</c> for a document that has no file yet.
	/// </para>
	/// <para>
	/// The profile stores each scheme once, in lowercase, as a URI scheme compares.
	/// Watching reads files only, so a document of another scheme is never watched.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> DocumentSchemes
	{
		get => _documentSchemes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			if (value.Count == 0)
				throw new ArgumentException("The list must name at least one scheme.", nameof(value));

			var schemes = new List<string>(value.Count);

			foreach (string? scheme in value)
			{
				if (scheme is null)
					throw new ArgumentNullException(nameof(value), "The list holds a null scheme.");

				if (!TryNormalizeScheme(scheme, out string? normalized))
					throw new ArgumentException($"'{scheme}' is no URI scheme.", nameof(value));

				if (!schemes.Contains(normalized, StringComparer.Ordinal))
					schemes.Add(normalized);
			}

			_documentSchemes = Array.AsReadOnly([.. schemes]);
		}
	}

	/// <summary>
	/// The rules of the language that only code can express;
	/// <see cref="LanguageServerProfileHooks.Default"/> when unset.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public LanguageServerProfileHooks Hooks
	{
		get => _hooks;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_hooks = value;
		}
	}

	/// <summary>
	/// The diagnostic-mapping rules of the language; <see cref="DiagnosticMappingPolicy.Default"/> by default.
	/// <see langword="null"/> exposes no diagnostics on purpose: the provider then drops every published or pulled
	/// payload and sends no pull request for the diagnostics of a document.
	/// </summary>
	/// <remarks>
	/// A provider that needs different rules overrides the individual
	/// values of <see cref="DiagnosticMappingPolicy.Default"/>. A delegate of the policy that throws is contained,
	/// and the payload it was read for is dropped.
	/// </remarks>
	public DiagnosticMappingPolicy? DiagnosticMappingPolicy { get; init; } = DiagnosticMappingPolicy.Default;

	/// <summary>
	/// The characters that end a line for the language server; <see cref="LineTerminatorMode.Standard"/> by default.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The value is not a defined <see cref="LineTerminatorMode"/>.
	/// </exception>
	/// <remarks>
	/// A server that also ends a line at U+0085, U+2028 and U+2029 numbers the lines of a document
	/// differently from an editor that does not. The provider therefore counts the lines of the text it sends
	/// in the mode named here, and it converts the lines and positions of each result back to the host's numbering
	/// over the text of the document they lie in. A position in a document whose text the provider does not hold stays
	/// as the server sent it.
	/// </remarks>
	public LineTerminatorMode ServerLineTerminators
	{
		get => _serverLineTerminators;
		init
		{
			if (!Enum.IsDefined(value))
				throw new ArgumentOutOfRangeException(nameof(value), value, "The value is not a defined line terminator mode.");

			_serverLineTerminators = value;
		}
	}

	/// <summary>
	/// The client capabilities that the language server needs beyond the shared baseline, for a client
	/// that the provider creates.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public LanguageServerClientCapabilitiesOptions ClientCapabilities
	{
		get => _clientCapabilities;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_clientCapabilities = value;
		}
	}

	/// <summary>
	/// The launch settings of the language-server process, for a client that the provider creates;
	/// <see cref="LanguageServerLaunchOptions.Default"/> by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A language package states its default arguments here, and a host overrides one setting with <c>with</c>,
	/// for example <c>profile with { Launch = profile.Launch with { EnvironmentVariables = variables } }</c>,
	/// so the package's arguments stay in place.
	/// </remarks>
	public LanguageServerLaunchOptions Launch
	{
		get => _launch;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_launch = value;
		}
	}

	/// <summary>
	/// The request that tells a slow server from a hung one when the provider marks a connection unresponsive;
	/// <see cref="ResponsivenessProbe.UnknownRequest"/> by default. <see langword="null"/> ends
	/// such a session at once.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It reaches a client that the provider creates as <see cref="LanguageServerClientOptions.ResponsivenessProbe"/>,
	/// which describes the answer.
	/// </para>
	/// <para>
	/// The default probe is a request that every conformant server answers at once with a <c>MethodNotFound</c> error,
	/// and a server that does not answer within the probe timeout is terminated, as it is without a probe.
	/// </para>
	/// </remarks>
	public ResponsivenessProbe? ResponsivenessProbe { get; init; } = ResponsivenessProbe.UnknownRequest;

	/// <summary>
	/// The message of the startup-failure report for a transient failure, which the provider retries.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// <para>
	/// A <see langword="null"/> value selects the default, which names <see cref="ServerDisplayName"/>
	/// and <see cref="LanguageDisplayName"/> and tells the host that the provider retries when the language features
	/// are requested again.
	/// </para>
	/// <para>
	/// The message only words the report. The provider raises <c>StartupFailed</c> for every failed start whatever the
	/// message says, and the failure carries its code, its persistence, the names and the count of failed starts.
	/// </para>
	/// </remarks>
	[AllowNull]
	public string TransientStartupFailureMessage
	{
		get =>
			_transientStartupFailureMessage
			?? $"The configured {ServerDisplayName} failed to start, so {LanguageDisplayName} language features stay unavailable until a start succeeds. The provider retries automatically when {LanguageDisplayName} language features are requested again.";
		init => _transientStartupFailureMessage = ValidateFailureMessage(value);
	}

	/// <summary>
	/// The message of the startup-failure report for a persistent failure, after which the provider stops starting the
	/// server until it is restarted.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// A <see langword="null"/> value selects the default, which names <see cref="ServerDisplayName"/>
	/// and <see cref="LanguageDisplayName"/>. The message only words the report, as that of
	/// <see cref="TransientStartupFailureMessage"/> does.
	/// </remarks>
	[AllowNull]
	public string PersistentStartupFailureMessage
	{
		get =>
			_persistentStartupFailureMessage
			?? $"The configured {ServerDisplayName} failed to start repeatedly, so {LanguageDisplayName} language features are now disabled until the server is restarted or the provider is recreated.";
		init => _persistentStartupFailureMessage = ValidateFailureMessage(value);
	}

	/// <summary>
	/// The message of the persistent startup-failure report for a provider that has no language-server client.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// A <see langword="null"/> value selects the default, which names <see cref="ServerDisplayName"/>
	/// and <see cref="LanguageDisplayName"/>. The message only words the report, as that of
	/// <see cref="TransientStartupFailureMessage"/> does.
	/// </remarks>
	[AllowNull]
	public string ClientUnavailableFailureMessage
	{
		get =>
			_clientUnavailableFailureMessage
			?? $"The {ServerDisplayName} executable is unavailable, so {LanguageDisplayName} language features are disabled until the provider is recreated with a valid executable path.";
		init => _clientUnavailableFailureMessage = ValidateFailureMessage(value);
	}

	/// <summary>
	/// The message of the persistent startup-failure report for a server that was restarted more often than
	/// the options allow; <see langword="null"/> selects the sentence of the provider.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// The sentence of the provider names the restart limit and the restart window of
	/// <see cref="LanguageServerFeatureProviderOptions"/>, and whether the restarts followed requests that timed out.
	/// A fixed message replaces it, so a host that words the report in its own language sets one.
	/// </remarks>
	public string? RestartLimitReachedFailureMessage
	{
		get => _restartLimitReachedFailureMessage;
		init => _restartLimitReachedFailureMessage = ValidateFailureMessage(value);
	}

	/// <summary>
	/// Returns the language identifier
	/// that a document opens with: the one its extension names, otherwise, <see cref="LanguageId"/>.
	/// </summary>
	/// <param name="documentUri">The document.</param>
	internal string GetLanguageId(DocumentUri documentUri)
	{
		if (_languageIdsByExtension.Count == 0)
			return _languageId;

		// A document that is no file keeps its name after the scheme, and a query or a fragment is no part of the name.
		string name = documentUri.LocalPath ?? documentUri.ToString();
		int end = name.AsSpan().IndexOfAny('?', '#');

		string extension = Path.GetExtension(end < 0 ? name : name[..end]);

		return _languageIdsByExtension.TryGetValue(extension, out string? languageId) ? languageId : _languageId;
	}

	// A null message selects the default text, so only a blank one is refused.
	private static string? ValidateFailureMessage(string? value)
	{
		if (value is not null)
			ArgumentException.ThrowIfNullOrWhiteSpace(value);

		return value;
	}

	// DocumentUri owns the scheme grammar, so a text is a scheme when a URI built from it reads back with that scheme.
	private static bool TryNormalizeScheme(string scheme, [NotNullWhen(true)] out string? normalized)
	{
		string lowercase = scheme.ToLowerInvariant();

		bool isScheme =
			lowercase == "file"
			|| (DocumentUri.TryParse(lowercase + ":scheme", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? probe) && probe.Scheme == lowercase);

		normalized = isScheme ? lowercase : null;
		return isScheme;
	}
}
