# Updating dependencies

Dependabot updates the NuGet packages, the .NET tool in `.config/dotnet-tools.json`, the .NET SDK in `global.json`, and the GitHub Actions, and [a workflow](.github/workflows/dependabot-auto-merge.yml) merges its pull requests once every check has passed.

These are updated by hand:

- The tools in `.mise.toml`: change the version, run `mise lock <tool>`, and commit both files.
  The .NET SDK is not there: Mise installs the one in `global.json`.

`fuzz.yml` takes the newest Python 3 and RiktigRefactor.Python `main`.

The commits in `corpus/` are not dependencies.
They stay fixed, so that a change in results comes from a change in the tool; see [the design](docs/design.md).
