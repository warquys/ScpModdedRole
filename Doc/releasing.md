# Releasing a version

For the maintainers. Publishing a release on GitHub sends its package to nuget.org and to the [Packages page](https://github.com/warquys/ScpModdedRole/packages) of the repository (`.github/workflows/publish.yml`).

The package is built on a machine that has the server and the modded game: the client mod needs files that GitHub cannot have.

1. Change the version in `Directory.Build.props`, `Package/ScpModdedRole.csproj`, `Client/Mod.cs`, `Server/ModdedRolesPlugin.cs`, `Tests/Client/ModdedChecks.cs` and `README.md`.
2. Run the tests with the real client, which GitHub cannot do:

   ```powershell
   $env:SLTEST_CLIENT = 1; dotnet test Tests/Server
   ```

3. Commit and push. The package names the commit it comes from: build it after it.
4. Empty `Package/bin/`, then build the package:

   ```text
   dotnet pack Package -c Release
   ```

5. Create the release, with the file attached, on the website or with the GitHub CLI. The tag is `v` and the version:

   ```text
   gh release create v0.0.2-beta Package/bin/*.nupkg --target main --prerelease --generate-notes
   ```

The workflow refuses a package whose version or commit is not that of the tag. A published version can never be replaced: a fix needs a new number.

nuget.org trusts the workflow through a [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy: owner `warquys`, repository `ScpModdedRole`, file `publish.yml`, no environment. If the nuget.org account has another name than the GitHub one, the variable `NUGET_USER` of the repository holds it.
