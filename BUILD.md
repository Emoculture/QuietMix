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

## Release updates

- QuietMix checks `Emoculture/QuietMix` on GitHub after startup and then every 12 hours when automatic checks are enabled. The setting is saved with the rest of the preferences; manual checks still work when it is off.
- A newer compatible release triggers a dismissible animated notice. Release descriptions are rendered as text, with simple headings and lists, without loading links, HTML or images. Only an explicit Install and restart applies the update.
- A compatible stable release is tagged `vX.Y.Z`, has an asset named `QuietMix-Windows-x64.zip` with a GitHub-provided SHA-256 digest, and contains a single root `QuietMix.exe` with Windows x64 headers and product version `X.Y.Z`. When preparing such a release, update `QuietUpdate.Current`, `AssemblyFileVersion`, and the bundled current-version notes in `ui/updater.js`; regenerate the embedded HTML. Prereleases and older versions are not offered.
- Update preparation does not execute downloaded code. After size/hash/executable/version checks, a local helper waits for normal shutdown, swaps the binary atomically, retains `QuietMix.previous.exe`, and starts QuietMix again. If restart cannot be initiated, it attempts to restore the previous file. A regular writable app folder is required. The GitHub SHA-256 verifies that the file matches the release asset, not the identity of a code signer.
- To test the release notification in the browser fixture, use `?update-demo=1` on the generated preview. This displays a simulated release, not a published GitHub asset.

For a responsive alignment smoke test, render the browser fixture to `index.html`
and serve `tests/alignment-fixture.html` beside it. The fixture checks that the
main slider, threshold label/value and source rows stay within the window and align
across mobile, compact and desktop widths without requiring Windows audio devices.
