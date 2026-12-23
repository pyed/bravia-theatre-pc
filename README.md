# BRAVIA Theatre PC

BRAVIA Theatre PC is a native Windows tray controller and compact WPF quick-controls flyout for compatible Sony BRAVIA Theatre audio systems. It shows the current audio format in the taskbar and provides volume, mute, input, bass, rear-level, sound-field, night-mode, voice-mode, and power controls.

Built with C# and .NET 10, the application communicates directly with the device on the local network after an initial Sony account sign-in is used to obtain local-control credentials.

## Screenshots

<div align="center">
  <img src="assets/screenshots/flyout_1.png" width="31%" alt="BRAVIA Theatre PC dark flyout showing Dolby Atmos" />
  <img src="assets/screenshots/flyout_2.png" width="31%" alt="BRAVIA Theatre PC light flyout showing DTS:X Master Audio" />
  <img src="assets/screenshots/flyout_3.png" width="31%" alt="BRAVIA Theatre PC dark flyout showing DTS-HD Master Audio" />
</div>

## Features

- Live codec and channel display, with distinct badges for Dolby Atmos, Dolby Audio, Dolby TrueHD, DTS/DTS:X, IMAX Enhanced, LPCM/PCM, AAC, DSD, and Sony 360 Reality Audio.
- A Windows 11 Fluent quick-controls flyout with native desktop Acrylic, system light/dark and accent colors, contrast-theme support, and controls for volume, mute, input, a compact bass stepper, optional rear-speaker level, sound field, night mode, voice mode, and power. The mouse wheel changes the volume anywhere in it; on the keyboard, the arrow keys and Page Up/Page Down change the volume, and `M`, `N`, `S`, and `V` toggle mute, night mode, sound field, and voice mode.
- A tray icon that shows the current format, dims while the soundbar is off or away, and carries a mark while it is muted. The mouse wheel over it changes the volume, a middle click mutes, and its menu mutes and switches the soundbar on or off.
- Configurable global shortcuts, registered atomically so a conflicting shortcut cannot leave a partial hotkey setup. A held volume shortcut keeps going.
- A small on-screen display that answers shortcuts and tray-icon gestures, and can announce a new sound format when playback changes to one.
- Embedded Sony OAuth sign-in with PKCE and callback-state verification, a manual browser fallback, explicit device selection when an account contains multiple compatible devices, and a temporary browser profile that is removed after sign-in closes.
- Windows user-scoped credential protection using DPAPI, including silent renewal of expiring local credentials when Sony provides renewable authorization, and recovery when Sony re-registers the soundbar under a new cloud association.
- Automatic local discovery using mDNS first, followed by a bounded subnet probe that fingerprints candidates before connecting. Once the soundbar has been found, the probe runs only on that network (other networks get mDNS only), each sweep continues where the last one stopped, and sweeping pauses after a full pass without an answer, for up to 30 minutes.
- Connection-scoped workers, health polling, command coalescing, stale-command rejection, and clean reconnect/teardown behavior. After the PC wakes or its network changes, it reconnects as soon as the network is back.
- Native Win32 tray integration with Explorer restart recovery, a supported Taskbar Settings shortcut and one-time visibility guidance, taskbar-aware multi-monitor placement, reduced-motion-aware slide animations, click-to-toggle behavior, and show-only single-instance activation.
- Atomic settings storage, Windows startup integration, configurable logging, and optional static host/port override.

Default shortcuts are:

| Action | Shortcut |
| --- | --- |
| Volume up | `Ctrl + Alt + Up` |
| Volume down | `Ctrl + Alt + Down` |
| Toggle mute | `Ctrl + Shift + M` |
| Toggle sound field | `Ctrl + Alt + S` |
| Toggle voice mode | `Ctrl + Alt + V` |
| Toggle night mode | `Ctrl + Alt + N` |

All shortcuts can be changed or disabled in Settings: select one and press the new keys, or Backspace to clear it.

## Supported devices

The protocol is intended for recent Sony systems managed by the Sony BRAVIA Connect app, including:

- BRAVIA Theatre Bar 9 (HT-A9000)
- BRAVIA Theatre Bar 8 (HT-A8000)
- BRAVIA Theatre Quad (HT-A9M2)
- Other compatible Sony home-audio systems exposing the same local control service

Compatibility can vary by model and firmware. Reports with model and firmware details are welcome, but never attach credential files or unredacted diagnostic captures.

## Install and run

### Release executable

Download the appropriate build from [GitHub Releases](../../releases):

- `BraviaTheatrePC.zip` contains the self-contained `BraviaTheatrePC.exe` and does not require a separately installed .NET runtime. Extract it before running. The executable is stored uncompressed so Windows can map its assemblies from disk instead of unpacking them into memory, which is why it is distributed in a zip rather than as a bare download.
- `BraviaTheatrePC-FrameworkDependent.exe` requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) and is a much smaller download.

Run the executable and complete Sony sign-in when prompted.

Each version unpacks a few native libraries into `%TEMP%\.net\BraviaTheatrePC` the first time it runs, and removes the folders earlier versions left there.

Keep the executable at a stable path so Windows can retain your tray-icon placement choice across updates. The first launch offers to open **Taskbar settings**, where you can enable BRAVIA Theatre PC under **Other system tray icons** or drag it from the hidden-icons menu next to the clock.

### Run from source

Requirements:

- Windows 10 or Windows 11, 64-bit
- [.NET SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0) or a later 10.0.4xx patch, as `global.json` selects
- Microsoft Edge WebView2 Runtime for the embedded sign-in experience

```powershell
git clone https://github.com/pyed/bravia-theatre-pc.git
cd bravia-theatre-pc
dotnet run --project src/BraviaTheatre.UI/BraviaTheatre.UI.csproj
```

To create a self-contained single-file build:

```powershell
dotnet publish src/BraviaTheatre.UI/BraviaTheatre.UI.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:DebugType=none -o publish
```

## Sony account setup and credential storage

On first launch, sign in with the Sony account linked to the device in the BRAVIA Connect app. The embedded flow normally captures the `ssh-app://signin` callback automatically. Manual mode opens the same Sony authorization page in the default browser and accepts the complete callback URL.

The application validates the OAuth state before exchanging the authorization code, then requests device-local session credentials. The local credentials and, when Sony supplies them, their expiration time and an optional Sony refresh token are stored in:

```text
%LOCALAPPDATA%\BraviaTheatrePC\credentials.dat
```

The file is encrypted for the current Windows user with DPAPI. The refresh token is retained only when needed to renew Sony/local-control authorization; it is never logged. Short-lived Sony access tokens are not retained. If protected credentials are not present, the application starts Sony account setup and creates them after successful sign-in. Do not copy credential files, callback URLs, browser network captures, or verbose logs into issues, tests, or commits.

Reconfiguring the soundbar's network in BRAVIA Connect can leave it registered under a different cloud association, after which Sony stops issuing local credentials for the stored one. Sony account authorization is still valid in that case, so the application does not ask you to sign in again. When it can prove the replacement is the same physical soundbar, it reassociates silently. Otherwise the flyout offers **Choose soundbar**, which lists the compatible devices currently linked to the account so the selection stays explicit. Until a replacement is installed the application stays offline rather than guessing, and it will not switch devices while the stored association is still listed, when no compatible device is linked, or when more than one could plausibly match.

Use **Sony account setup** from the tray menu or **Sign in again** in Settings to select another account/device or replace local credentials. The existing engine is stopped before the replacement connection starts. WebView2 stores cookies and cached resources only for the active sign-in session; its temporary profile is removed after the dialog closes and recreated if another sign-in is needed.

## Configuration and diagnostics

Settings are stored atomically under `%LOCALAPPDATA%\BraviaTheatrePC\settings.json`. Use the Settings window to configure:

- Windows startup
- A shortcut to Windows Taskbar settings for keeping the tray icon visible
- Whether the mouse wheel over the tray icon changes the volume
- Optional rear-speaker control using Sony's relative `-10` to `+10` range (`0` is neutral)
- The on-screen display, and whether it announces a new sound format (off by default)
- Global shortcuts
- Automatic discovery or a static host/port override
- Critical, Info, or Verbose logging

The settings file also records the network the soundbar was last found on (`SoundbarNetwork`), which limits the subnet probe to that network; it updates itself when the soundbar is found elsewhere. If the soundbar moves to a new network where mDNS does not reach it, set a static host. A settings file that cannot be read is kept as `settings.json.bad` and the defaults are used.

Only this current settings location is read. Daily logs are written to `%LOCALAPPDATA%\BraviaTheatrePC\Logs\BraviaTheatrePC-YYYY-MM-DD.log`; the most recent 14 days are retained.

## Local-network security model

Device control uses cleartext HTTP/2 gRPC on the local network (normally TCP port `55051`). Sony session credentials provide protocol authentication, but the transport is not TLS-encrypted. Run the application only on a trusted LAN, keep the soundbar and PC firmware current, and avoid exposing the control port across the internet or an untrusted network.

See [SECURITY.md](SECURITY.md) for private vulnerability reporting, credential-containment guidance, and supported versions.

## Development

Restore, verify formatting, build, and test from the repository root:

```powershell
dotnet restore BraviaTheatrePC.sln
dotnet format BraviaTheatrePC.sln --verify-no-changes --no-restore
dotnet build BraviaTheatrePC.sln -c Release --no-restore -warnaserror
dotnet test BraviaTheatrePC.sln -c Release --no-build --no-restore
```

The tests cover bounded wire decoding, schema-aware state parsing, client session sequencing, discovery parsing and cancellation, OAuth validation, credential serialization, exhaustive codec taxonomy and packaged badge resources, taskbar-settings guidance, connection teardown, reconnect isolation, stale commands, and snapshot/delta ordering.

See [CONTRIBUTING.md](CONTRIBUTING.md) before submitting changes. Test vectors must be synthetic; real session IDs, HMAC keys, OAuth tokens, device identifiers, and packet captures are prohibited.

## Project structure

```text
bravia-theatre-pc/
├── src/
│   ├── BraviaTheatre.Core/
│   │   ├── Auth/       Sony OAuth and credential models
│   │   ├── Discovery/  mDNS parsing and bounded LAN discovery
│   │   ├── Engine/     gRPC client, state engine, and command queue
│   │   ├── Models/     state and codec taxonomy
│   │   ├── Protos/     Sony control-service definitions
│   │   └── Wire/       bounded protobuf codecs and HMAC helpers
│   └── BraviaTheatre.UI/
│       ├── Controls/   slider, tiles, switches, and animation
│       ├── Models/     application settings
│       ├── Services/   credential store, tray, hotkeys, and startup
│       └── Views/      flyout, tray menu, on-screen display, settings, device selection, and sign-in
└── tests/
    └── BraviaTheatre.Tests/
```

## Acknowledgments

Special thanks to Ryan Ludwig ([@steamEngineer](https://github.com/steamEngineer)) for the reverse-engineering work in [`pybravia-connect`](https://github.com/steamEngineer/pybravia-connect), which provided the reference foundation for this implementation.

## Disclaimer

This independent open-source project is not affiliated with, sponsored by, or endorsed by Sony Corporation. Sony, BRAVIA, BRAVIA Theatre, 360 Spatial Sound Mapping, Dolby, Dolby Atmos, Dolby Audio, DTS, and DTS:X are trademarks of their respective owners.
