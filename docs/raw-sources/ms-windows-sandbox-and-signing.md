- URL: https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file (updated 2026-03-31) ;
  https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-sample-configuration (updated 2025-01-24) ;
  https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-overview (updated 2026-10-08) ;
  https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing (updated 2025-06-10) ;
  https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package (updated 2026-04-15) ;
  https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool (updated 2026-04-20) ;
  https://learn.microsoft.com/en-us/dotnet/core/diagnostics/collect-dumps-crash (updated 2026-02-23) ;
  https://github.com/dotnet/runtime/blob/main/docs/design/features/host-startup-hook.md
- Read: 2026-12-27
- Licence: quoted for review (Microsoft Learn; dotnet/runtime is MIT)
- Commit: not recorded; read as web pages

Only what is in quotation marks is the pages' own text. The rest is what the reader noted.

## The Sandbox's file

| Setting | Without it | What the page says |
|---|---|---|
| vGPU | on, except on Arm64 | "Enabling virtualized GPU can potentially increase the attack surface of the sandbox." |
| Networking | on | It "creates a virtual switch on the host and connects the sandbox to it via a virtual NIC". "Enabling networking can expose untrusted applications to the internal network." |
| AudioInput | **on** | |
| VideoInput | off | |
| ProtectedClient | off | On: the connection to the Sandbox runs in an AppContainer |
| PrinterRedirection | off | |
| ClipboardRedirection | **allowed** | |
| MemoryInMB | | Raised to at least 2048 |
| MappedFolder, HostFolder | | "must already exist on the host, or the container fails to start". No relative paths |
| MappedFolder, SandboxFolder | the desktop of the container's user, WDAGUtilityAccount | |
| MappedFolder, ReadOnly | **false** | |

- "Files and folders mapped from the host can be compromised by apps in the sandbox or potentially affect the host."
- "Changes made during a Sandbox session to a mapped folder with write-permissions will persist after a Sandbox is disposed."
- LogonCommand runs "automatically after the sandbox logs on", under the container's user, which "should be an administrator account".
- **The spelling differs between the pages:** the first writes `<vGPU>`, the sample page `<VGpu>`. What the programs on a PC read is in
  [the local findings](ms-windows-sandbox-local-findings.md).
- Overview: "The sandbox is temporary; closing it deletes all software, files, and state." Since 22H2, "data persists through restarts
  initiated within the sandbox".

## Signing a package

- The certificate "must be imported into the Local Machine Trusted People certificate store". "the 'Subject' in the certificate must
  match the 'Publisher' section in your app's manifest."
- signtool's `/fd` must be the hash that the package was made with. makeappx uses SHA256.
- Without a signature: the publisher must hold `OID.2.25.311729368913984317654407730594956997722=1`, `Add-AppxPackage` needs
  `-AllowUnsigned`, and a package with a program in it needs administrator rights.

## Memory dumps of .NET

- `DOTNET_DbgEnableMiniDump`: 1 is on, the default is 0. `DOTNET_DbgMiniDumpType`: 1 to 4, the default is 2. For
  `DOTNET_DbgMiniDumpName` the page gives no default for Windows.
- The page doesn't say whether Windows needs `createdump.exe`.

## Startup hooks of .NET

- `DOTNET_STARTUP_HOOKS` takes an absolute path or an assembly's name. The class is `StartupHook`, without a namespace, with
  `static void Initialize()`. It runs "synchronously, before the main assembly is loaded".
- "Startup hooks are disabled by default on trimmed apps." `StartupHookSupport` is described for trimming only.
