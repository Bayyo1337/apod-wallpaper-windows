# Publishing a release

1. Use the agreed semantic version `X.Y.Z` in `APODWallpaper/APODWallpaper.csproj`, `packaging/APODWallpaper.iss`, `packaging/build-release.ps1` and the installer filename in `README.md`. Match the fallback version in `APODWallpaper/Program.cs`. Version numbers in test fixtures may intentionally represent older releases.
2. Write English and German notes in `docs/releases/vX.Y.Z.md` and update the README link. Compare against the last public release. Include upgrade instructions and check the installer and comparison links. Keep headings and bullets simple because the update window also displays this file.
3. Run the tests and build locally from the repository root in PowerShell.

   ```powershell
   dotnet run --project tests/APODWallpaper.Tests/APODWallpaper.Tests.csproj -c Release
   ./packaging/build-release.ps1
   ```

4. Review the intended commit and push it to the default branch. Push the matching `vX.Y.Z` tag only when ready to publish. The [release workflow](../.github/workflows/release.yml) tests the tagged commit, checks the version and notes, builds a fresh x64 installer and publishes the notes and installer on GitHub.
5. Confirm the remote branch and tag point to the intended commit and the Actions run succeeded. Check that the latest public release contains the expected notes and `APODWallpaper-Setup-X.Y.Z-win-x64.exe`. Run the test command again with `-- --update-live` to download and verify the public installer without executing it. Confirm the test reports the intended version.
