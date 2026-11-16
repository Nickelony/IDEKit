# Releasing the packages

A release gives every package one version, moves the public API baselines into their shipped files, packs the
packages into a local feed and checks what the packs contain. The steps run in this order, because each one reads the
result of the step before it.

1. **Choose the version.** Set `VersionPrefix` and `VersionSuffix` in
   [`Directory.Build.props`](https://github.com/Nickelony/Toolkit/blob/main/Directory.Build.props).
   - Every package takes that one version and depends on the others at exactly that version, as the
     [versions section](ArchitectureEvolutionGuide.md#versions) says.
   - The classes of the [evolution table](ArchitectureEvolutionGuide.md#evolution-after-publication) decide whether the number
     is a major, a minor or a patch.
   - For a stable release, delete the `VersionSuffix` line, and `Version` is the prefix alone.
   - Remove `--prerelease` from every `dotnet add package Nickelony.*` line of the package readmes,
     [`README.md`](https://github.com/Nickelony/Toolkit/blob/main/README.md) and
     [Consumer integration](ConsumerIntegration.md), because a stable readme that keeps the flag installs the next
     preview once a later preview is published.
   - The flag on `roslyn-language-server` belongs to that tool and stays.
2. **Ship the baselines.** In each library project, move the entries of `PublicAPI.Unshipped.txt` into
   `PublicAPI.Shipped.txt` and leave the unshipped file with only its `#nullable enable` header. From then on:
   - A removed or changed member shows as a `*REMOVED*` line in review.
   - The build reports an unlisted public member as RS0016 or RS0017.
3. **Build and test.** Run `dotnet build .\Nickelony.slnx` and `dotnet test .\Nickelony.slnx`. The restore must
   report no NU1901 to NU1904 finding, because `Directory.Build.props` audits the transitive graph at every level.
4. **Repack the feed.** Delete the `.nupkg` and `.snupkg` files of `artifacts\packages`, then pack the solution into
   it. An older-version file left in the folder stays a candidate for a host that restores from the feed. The pack
   restores from nuget.org alone, because the repository's `nuget.config` clears every user-level source.

   ```powershell
   dotnet pack .\Nickelony.slnx -c Release -o artifacts\packages
   ```

5. **Spot-check the packs.** Open the nuspec of one package of each family and one package of each editor engine, and
   read it for:
   - Each in-repo dependency as the exact range `[version]`.
   - Each editor engine, Markdig and TextMateSharp as a range that stops below the next major.
   - The README and the icon in the package.

   Then add the feed as a package source of a host, restore and build it.

`PackedDependencyGuardTests` packs the packages that depend on the bounded libraries into a temporary folder on
every run and reads the same ranges, so step 5 repeats that check on the packages that ship.

The documentation site rebuilds when a push to `main` changes `docs/`, `src/`, `shared/`, `icons/` or
`Directory.Build.props`.
