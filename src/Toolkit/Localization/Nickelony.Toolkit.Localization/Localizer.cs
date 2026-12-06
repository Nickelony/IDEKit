using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;

namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Resolves the strings of the loaded language, falls back through the parents of its tag, and reports each distinct
/// defect once through <see cref="IssueReported"/>.
/// </summary>
/// <remarks>
/// <para>
/// A key is <c>{file}.{key inside the file}</c>, such as <c>TombEditor.MainWindow.Title</c>.
/// A language loads with its parents and the fallback language of the options, so <c>pt-BR</c> finds
/// a string in <c>pt-BR</c>, then <c>pt</c>, then <c>en</c>.
/// </para>
/// <para>
/// A lookup of a non-null key never throws. A string that cannot be resolved shows the last segment of its key, and each
/// defect is reported once through <see cref="IssueReported"/>. An instance is safe for concurrent lookups, and a language
/// switch is atomic.
/// </para>
/// <para>
/// <see cref="LoadLanguage"/> raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for <see cref="LanguageTag"/>,
/// <see cref="IsLanguageLoaded"/>, <c>Item[]</c> and <c>Item</c> when it loads a language, so a binding refreshes in WPF
/// and in Avalonia. <see cref="Current"/> holds the instance that a markup extension reads.
/// </para>
/// <para>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/LocalizationGuide.md">localization guide</see>
/// covers the plurals, the placeholders and the reports.
/// </para>
/// </remarks>
public sealed class Localizer : INotifyPropertyChanged
{
	private const string IndexerName = "Item[]";
	private const string IndexerPropertyName = "Item";

	private readonly ILocalizationFileSource _source;
	private readonly LocalizerOptions _options;
	private readonly ConcurrentDictionary<string, byte> _reported = new(StringComparer.Ordinal);
	private readonly object _loadSyncRoot = new();

	private PropertyChangedEventHandler? _propertyChanged;
	private volatile LanguageState? _state;

	/// <param name="source">Supplies the files.</param>
	/// <param name="options">What the host decides, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
	public Localizer(ILocalizationFileSource source, LocalizerOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(source);

		_source = source;
		_options = options ?? LocalizerOptions.Default;
	}

	/// <summary>
	/// Raised when a language loads, for <c>LanguageTag</c>, <c>IsLanguageLoaded</c> and the indexer, which are
	/// <c>Item[]</c> and <c>Item</c>.
	/// </summary>
	event PropertyChangedEventHandler? INotifyPropertyChanged.PropertyChanged
	{
		add => _propertyChanged += value;
		remove => _propertyChanged -= value;
	}

	/// <summary>Raised the first time a defect is met, on the thread that met it.</summary>
	/// <remarks>
	/// A handler that throws is contained, so a lookup that reports a defect still returns its string. The set of
	/// reported defects lives as long as the instance, so a host that wants a fresh report after fixing a file creates a
	/// new <see cref="Localizer"/>.
	/// </remarks>
	public event EventHandler<IssueReportedEventArgs>? IssueReported;

	/// <summary>
	/// The instance that a markup extension reads, or <see langword="null"/> until a host sets it once at startup.
	/// </summary>
	public static Localizer? Current { get; set; }

	/// <summary>
	/// The language tag that is loaded, or <see langword="null"/> before a <see cref="LoadLanguage"/> loads one.
	/// </summary>
	/// <remarks>
	/// It is the fallback tag when the first <see cref="LoadLanguage"/> found neither its tag nor a parent.
	/// </remarks>
	public string? LanguageTag => _state?.Tag;

	/// <summary>Whether a language is loaded.</summary>
	public bool IsLanguageLoaded => _state is not null;

	/// <summary>The strings of the loaded language, by key.</summary>
	/// <param name="key">The absolute key; a leading <c>~</c> is dropped.</param>
	/// <returns>The string, or the last segment of the key when none resolves.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public string this[string key]
	{
		get
		{
			ArgumentNullException.ThrowIfNull(key);

			string absoluteKey = key.TrimStart(LocalizationScope.AbsoluteKeyMarker);

			return TryGetValue(absoluteKey, out string? value, reportMissing: true) ? value : LastSegment(absoluteKey);
		}
	}

	/// <summary>Loads a language with its parents and the fallback language, and replaces the loaded one.</summary>
	/// <param name="languageTag">
	/// The language tag, such as <c>en</c> or <c>pt-BR</c>; the comparison ignores casing.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the source holds the tag or one of its parents; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <para>
	/// When the source holds the tag or a parent, that language loads with its fallback chain and replaces the loaded
	/// one.
	/// </para>
	/// <para>
	/// When it holds neither and a language is loaded, that language stays. When it holds neither and no language is
	/// loaded yet, the fallback language of <see cref="LocalizerOptions.FallbackLanguageTag"/> loads with its parents,
	/// <see cref="LanguageTag"/> names the fallback tag, and the call still returns <see langword="false"/>. Nothing
	/// loads when the source lacks the fallback too.
	/// </para>
	/// <para>
	/// An <see cref="IOException"/> or an <see cref="UnauthorizedAccessException"/> from
	/// <see cref="ILocalizationFileSource.HasLanguage"/> is contained as one from <see cref="ILocalizationFileSource.ReadFile"/>
	/// is: the call asks about each tag of the chain once, reports an <see cref="LocalizationIssueKind.InvalidFile"/> issue
	/// with the exception and the tag whose answer failed, and skips that tag, as a language the source does not hold. The
	/// call returns <see langword="true"/> when the requested tag or a parent answered that the source holds it, whatever
	/// happened to the other tags. When none of them did and the source failed to answer for one of them, the call
	/// returns <see langword="false"/>, loads nothing, the fallback language included, and reports no missing language,
	/// because the source could not tell.
	/// </para>
	/// <para>
	/// The reason of a <see langword="false"/> arrives through <see cref="IssueReported"/> the first time it occurs, as
	/// <see cref="LocalizationIssueKind.MissingLanguage"/> with the requested tag, or as
	/// <see cref="LocalizationIssueKind.InvalidFile"/> with the exception.
	/// </para>
	/// <para>
	/// A call that loads a language raises <see cref="INotifyPropertyChanged.PropertyChanged"/> for
	/// <see cref="LanguageTag"/>, <see cref="IsLanguageLoaded"/>, <c>Item[]</c> and <c>Item</c> on the calling thread, after
	/// the new language is in place, so a host calls it on the UI thread.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// <paramref name="languageTag"/> is <see langword="null"/>, empty or whitespace.
	/// </exception>
	public bool LoadLanguage(string languageTag)
	{
		if (string.IsNullOrWhiteSpace(languageTag))
			throw new ArgumentException("The language tag must not be blank.", nameof(languageTag));

		IReadOnlyList<string> own = LanguageFallbackChain.Build(languageTag, fallbackLanguageTag: null);

		// Each tag is asked once, so a failure is reported once, with the tag whose answer failed.
		var asked = new Dictionary<string, bool?>(StringComparer.OrdinalIgnoreCase);

		List<string> present = [.. LanguageFallbackChain.Build(languageTag, _options.FallbackLanguageTag).Where(tag => Holds(tag, asked) is true)];

		if (present.Exists(tag => own.Contains(tag, StringComparer.OrdinalIgnoreCase)))
		{
			Publish(languageTag, present, onlyIfNoneLoaded: false);
			return true;
		}

		// The source could not tell about the tag or a parent, so the language may exist: nothing is reported as missing and nothing loads.
		if (own.Any(tag => asked[tag] is null))
			return false;

		Report(
			new LocalizationIssue(
				LocalizationIssueKind.MissingLanguage,
				$"The source does not hold the language '{languageTag}'.",
				LanguageTag: languageTag
			)
		);

		LoadFallbackIfNoneLoaded(asked);

		return false;
	}

	/// <summary>Resolves a key without reporting a defect when it is missing.</summary>
	/// <param name="key">The absolute key; a leading <c>~</c> is dropped.</param>
	/// <param name="value">The string, when the key resolves.</param>
	/// <returns>
	/// <see langword="true"/> when a loaded language holds the key; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public bool TryGetValue(string key, [NotNullWhen(true)] out string? value)
	{
		ArgumentNullException.ThrowIfNull(key);
		return TryGetValue(key.TrimStart(LocalizationScope.AbsoluteKeyMarker), out value, reportMissing: false);
	}

	/// <summary>Fills the positional placeholders of a string.</summary>
	/// <param name="key">The absolute key.</param>
	/// <param name="arguments">The values of <c>{0}</c>, <c>{1}</c> and so on.</param>
	/// <returns>
	/// The string with the placeholders it could fill filled; one it could not fill stays as written and is reported.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	public string Format(string key, params object?[] arguments)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(arguments);

		return Fill(key, pattern: this[key], positional: arguments, named: null);
	}

	/// <summary>Fills the named placeholders of a string.</summary>
	/// <param name="key">The absolute key.</param>
	/// <param name="arguments">The values of <c>{name}</c>, compared ignoring case.</param>
	/// <returns>
	/// The string with the placeholders it could fill filled; one it could not fill stays as written and is reported.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="key"/> or <paramref name="arguments"/> is <see langword="null"/>.
	/// </exception>
	public string Format(string key, IReadOnlyDictionary<string, object?> arguments)
	{
		ArgumentNullException.ThrowIfNull(key);
		ArgumentNullException.ThrowIfNull(arguments);

		return Fill(key, pattern: this[key], positional: [], named: arguments);
	}

	/// <summary>Selects the plural form of a string for a count by the CLDR rules, and fills it.</summary>
	/// <param name="key">
	/// The absolute key of a JSON object whose members are plural
	/// forms (<c>zero</c>, <c>one</c>, <c>two</c>, <c>few</c>, <c>many</c>, <c>other</c>); a plain string is used
	/// for every count.
	/// </param>
	/// <param name="count">The whole count, which fills <c>{count}</c> and <c>{0}</c>.</param>
	/// <param name="arguments">More named values, or <see langword="null"/> for none.</param>
	/// <returns>The string of the form the count selects, with the placeholders it could fill filled.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The first language of the fallback chain whose file holds the <c>other</c> form or a plain string supplies the forms and
	/// picks the rule, so a string that only a fallback language holds is never selected by the rule of the loaded one; the
	/// rule of the loaded tag stays when that file is the loaded language or one of its parents. A form that file lacks falls
	/// back to <c>other</c>.
	/// </remarks>
	public string GetPlural(string key, long count, IReadOnlyDictionary<string, object?>? arguments = null)
	{
		ArgumentNullException.ThrowIfNull(key);

		string absoluteKey = key.TrimStart(LocalizationScope.AbsoluteKeyMarker);
		FormsSource? source = FindFormsSource(absoluteKey);
		string form = PluralRules.Select(GetPluralLanguageTag(source), count);
		string pattern = source?.GetForm(form) ?? source?.GetOther() ?? this[absoluteKey];

		var named = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

		if (arguments is not null)
		{
			foreach (KeyValuePair<string, object?> pair in arguments)
				named[pair.Key] = pair.Value;
		}

		named["count"] = count;

		return Fill(key: absoluteKey, pattern, positional: [count], named);
	}

	/// <summary>Reads the plural forms of a string into a value that a record of texts takes.</summary>
	/// <param name="key">
	/// The absolute key of a JSON object whose members are plural forms, as <see cref="GetPlural"/> reads it; a plain
	/// string becomes the <see cref="PluralText.Other"/> form.
	/// </param>
	/// <returns>
	/// A text whose forms are the strings of the key and whose <see cref="PluralText.LanguageTag"/> is the loaded tag
	/// when the file that holds them is the loaded language or one of its parents, and the language of that file
	/// otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The first language of the fallback chain whose file holds the <c>other</c> form or a plain string supplies every form,
	/// so one text never mixes the forms of two languages, and a form that file lacks takes <see cref="PluralText.Other"/>.
	/// An earlier file that holds forms but no <c>other</c> is reported as a missing key. A key with no <c>other</c> form and
	/// no plain string reports a missing key, and <see cref="PluralText.Other"/> is then the last segment of the key.
	/// </para>
	/// <para>
	/// A form is a composite format string whose <c>{0}</c> is the count, which the record validates when it takes the
	/// text. The text fills no named placeholder.
	/// </para>
	/// </remarks>
	public PluralText GetPluralText(string key)
	{
		ArgumentNullException.ThrowIfNull(key);

		string absoluteKey = key.TrimStart(LocalizationScope.AbsoluteKeyMarker);
		FormsSource? source = FindFormsSource(absoluteKey);

		return PluralText.FromForms(
			GetPluralLanguageTag(source),
			form => form == "other" ? source?.GetOther() ?? this[absoluteKey] : source?.GetForm(form)
		);
	}

	/// <summary>Scopes the keys to a type, as <c>IStringLocalizer&lt;T&gt;</c> does.</summary>
	/// <typeparam name="T">The type that owns the strings.</typeparam>
	/// <returns>A localizer whose keys start with the scope of the type.</returns>
	public ScopedLocalizer For<T>() => For(typeof(T));

	/// <summary>Scopes the keys to a type.</summary>
	/// <param name="type">The type that owns the strings.</param>
	/// <returns>A localizer whose keys start with the scope of the type.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
	public ScopedLocalizer For(Type type)
	{
		ArgumentNullException.ThrowIfNull(type);
		return new ScopedLocalizer(this, LocalizationScope.PrefixOf(type, _options.TypeNameSuffixes));
	}

	/// <summary>Returns the key of a string that a type owns, as a lookup resolves it.</summary>
	/// <param name="type">The type that owns the string, such as the root of a XAML file.</param>
	/// <param name="key">The key inside the scope of the type, or an absolute key that starts with <c>~</c>.</param>
	/// <returns>The absolute key.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="type"/> or <paramref name="key"/> is <see langword="null"/>.
	/// </exception>
	public string KeyOf(Type type, string key)
	{
		ArgumentNullException.ThrowIfNull(type);
		ArgumentNullException.ThrowIfNull(key);

		return LocalizationScope.Compose(LocalizationScope.PrefixOf(type, _options.TypeNameSuffixes), key);
	}

	/// <summary>
	/// Lists the keys of every file loaded for the language itself, not for its parents, with a plural object
	/// as one key.
	/// </summary>
	/// <returns>The absolute keys.</returns>
	public IReadOnlySet<string> GetLoadedKeys()
	{
		LanguageState? state = _state;
		return state is null ? [] : state.GetOwnKeys();
	}

	// A host that ignores a false result of the first load still gets the documented fallback language.
	private void LoadFallbackIfNoneLoaded(Dictionary<string, bool?> asked)
	{
		string? fallbackTag = _options.FallbackLanguageTag;

		if (string.IsNullOrWhiteSpace(fallbackTag) || _state is not null)
			return;

		List<string> present = [.. LanguageFallbackChain.Build(fallbackTag, fallbackLanguageTag: null).Where(tag => Holds(tag, asked) is true)];

		if (present.Count > 0)
			Publish(fallbackTag, present, onlyIfNoneLoaded: true);
	}

	// Asks the source once per call whether it holds a language. An answer that failed is reported as an invalid file, as an unreadable
	// file is, with the tag that failed, and reads as null: the source could not tell, and the tag counts as absent.
	private bool? Holds(string languageTag, Dictionary<string, bool?> asked)
	{
		if (asked.TryGetValue(languageTag, out bool? known))
			return known;

		bool? holds;

		try
		{
			holds = _source.HasLanguage(languageTag);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Report(
				new LocalizationIssue(
					Kind: LocalizationIssueKind.InvalidFile,
					Message: $"The source could not tell whether it holds the language '{languageTag}': {exception.Message}",
					LanguageTag: languageTag,
					Exception: exception
				)
			);

			holds = null;
		}

		asked[languageTag] = holds;

		return holds;
	}

	// A load that finds a language loaded while it waits for the lock leaves it, so two first loads do not replace each other.
	private void Publish(string languageTag, List<string> present, bool onlyIfNoneLoaded)
	{
		lock (_loadSyncRoot)
		{
			if (onlyIfNoneLoaded && _state is not null)
				return;

			var state = new LanguageState(languageTag, present);

			foreach (string presentTag in present)
			{
				foreach (string file in _options.PreloadedFiles)
					state.GetOrAddTable(presentTag, file, ReadTable);
			}

			_state = state;
		}

		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LanguageTag)));
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsLanguageLoaded)));
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(IndexerName));
		_propertyChanged?.Invoke(this, new PropertyChangedEventArgs(IndexerPropertyName));
	}

	private bool TryGetValue(string key, [NotNullWhen(true)] out string? value, bool reportMissing)
	{
		value = null;

		LanguageState? state = _state;

		int firstDot = key.IndexOf('.', StringComparison.Ordinal);

		if (state is null || firstDot <= 0 || firstDot == key.Length - 1)
		{
			if (reportMissing)
			{
				Report(
					new LocalizationIssue(
						Kind: LocalizationIssueKind.MissingKey,

						Message: state is null
							? $"No language is loaded, so the key '{key}' cannot resolve."
							: $"The key '{key}' does not name a file and a string.",

						key,
						LanguageTag: state?.Tag
					)
				);
			}

			return false;
		}

		string file = key[..firstDot];
		string inner = key[(firstDot + 1)..];

		bool anyFile = false;

		foreach (string languageTag in state.Chain)
		{
			IReadOnlyDictionary<string, string>? table = state.GetOrAddTable(languageTag, file, ReadTable);

			if (table is null)
				continue;

			anyFile = true;

			if (table.TryGetValue(inner, out string? found))
			{
				value = found;
				return true;
			}
		}

		if (reportMissing)
		{
			Report(
				anyFile
					? new LocalizationIssue(
						Kind: LocalizationIssueKind.MissingKey,
						Message: $"The key '{key}' is missing in '{state.Tag}' and its fallbacks.",
						key,
						LanguageTag: state.Tag,
						FileName: file
					)
					: new LocalizationIssue(
						Kind: LocalizationIssueKind.MissingFile,
						Message: $"The file '{file}' of the key '{key}' exists in no language of '{state.Tag}'.",
						key,
						LanguageTag: state.Tag,
						FileName: file
					)
			);
		}

		return false;
	}

	[SuppressMessage(
		"Design",
		"CA1031:Do not catch general exception types",
		Justification = "A file that cannot be read is reported as an invalid file, and a lookup never throws."
	)]
	private IReadOnlyDictionary<string, string>? ReadTable(string languageTag, string file)
	{
		try
		{
			string? json = _source.ReadFile(languageTag, file);

			return json is null
				? null
				: LocalizationTableReader.Read(
					json,

					(key, message) =>
						Report(
							new LocalizationIssue(
								Kind: LocalizationIssueKind.UnsupportedMarker,
								Message: $"{message} (file '{file}' of '{languageTag}')",
								Key: key.Length == 0 ? null : file + "." + key,
								LanguageTag: languageTag,
								FileName: file
							)
						)
				);
		}
		catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
		{
			Report(
				new LocalizationIssue(
					Kind: LocalizationIssueKind.InvalidFile,
					Message: $"The file '{file}' of '{languageTag}' is unreadable: {exception.Message}",
					LanguageTag: languageTag,
					FileName: file,
					Exception: exception
				)
			);

			return new Dictionary<string, string>();
		}
	}

	// Finds the first language of the chain whose file holds the plural object or the plain string of a key, so every form comes
	// from one file. A file that holds the 'other' form or a plain string wins over one that holds only some other form, which
	// is reported once as a missing 'other' form of that file.
	private FormsSource? FindFormsSource(string key)
	{
		LanguageState? state = _state;

		int firstDot = key.IndexOf('.', StringComparison.Ordinal);

		if (state is null || firstDot <= 0 || firstDot == key.Length - 1)
			return null;

		string file = key[..firstDot];
		string inner = key[(firstDot + 1)..];

		FormsSource? partial = null;

		foreach (string languageTag in state.Chain)
		{
			IReadOnlyDictionary<string, string>? table = state.GetOrAddTable(languageTag, file, ReadTable);

			if (table is null)
				continue;

			var source = new FormsSource(languageTag, table, inner);

			if (source.GetOther() is not null)
			{
				if (partial is not null)
					ReportPartialObject(key, file, partial);

				return source;
			}

			if (partial is null && PluralRules.FormNames.Any(form => source.GetForm(form) is not null))
				partial = source;
		}

		return partial;
	}

	private void ReportPartialObject(string key, string file, FormsSource partial)
	{
		Report(
			new LocalizationIssue(
				Kind: LocalizationIssueKind.MissingKey,
				Message: $"The key '{key}.other' is missing in '{partial.LanguageTag}', so a fallback language supplies the forms.",
				Key: key + ".other",
				LanguageTag: partial.LanguageTag,
				FileName: file
			)
		);
	}

	// The language tag whose plural rule picks the forms: the loaded tag when the file that holds them is the loaded language or one
	// of its parents, which keeps the rule of a region such as pt-PT; the language of the file when it is another one; or the
	// loaded one when no file holds them. It is reported once when it has no rule.
	private string GetPluralLanguageTag(FormsSource? source)
	{
		string? loaded = LanguageTag;

		bool isLoadedChain =
			source is not null
			&& loaded is not null
			&& LanguageFallbackChain.Build(loaded, fallbackLanguageTag: null).Contains(source.LanguageTag, StringComparer.OrdinalIgnoreCase);

		string pluralLanguageTag = (isLoadedChain ? loaded : source?.LanguageTag) ?? loaded ?? _options.FallbackLanguageTag ?? "en";

		if (!PluralRules.HasRule(pluralLanguageTag))
		{
			Report(
				new LocalizationIssue(
					LocalizationIssueKind.MissingPluralRule,
					$"The language '{pluralLanguageTag}' has no plural rule, so its counts take the English rule.",
					LanguageTag: pluralLanguageTag
				)
			);
		}

		return pluralLanguageTag;
	}

	private string Fill(string key, string pattern, IReadOnlyList<object?> positional, IReadOnlyDictionary<string, object?>? named)
	{
		string? languageTag = LanguageTag;
		CultureInfo culture = CultureOf(languageTag);

		return PlaceholderFormatter.Format(
			pattern,
			positional,
			named,
			culture,

			reportIssue: message =>
				Report(new LocalizationIssue(Kind: LocalizationIssueKind.InvalidPlaceholder, Message: $"{message} (key '{key}')", key, languageTag))
		);
	}

	private static CultureInfo CultureOf(string? languageTag)
	{
		if (languageTag is null)
			return CultureInfo.InvariantCulture;

		try
		{
			return CultureInfo.GetCultureInfo(languageTag.Replace('_', '-'));
		}
		catch (CultureNotFoundException)
		{
			return CultureInfo.InvariantCulture;
		}
	}

	private static string LastSegment(string key)
	{
		int lastDot = key.LastIndexOf('.');
		return lastDot < 0 ? key : key[(lastDot + 1)..];
	}

	[SuppressMessage(
		"Design",
		"CA1031:Do not catch general exception types",
		Justification = "A handler of the report must not break the lookup that met the defect."
	)]
	private void Report(LocalizationIssue issue)
	{
		string identity = $"{issue.Kind}|{issue.Key}|{issue.LanguageTag}|{issue.FileName}|{issue.Message}";

		if (!_reported.TryAdd(identity, 0))
			return;

		EventHandler<IssueReportedEventArgs>? handlers = IssueReported;

		if (handlers is null)
			return;

		foreach (EventHandler<IssueReportedEventArgs> handler in handlers.GetInvocationList().Cast<EventHandler<IssueReportedEventArgs>>())
		{
			try
			{
				handler(this, new IssueReportedEventArgs(issue));
			}
			catch (Exception)
			{
				// The handler's failure is the host's, and the lookup goes on.
			}
		}
	}

	/// <summary>The file of one language that holds the plural forms of a key.</summary>
	private sealed record FormsSource(string LanguageTag, IReadOnlyDictionary<string, string> Table, string Key)
	{
		internal string? GetForm(string form) => Table.GetValueOrDefault(Key + "." + form);

		// The string of the other form, or the plain string of a key that has no forms.
		internal string? GetOther() => GetForm("other") ?? Table.GetValueOrDefault(Key);
	}

	/// <summary>The loaded language with the tables its lookups have read.</summary>
	private sealed class LanguageState
	{
		private readonly ConcurrentDictionary<(string LanguageTag, string File), IReadOnlyDictionary<string, string>?> _tables = new();

		internal LanguageState(string tag, IReadOnlyList<string> chain)
		{
			Tag = tag;
			Chain = chain;
		}

		internal string Tag { get; }

		/// <summary>The languages that exist in the source, from the most specific to the fallback.</summary>
		internal IReadOnlyList<string> Chain { get; }

		internal IReadOnlyDictionary<string, string>? GetOrAddTable(
			string languageTag,
			string file,
			Func<string, string, IReadOnlyDictionary<string, string>?> read
		)
		{
			return _tables.GetOrAdd((languageTag, file), static (key, reader) => reader(key.LanguageTag, key.File), read);
		}

		internal HashSet<string> GetOwnKeys()
		{
			// The chain holds only the languages that the source has, so its first entry is a parent when the language itself has no files.
			string own = Tag.Replace('_', '-');
			var keys = new HashSet<string>(StringComparer.Ordinal);

			foreach (((string languageTag, string file), IReadOnlyDictionary<string, string>? table) in _tables)
			{
				if (table is null || !string.Equals(languageTag, own, StringComparison.OrdinalIgnoreCase))
					continue;

				foreach (string inner in table.Keys)
					keys.Add(file + "." + StripPluralForm(inner));
			}

			return keys;
		}

		private static string StripPluralForm(string inner)
		{
			int lastDot = inner.LastIndexOf('.');
			return lastDot > 0 && Array.IndexOf(PluralRules.FormNames, inner[(lastDot + 1)..]) >= 0 ? inner[..lastDot] : inner;
		}
	}
}
