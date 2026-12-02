# Build and run

These steps are for judges and teammates. They assume Windows, Unity 6000.3.25f1 with
Android Build Support, and the PICO CLI installed.

1. Open `DiscGolf/` in Unity Hub and let packages resolve.
2. File > Build Profiles > Android, then Build. Output goes to `Builds/` (ignored by git).
3. Start the emulator: `pico-cli emulator start`.
4. Install: `pico-cli app install Builds/PICO-DISX.apk`.
5. Launch: `pico-cli app launch <package name>`.

Release APKs are attached to [GitHub Releases](../../releases).

_TODO: fill in the package name and controls once the first scene is playable._
