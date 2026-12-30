# Contributing

Thank you for helping. For anything larger than a small correction, please open an issue first, so that nobody works in
vain.

## Build and test

You need the .NET 10 SDK, and Docker for the last two commands.

```
dotnet build
dotnet test --project tests/Folikon.Core.Tests          # also Folikon.Layout.Tests, Folikon.Tests, Folikon.EInvoice.Tests
pwsh eng/check-package.ps1                              # the packages and the examples in new projects
dotnet test --project tests/Folikon.Conformance.Tests   # veraPDF, Mustang, KoSIT, approved pictures, examples
pwsh eng/check-platforms.ps1                            # same files everywhere, Native AOT
```

To use local programs instead of Docker, set `FOLIKON_VERAPDF` to the command of veraPDF, and `FOLIKON_JAVA` to Java 17 or
later. The tests download Mustang and the validator of KoSIT once, to `artifacts/tools`.

## Rules

- **No packages in `src`.** Folikon only uses .NET itself. Packages are fine in tests.
- **A test first.** Each correction comes with a test that failed before.
- **Errors help.** A message says what is wrong, where, and how to fix it. New codes are explained in
  [docs/messages.md](docs/messages.md).
- **Every document stays valid.** If something new can break PDF/A-3a or PDF/UA-1, it has to be an error.
- **Speed.** `pwsh eng/check-speed.ps1` measures it. The tests have limits for memory.

## Pictures and the public API

Some tests compare with files that a person has approved. After a change that you want:

| What | How to approve |
|---|---|
| Pictures of pages | Run the conformance tests with `FOLIKON_APPROVE=1`, look at every changed picture, and commit it |
| [List of the public API](tests/Folikon.Tests/Api) | Run `Folikon.Tests` with `FOLIKON_APPROVE_API=1`, and check that nothing is missing or changed. [Versions](docs/versions.md) says why |

The code in the guide and in both readmes is compiled and run by the tests. Change it in
[tests/Samples/Guide](tests/Samples/Guide) or [examples](examples) as well.

## Publish a version

Only for maintainers. Once, before the first version:

1. Create an environment `nuget` in the settings of the repository, with yourself as a required reviewer and the variable
   `NUGET_USER` with your name on nuget.org (not your e-mail address).
2. Add a [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy on nuget.org for this
   repository, the workflow `release.yml` and the environment `nuget`.

For every version:

1. Set `Version` in [Directory.Build.props](Directory.Build.props) and add the version with its date to
   [CHANGELOG.md](CHANGELOG.md). For the first final version, remove `--prerelease` and the status from the readme and the guide.
2. Push the tag, for example `git tag v1.2.0 && git push origin v1.2.0`.
3. The workflow runs all checks and then waits. Look at the pictures of macOS, and approve.
