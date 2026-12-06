# Building QuietMix

Build on Windows with .NET Framework 4.8 and the Microsoft.Web.WebView2 **1.0.4370.26** NuGet package extracted to a directory. Do not copy the WebView2 Runtime into the package. Run this from the repository root:

    powershell -File .\build.ps1 -SdkPath C:\path\to\extracted-WebView2-SDK

The result is dist\QuietMix.exe. The modern front end and SDK loader are embedded. The executable is unsigned unless signed separately. Third-party notices are in third-party/.
## Language checks

The WebView2 interface opens in Russian by default. Choose **EN** in the header to
switch to English, and **RU** to return to Russian. The setting is stored locally
in the existing preferences so the selected language is restored on restart. The
tray and shared settings dialogs follow this choice. The classic fallback's main
window is still Russian.

For a Windows check after building, launch `dist\QuietMix.exe`, switch languages
in both modes, check a per-app dialog and the tray, then close and reopen
QuietMix to verify the preference. `dist\QuietMix.exe --self-test` also exercises
the settings round trip.

The optional browser-only smoke uses a synthetic WebView2 bridge. With Node and
Playwright available, run `node tests/localization.cjs`. It does not exercise
Windows, actual WebView2, native audio or the packaged executable.
