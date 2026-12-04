# Building QuietMix

Build on Windows with .NET Framework 4.8 and the Microsoft.Web.WebView2 **1.0.4370.26** NuGet package extracted to a directory. Do not copy the WebView2 Runtime into the package. Run this from the repository root:

    powershell -File .\build.ps1 -SdkPath C:\path\to\extracted-WebView2-SDK

The result is dist\QuietMix.exe. The modern front end and SDK loader are embedded. The executable is unsigned unless signed separately. Third-party notices are in third-party/.