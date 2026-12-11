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

## Liquid Glass renderer

`src/quietmix.html` is the self-contained UI embedded by the Windows build. After editing
`ui/liquid.css`, `ui/liquid-adapter.js` or updating the upstream engine, run
`npm run build:glass` on Node.js 24+ (no npm install needed). `npm run check:glass` checks
that the embedded file matches the sources. The React demo itself is not part of the app.
The unmodified upstream WebGL2 engine is vendored at the revision in `ui/vendor/UPSTREAM`,
licensed under MIT; the adapter preserves QuietMix's existing DOM, bridge and keyboard inputs.
On missing/lost WebGL (or forced colors), the existing controls use CSS/SVG and remain usable.

Browser testing with simulated Windows messages:
`node scripts/render-preview.mjs /path/to/preview/index.html`.
The preview does not read or change system audio and is not included in the executable.
