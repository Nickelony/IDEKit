using System.IO;
using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Links the module name of each <c>require</c> call to the Lua file it names, when that file exists.
/// </summary>
/// <remarks>
/// The module <c>lib.util</c> names <c>lib/util.lua</c> or <c>lib/util/init.lua</c>, searched from the folder
/// of the document and then from each folder above it. A name that matches no file is no link, so a name
/// that is mistyped is not underlined.
/// </remarks>
internal sealed partial class RequireLinkProvider : IDocumentLinkProvider
{
	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
	{
		var links = new List<DocumentLink>();

		if (request.DocumentUri.LocalPath is { } documentPath && Path.GetDirectoryName(documentPath) is { } folder)
		{
			foreach (Match call in RequireCall().Matches(request.DocumentText))
			{
				Group name = call.Groups["name"];

				if (FindModule(folder, name.Value) is { } file)
				{
					links.Add(
						new DocumentLink(new TextRange(name.Index, name.Length), DocumentUri.FromLocalPath(file))
						{
							Tooltip = $"Open {Path.GetFileName(file)}",
						}
					);
				}
			}
		}

		return Task.FromResult<IReadOnlyList<DocumentLink>?>(links);
	}

	[GeneratedRegex("""\brequire\s*\(?\s*(?<quote>["'])(?<name>[A-Za-z0-9_.\-/]+)\k<quote>""", RegexOptions.CultureInvariant)]
	private static partial Regex RequireCall();

	private static string? FindModule(string folder, string module)
	{
		string relative = module.Replace('.', Path.DirectorySeparatorChar);

		for (DirectoryInfo? directory = new(folder); directory is not null; directory = directory.Parent)
		{
			foreach (string candidate in new[] { relative + ".lua", Path.Combine(relative, "init.lua") })
			{
				string path = Path.Combine(directory.FullName, candidate);

				if (File.Exists(path))
					return path;
			}
		}

		return null;
	}
}
