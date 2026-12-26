- URL: https://learn.microsoft.com/en-us/dotnet/api/system.net.websockets.websocket.createfromstream?view=net-10.0 ;
  https://learn.microsoft.com/en-us/dotnet/core/deploying/ ; https://github.com/advisories/GHSA-5rrx-jjjq-q2r5 ;
  https://learn.microsoft.com/en-us/dotnet/core/install/windows ;
  https://learn.microsoft.com/en-us/dotnet/core/versions/selection ;
  https://github.com/dotnet/runtime/discussions/100880 ;
  https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-certification-process ;
  https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-options/advanced
- Read: 2026-12-25
- Licence: Microsoft Learn: CC BY 4.0; GitHub Advisory Database: CC BY 4.0; the discussion: its authors'. Quoted for review
- Commit: n/a

The quotes were taken out of the pages by a fetching tool, not copied by hand.

## A WebSocket without Kestrel

`WebSocket.CreateFromStream(Stream, WebSocketCreationOptions)`, in `System.Net.WebSockets.dll`:
> Creates a WebSocket that operates on a Stream representing a web socket connection.

The page says nothing about the HTTP request before it. The stream already is "a web socket connection", so whoever calls this
has to read and answer that request.

## A program that brings its own .NET ("self-contained")

> Publishing an SCD creates an app that doesn't roll forward to the latest available .NET security patch.

> Harder to update the .NET version: The .NET Runtime can only be upgraded by releasing a new version of the app.

Which version it brings (the page on selecting a version):
> For self-contained deployments, the RuntimeFrameworkVersion specifies the exact runtime framework version.

## Hearing about fixes (https://github.com/dotnet/announcements, read the same day)

> Subscribe to this repo to be notified about major changes and other noteworthy announcements in .NET Core.

Its issues have a label "Security bulletins". The page names no way to subscribe to those alone.

## A program that uses the installed .NET ("framework-dependent")

> Publishing a framework-dependent deployment creates an app that automatically rolls forward to the latest .NET security patch
> available on the environment that runs the app.

> When no acceptable runtime is installed, the application doesn't run.

Which installer brings what (its table): the .NET Desktop Runtime has no ASP.NET Core Runtime, and the ASP.NET Core Runtime has no
Desktop Runtime.
> To ensure that you can run all .NET apps on Windows, install both the ASP.NET Core Runtime and the .NET Desktop Runtime.

> If you're installing .NET system-wide, install with administrative privileges.

> The .NET installer executables are independent products that can be serviced using Microsoft Update (MU) on Windows. MU is
> different to Windows Update (WU), which is used to service operating system components like .NET Framework.

The page doesn't say whether an ordinary Windows 11 PC has Microsoft Update switched on.

## .NET in an MSIX package (discussion 100880 in dotnet/runtime, about .NET 8)

The question: "If I have an MSIX packaged app is there a .NET 8 MSIX framework package it can use?" An answer by somebody with the
label "Collaborator":
> If desired to package as MSIX, then option is to use self-contained deployment only.

No page of Microsoft's that answers it was found.

## How long the Store takes

> This process can take up to three business days. After your submission passes certification, on average, customers will be able to
> see the app's listing within 15 minutes, depending on their location.

## Paths that the C# compiler writes into its output (`PathMap`)

> This option maps each physical path on the machine where the compiler runs to a corresponding path that should be written in the
> output files.

Among the reasons why it writes a path: "The path of the PDB file is embedded into a PE (portable executable) file."
> Specifying PathMap prevents breakpoints from working in local debug builds. Only set PathMap for production or continuous
> integration builds.

## An example: a hole in Kestrel, CVE-2025-55315

- "Inconsistent interpretation of http requests ('http request/response smuggling') in ASP.NET Core", rated critical, 9.9.
- Affected: ASP.NET Core 8.0.20, 9.0.9 and 10.0.0-rc.1.25451.107, each with everything earlier. Fixed in 8.0.21, 9.0.10 and
  10.0.0-rc.2.25502.107.
- On self-contained programs: "these applications are also vulnerable and must be recompiled and redeployed."
