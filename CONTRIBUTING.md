# Contributing to Bastion Tweaker

Thanks for helping. Bug reports, ideas and pull requests are all welcome. Bastion changes
real Windows settings with administrator rights, so changes are held to a careful
standard: every change must be safe, undoable where the page offers Undo, and tested.

## Build and test

You need Windows 11 and the .NET SDK named in `global.json`. Visual Studio is
optional.

```powershell
dotnet restore Bastion.sln
dotnet build Bastion.sln -c Debug -p:Platform=x64
dotnet test Bastion.sln -c Debug -p:Platform=x64
```

Warnings fail the build. The ordinary tests never change your machine. A few tests that
need administrator rights skip on a normal prompt; CI runs them. The end-to-end tests
change Windows on purpose and run only on a disposable virtual machine: see
[docs/TESTING.md](docs/TESTING.md). The layout of the code and the coding style are in
[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

To look at every page without touching your own data, see "Build, test and run" in
[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Commit messages

Commits follow [Conventional Commits](https://www.conventionalcommits.org) with a
scope, because the release notes and the next version are built from them:

```
feat(services): show which services depend on the selected one
fix(clean): keep a folder git still tracks
docs: explain the Locked files limits
```

Use `feat` for something a user can now do, `fix` for a bug, and `docs`, `test`,
`build`, `ci` or `refactor` for everything else. Write the subject in the imperative and
keep it under about 72 characters; explain why in the body when it is not obvious.

## Pull requests

1. Open an issue first for anything larger than a small fix, so we can agree on the
   approach.
2. Branch from `main` and keep one change per pull request.
3. Add or update tests, and run `dotnet test` before you push.
4. Keep every text the app shows in `Resources.resw`.
5. Do not commit pictures, build output or packages. CI runs `tools/check-repo.ps1`
   and fails if you do. App screenshots are published with each release instead.
6. Commit with your GitHub private address, so that your email is not published: run
   `git config user.email <ID>+<login>@users.noreply.github.com` in your clone, with the
   address shown under Settings, Emails on GitHub. Use sample names (alex, Contoso,
   Fabrikam) in paths and test data, never your own. The same check fails otherwise.
7. Fill in the pull request template, including how you tested the change.

Security problems should not be reported in a public issue; see
[docs/SECURITY.md](docs/SECURITY.md).
