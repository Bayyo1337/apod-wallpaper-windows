# Publishing a release

1. Set the same version in the project, installer, build script and README. Check the fallback version in `Program.cs`.
2. Write `docs/releases/vX.Y.Z.md` and update the README link. Compare against the last public release. Keep headings and bullets simple because the update window also displays this file.
3. Run the tests and build locally from the repository root in PowerShell.

   ```powershell
   dotnet run --project tests/APODWallpaper.Tests/APODWallpaper.Tests.csproj -c Release
   ./packaging/build-release.ps1
   ```

4. Review the intended commit and push it to the default branch. Push the matching `vX.Y.Z` tag only when ready to publish. The [release workflow](../.github/workflows/release.yml) tests the tagged commit, checks the version and notes, builds a fresh x64 installer and publishes the notes and installer on GitHub.
5. Verify the remote branch and tag, the Actions run for that commit, the latest release and its installer asset. Run the test command again with `-- --update-live` to download and verify the public installer without executing it.
