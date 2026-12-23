# HANDOFF

Living record of work on this repository. Read it first; update it as you go (see
[CLAUDE.md](CLAUDE.md#keep-handoffmd-current)). Times are the reporter's local time.

Last updated: 2026-12-23

## Status

| Item | State |
| --- | --- |
| "Dll was not found." error dialogs after a Remote Desktop session | Fixed in v2.2.8 |
| Error-dialog storm, missing stack traces in the log | Fixed in v2.2.8 |
| gRPC connection pool leaked on every reconnect | Fixed in v2.2.8 |
| Volume slider stops following the soundbar after an interrupted drag | Fixed in v2.2.8 |
| Soundbar connection drops every hour | Fixed in v2.2.8; verified on the reporter's soundbar (section 3) |
| Build on the reporter's PC | The v2.4.0 framework-dependent release asset (checksum and attestation verified) since 2026-12-23 14:14 (section 13); v2.3.5 is kept as `BraviaTheatrePC.exe.2.3.5.bak` |
| Framework-dependent download never starts | Fixed in v2.3.2 (section 8) |
| Soundbar unreachable since 2026-10-14 afternoon | Soundbar-side; reachable again by 2026-10-25, cause unknown (section 9) |
| Daily credential renewal on the open connection (P1-5) | Verified on the device: every renewal in the logs since 2026-10-27 completed in place (section 7) |
| Flyout three times too wide after a display scale change; tray menu dead after Alt+F4 | Fixed in v2.3.3 (section 10) |
| Flyout fully transparent, no edge, after days of sleep and resume | Fixed in v2.3.4 (`01f7463`), which runs on the reporter's PC (section 11) |
| v2.2.8 release | Published 2026-10-13 22:56 UTC with all five assets; CI on `main` green |
| Full audit with prioritized fix proposal | Done 2026-10-14 (section 4) |
| Overnight work, 2026-10-14 | Released in v2.3.0; open checks in section 7 |
| v2.3.0 release | Published 2026-10-14 11:31 (08:31 UTC) with all five assets; Release and CI on `main` green |
| v2.3.1 release | Tag only, no release: its Release run failed at the self-contained publish (`NETSDK1094`, section 8) |
| v2.3.3 release | Published 2026-10-16 (00:59 UTC) with all five assets; both executables passed the startup check; CI on `main` green |
| v2.3.2 release | Published 2026-10-14 16:46 (13:46 UTC) with all five assets; both executables passed the release run's startup check; CI on `main` green |
| v2.3.4 release | Published 2026-11-06 02:26 (2026-11-05 23:26 UTC) with all five assets on the run's second attempt; both executables passed the startup check; CI on `main` green (section 11) |
| v2.3.5 release | Published 2026-11-17 05:05 UTC with all five assets: the second audit's fixes, squashed onto `main` as `67b4e01`, version bump `bf6439d`. CI on `main` green (573 of 573 tests, 0 warnings); the Release run's new guard passed ("Releasing 2.3.5 from main"), tests passed, both executables passed the startup check. Installed on the reporter's PC 2026-11-17 08:13 (section 12) |
| v2.4.0 release | Published 2026-12-23 11:13 UTC with all five assets: the redesign and third audit (`3ed71d2`), the dependency updates of 2026-12-12, version bump `87544f2`. CI on `main` was green before the tag was pushed (681 of 681 tests, 0 warnings, NuGet audit, secret scan, both executables start); the Release run passed its guard, the tests and the startup check. The notes from the tag were added to the release page above the generated list. Installed on the reporter's PC the same day (section 13) |
| Second full audit (source, release pipeline, repository) | Done 2026-11-14 on v2.3.4 by reading (section 12) |
| Fixes for the second audit's findings | Squash-merged into `main` from branch `claude/gifted-hopper-4e650w` on 2026-11-17, released as v2.3.5; everything except P4-10, and two settings for the owner. CI run 71 on the final tree green: 573 of 573 tests on Windows (section 12, "Fixes") |
| Self-contained download bundles .NET runtime 10.0.10 (P4-7) | Fixed in v2.3.5: SDK 10.0.404, runtime 10.0.15. v2.4.0 is built with SDK 10.0.405, which goes with runtime 10.0.16 |
| Build dependencies (2026-12-12) | Merged #25 and #28. Kept .NET 10 in place of #27. The SDK pin is now 10.0.405 and Dependabot skips major SDK upgrades. The project still targets .NET 10. Released in v2.4.0. |
| UI redesign and third audit | Released as v2.4.0 on 2026-12-23: 20 findings fixed (soundbar away for 80 to 94 s after a wake, stale volume echoes, tray icon, sliders, Settings, sign-in progress, contrast themes), new flyout, tray menu, Settings and on-screen display. 681 tests pass and both publishes build (section 13) |
| `feature/tv-follow` (turn the soundbar on with a Samsung TV) | Not wanted: the owner does not want TV-specific features in this project (2026-11-14). It was merged into the branch without being asked for, then reverted; do not merge it. Closing the branch is left to the owner |

Released as **v2.3.2** on 2026-10-14: the framework-dependent download starts again (it never had
since ReadyToRun was enabled), CI restores and publishes exactly as the release does, and both
workflows launch both executables (section 8). v2.3.1 was tagged but never released: its release
failed to build.

Released as **v2.3.0** on 2026-10-14: one commit on `main` with batches 1 to 3, P4-4 and P4-5 from
section 4 (details in section 7), tagged `v2.3.0`; the tag push runs the Release workflow. Minor
version bump: it adds features (tray notifications, credential renewal on the open connection,
per-monitor DPI, software rendering, temp-folder cleanup), not only fixes.

Released before that as **v2.2.8**: one commit on `main`, tagged `v2.2.8`, whose push runs the
Release workflow. It sits on `432853d`, the merge of PR #12 (mDNS answer validation, static-host validation through
`ControlEndpoint`, a NuGet audit that fails on findings). That PR had been merged on GitHub but not
pulled locally, so it was integrated before committing. The one conflict, in `BraviaClient`, kept
both sides: PR #12's `ControlEndpoint.CreateAddress` for the address, and `CreateChannelOptions` for
the options.

## 1. "Dll was not found." dialogs after Remote Desktop (fixed)

### Symptom

After the reporter controlled the PC from an iPad over Remote Desktop while the monitor was off,
a stack of identical modal dialogs appeared: "An application error occurred. Please try the action
again." The daily log showed `DISPATCHER UNHANDLED EXCEPTION: DllNotFoundException: Dll was not
found.` 25 times between 19:55 and 19:57 and 9 more times at 23:22 on 2026-10-13, and on no
other day.

### Evidence

- The running copy (v2.2.7 standalone, started 2026-10-08 05:25) had its native DLLs extracted to
  `%TEMP%\.net\BraviaTheatrePC\ONm7X1fSJznm\`. Only the three DLLs it had loaded were still there
  (`wpfgfx_cor3`, `PresentationNative_cor3`, `D3DCompiler_47_cor3`). The bundle manifest, parsed
  from the exe, lists seven native files; `PenImc_cor3.dll`, `vcruntime140_cor3.dll`, and both
  copies of `WebView2Loader.dll` were gone.
- The surviving DLLs were written 2026-10-02 02:21:58, when an earlier start re-extracted them, and
  the folder was last modified 2026-10-09 03:15:19: the first maintenance window after the files
  turned seven days old. Windows temp cleanup (Storage Sense or Disk Cleanup automatic maintenance)
  deletes `%TEMP%` files older than a week that are not in use. Free disk space was 74%, so it was
  not a low-space cleanup. The extraction folders of older builds had been emptied the same way.
- The Remote Desktop event logs line up exactly. The PC resumed from sleep at 19:55:49, an RDP
  connection from the iPad was accepted at 19:55:53, and the session logon completed at 19:55:55.
  The first exception was logged at 19:55:55.331. The disconnect at 19:57:05 produced the next burst
  at 19:57:05.125. The 23:22 burst came as the reporter returned to the console.
- WPF enables its pen and touch stack the first time a HID digitizer appears in raw input
  (`WispTabletDeviceCollection.ShouldEnableTablets`), on `WM_DEVICECHANGE` with
  `DBT_DEVNODES_CHANGED`, forwarded from WPF's hidden resource-notification window to
  `WispLogic.OnDeviceChange`. That builds a `PenThreadWorker`, whose constructor calls
  `CreateResetEvent` in `PenImc_cor3.dll` on the UI thread. A Remote Desktop client with touch
  support adds exactly such a digitizer. With the DLL deleted, every later device-change broadcast
  threw again.
- The message names no DLL because single-file builds do not ship `mscorrc.dll`, the runtime's
  message resources, so CoreCLR falls back to the default text. Reproduced: a P/Invoke into a
  missing DLL on a runtime copy without `mscorrc.dll` gives exactly
  `DllNotFoundException: 'Dll was not found.' HResult=0x80131524`; with `mscorrc.dll` present it
  gives `Unable to load DLL 'PenImc_cor3.dll' or one of its dependencies`.
- The dialogs stacked because the handler showed a modal `MessageBox` for every exception, and the
  dialog's message loop delivered the next device-change message while it waited.
- Not the cause: screen resolution, and the monitor being off. Remote Desktop's touch device was
  the trigger; the deleted file was the cause.

### Latent failures with the same cause, found while testing

- Sony sign-in: `CoreWebView2Environment` needs `WebView2Loader.dll`. `AuthDialog` catches the
  failure and silently falls back to manual sign-in.
- Exit: WPF's C++/CLI text layer (`DirectWriteForwarder`) calls `vcruntime140_cor3.dll` from its
  runtime teardown, so quitting the app after the cleanup crashes with an unhandled
  `DllNotFoundException` (exit code `0xE0434352`).

### Fix

- `src/BraviaTheatre.UI/Services/BundledNativeLibraries.cs` (new): at startup, `App.OnStartup` loads
  `PenImc_cor3`, `PresentationNative_cor3`, `wpfgfx_cor3` (which brings `D3DCompiler_47_cor3`),
  `vcruntime140_cor3`, and `WebView2Loader` through the assembly that imports each, using the
  runtime's DllImport probing. A loaded DLL cannot be deleted, and the host restores missing files
  on the next start. If `PenImc_cor3.dll` still cannot be loaded, the app sets
  `Switch.System.Windows.Input.Stylus.DisableStylusAndTouchSupport` before any window exists, so
  touch degrades to mouse input instead of throwing.
- Rejected alternative: setting `IncludeNativeLibrariesForSelfExtract=false` and shipping the DLLs
  beside the exe. It avoids `%TEMP%` entirely but changes both release assets (the
  framework-dependent exe would need `WebView2Loader.dll` beside it, so it would become a zip too).
  That is a release decision for the maintainer.
- Rejected alternative: disabling WPF's stylus support outright. Touch would still work as mouse
  input, but touch scrolling in the flyout's `ScrollViewer` would stop working.

### Verification

- `NativeLibraryPinningTests`: every native DLL that any WPF assembly imports and ships is pinned;
  each pin resolves through an assembly that really imports it; all pins load; failures are
  reported without stopping the rest. Removing `vcruntime140_cor3` from the list makes the coverage
  test fail.
- Single-file harness, published like the release, compiling the real `BundledNativeLibraries.cs`.
  It deletes every extracted file that is not in use, then runs WPF's pen-thread start
  (`PenThreadPool.GetPenThreadForPenContext`) and `CoreWebView2Environment.GetAvailableBrowserVersionString`.
  Without pinning, both fail with `DllNotFoundException: Dll was not found.` and the process crashes
  at exit. With pinning, both succeed and the process exits with code 0. The only deletable file
  left is the unused duplicate `runtimes\win-x64\native\WebView2Loader.dll`.
- Not verified: the full app during a real Remote Desktop touch session.

## 2. Other fixes in the same change

- **Error-dialog storm.** `ErrorDialogGate` (new) allows one error dialog at a time and shows the
  same failure (exception type plus throwing method) at most once every ten minutes. Every
  occurrence is still logged. Tests: `ErrorReportingTests`.
- **Stack traces in the log.** `App.FormatExceptionForLog` appends up to 16 frames of the innermost
  exception on the same line, and the fatal handler now logs the full exception instead of only its
  type. With this in place, the log would have pointed straight at `PenThreadWorker`.
- **gRPC connection pool leak.** `GrpcChannel` does not dispose a handler it was given unless
  `DisposeHttpClient` is true (grpc-dotnet 2.84.0 `GrpcChannel` constructor). `BraviaClient` gave it
  a `SocketsHttpHandler` with infinite idle timeout and 15 s keepalive pings, so each reconnect
  orphaned a pool. In practice the soundbar closed the old TCP connections; only one connection was
  open after 5.8 days. Fix: `BraviaClient.CreateChannelOptions` sets `DisposeHttpClient = true`.
  Test: `ClientProtocolTests.DisposingTheChannelDisposesItsConnectionPool`.
- **Volume slider.** `_isDraggingSlider` was cleared only by `PreviewMouseUp`. A drag that lost mouse
  capture (flyout hidden mid-drag, Alt+Tab) left it set, and the slider stopped following the
  soundbar. It is now also cleared on `LostMouseCapture`. Test: added to
  `ReleasePolishTests.FlyoutCompiledXamlLoadsWithReleaseControls`.

Every new test was confirmed to fail with its fix reverted. On the final v2.2.8 tree, with the
session renewal and PR #12 included: `dotnet format` clean, Release build with `-warnaserror` has no
warnings, 420 of 420 tests pass, and the NuGet audit (as the CI step parses it) finds nothing. The
Release workflow's steps also ran locally with `Version=2.2.8`: restore for `win-x64`, tests with
`-warnaserror`, and both publish variants.

## 3. Hourly disconnect (fixed, verified on the device)

### Evidence

Every day in the logs, about 60 minutes after each (re)connect:

```text
[Engine] Keepalive poll failed: InvalidOperationException
[Engine] Notify stream ended: RpcException (StatusCode=Cancelled)
[Engine] Connection worker cleanup warning: InvalidOperationException
```

For example, a connection made at 16:30:17 failed at 17:30:19, the next at 18:30:44, and so on,
24 times a day. The keepalive just before each failure, 25 s earlier, succeeded.

### Mechanism

The soundbar ends its local session about an hour after the handshake. Every `GetStatesWithAuth`
after that is rejected with a status that `BraviaClient.GetInitialStatesAsync` treats as "path
unsupported" (`InvalidArgument`, `NotFound`, `OutOfRange`). The keepalive snapshot therefore comes
back empty, `KeepAlivePollLoopAsync` throws `InvalidOperationException("Keepalive returned no
monitored state.")`, and the engine tears the connection down. The notify stream is not closed by
the device: it only ever ends with `Cancelled`, our own cancellation, right after the keepalive
failure. Each reconnect publishes the Disconnected state (the tray shows "Disconnected —
retrying..."), waits the 5 s backoff, re-runs discovery, and handshakes again. Commands sent during
the gap are dropped.

The reference implementation, steamEngineer/pybravia-connect, does not handle session expiry at
all; there is no documented session lifetime to rely on.

### Verified on the device (2026-10-14, HT-A9000)

- Connection established 00:38:09 (handshake); proactive renewal on the open connection at
  01:28:21 ("Device session renewed; handshake completed on the open connection.", then "Live notify
  stream started on the renewed session."), no errors.
- Sampled every 30 s through the window where the old code always dropped the connection (about
  01:38:09 to 01:38:34) and on to 01:43: the same TCP connection stayed established throughout, no
  keepalive failure, no reconnect, and no reactive renewal was needed. So the soundbar accepts a
  second handshake on the open connection, and the renewed session outlives the original's hour.
- Not observed: a pushed notification on the reopened stream. Nothing on the soundbar changed during
  the window, and state updates are only logged at Verbose. The stream is opened exactly as on a new
  connection, after the handshake.

### Fix

- `BraviaEngine.KeepAlivePollLoopAsync` renews the session on the open connection once
  `DeviceSessionRenewalInterval` (50 minutes) has passed since the handshake: it runs
  `InitializeSessionAsync` again (ConfirmSignin, ConfirmKeys, GetSessionRandom), the same handshake
  a new connection performs.
- Reactive fallback: if a keepalive snapshot comes back empty, it renews once and polls again.
- `NotifyStreamGate` (new, `src/BraviaTheatre.Core/Engine`) closes the notification stream before
  the handshake and holds its replacement back until the handshake finishes, so the new stream binds
  to the renewed session. `NotifyLoopAsync` reopens a stream that a renewal closed instead of ending
  the connection.
- If the renewal handshake fails, or the poll after it is still empty, the keepalive throws as
  before and the engine reconnects, so the worst case is the old behavior.
- The engine takes an optional `TimeProvider` (internal constructors) so tests control the clock.
- Logging: "Device session renewed; handshake completed on the open connection." and "Live notify
  stream started on the renewed session." are Info level; the triggers are Verbose. A failed
  renewal surfaces as the existing Critical "Keepalive poll failed" line.
- Tests: `DeviceSessionRenewalTests` (reactive, proactive, not-yet-due, failed renewal, and three
  `NotifyStreamGate` ordering and race cases); `EmptyKeepaliveSignalsConnectionFailureAndReconnects`
  now also asserts one renewal attempt before reconnecting. Disabling reactive renewal, proactive
  renewal, or the stream reopen each fails its tests. The four engine suites passed 25 times in a
  row before PR #12 was merged and 15 times after it.
- Risk that was accepted and then ruled out on the HT-A9000: had the soundbar rejected a second
  handshake on the same connection, the proactive renewal would have reconnected at 50 minutes
  instead of 60. Other models or firmware could still behave that way; a Critical "Keepalive poll
  failed" line about 50 minutes after each connect would be the sign.

## 4. Open findings and proposed fixes (full audit, 2026-10-14, on v2.2.8)

Scope: all source including PR #12, XAML, tests, a build with every .NET analyzer enabled
(`-p:AnalysisMode=All`), line coverage, dependencies, CI and release workflows, GitHub repository
settings, and assets. Effort: S is under an hour, M is about half a day, L is days. IDs are stable;
when an item is done, move it to a done section rather than renumbering.

Measurements behind the items:
- Coverage is 46% of lines overall. Core logic is well covered (engine 80%, credential lifecycle
  93%, OAuth 79%). `App.xaml.cs` is at 4% (489 lines); `AuthDialog`, `SettingsWindow`, and
  `TrayMenuWindow` are at 0%; the real `BraviaClient` is at 13%; `NotifyParser` is at 46% and
  `ProtobufWireCodec` at 53%, both parsing untrusted network input.
- The analyzer sweep gave 485 warnings. Triaged, none is a real defect in production code: every
  CA2025 and CA2000 hit is disposed after its work is awaited or cancelled. Mostly test-code noise.
- Dependencies are current apart from PR #14 and `Microsoft.NET.Test.Sdk` 18.11.0. Nothing is
  deprecated or vulnerable. Tests are hermetic: no network, no sleeps.

### P1: defects with user impact

| ID | Finding | Evidence | Proposed fix | Effort |
| --- | --- | --- | --- | --- |
| P1-1 | A static host with zero-padded octets connects to the wrong address: `192.168.1.010` becomes 192.168.1.8. | `ControlEndpoint.IsDottedQuad` accepts leading zeros; `IPAddress.Parse` reads them as octal (reproduced). | Reject octets with a leading zero, or build the address from the decimal bytes; add test cases. | S |
| P1-2 | The app is only system-DPI aware, so its windows are bitmap-scaled (blurry) on a monitor whose scale differs from the primary's, and after a Remote Desktop session changes the DPI. | `GetProcessDpiAwareness` returns 1 for the running app; the exe's manifest declares no DPI awareness. The code already expects per-monitor DPI (`GetDpiForWindow`, `WM_DPICHANGED` handling). | Add an `app.manifest` declaring `PerMonitorV2` and Windows 10/11 `supportedOS`; check flyout placement on mixed-DPI monitors and over RDP. | S-M |
| P1-3 | Sign-in can hang: a popup from Sony's login page (for example social sign-in) opens in a separate WebView2 window where the `ssh-app://` callback is not intercepted, and a WebView2 crash leaves a blank dialog. | `AuthDialog` handles only `NavigationStarting`; no `NewWindowRequested` or `ProcessFailed` handler. | Handle `NewWindowRequested` by navigating the same view; on `ProcessFailed`, switch to manual mode. | S |
| P1-4 | PR #14 bumps WebView2 1.0.4191.47 to 1.0.4258.31, a library the app pins at startup, but its green CI predates v2.2.8 and never ran the pinning tests. | PR #14 checks are from 2026-10-09. | `@dependabot rebase`, let CI run `NativeLibraryPinningTests`, then merge. | S |
| P1-5 | Renewing the 24-hour local credentials still drops the connection once a day (Disconnected state, discovery, new handshake). | `KeepAlivePollLoopAsync` returns to force a reconnect when the keys near expiry; observed 2026-10-14 00:38. | Renew the credentials while connected, then repeat the handshake on the open connection with the new keys (`BraviaClient` accepting new credentials, reusing the session-renewal path). Verify on the device. | M |

### P2: reliability and user experience

| ID | Finding | Evidence | Proposed fix | Effort |
| --- | --- | --- | --- | --- |
| P2-1 | Every deliberate reconnect logs `[Critical] Notify stream ended: RpcException (StatusCode=Cancelled)`. | gRPC reports the engine's own cancellation as `RpcException`, which the `OperationCanceledException` filter in `NotifyLoopAsync` misses. | Also accept `RpcException { StatusCode: Cancelled }` while the connection token is cancelled. | S |
| P2-2 | When sign-in or a soundbar choice is needed, nothing tells the user; only the flyout card and tooltip change, so an app running for days can stop working silently. | `SoundbarUiPresentationFactory`; no notification path. | Show a tray balloon once per transition (`NIF_INFO`; `NOTIFYICONDATA` in `NativeTrayIcon` already has the `szInfo` fields). | S-M |
| P2-3 | Credential and settings files are renamed into place without being flushed; a power cut can leave an empty `credentials.dat` and force a new sign-in. | `SonyCredentialStore.TrySave`, `AppSettings.TrySave` | Write through a `FileStream` with `Flush(flushToDisk: true)` before `File.Move`. | S |
| P2-4 | `AppSettings.StartWithWindows` is written but never read; the Run key is the real state and they drift (on the reporter's PC the file says true, the registry has no entry). Autostart enabled while running from inside the zip would register a temporary path. | `SettingsWindow.BtnSave_Click`, `AutoStartService` | Drop the field or reconcile it from the registry; warn when the exe path is under `%TEMP%`. | S |
| P2-5 | Windows 10 shows missing glyphs: icons use `Segoe Fluent Icons`, which ships only with Windows 11, though the README supports Windows 10. | `FlyoutWindow.xaml`, `SettingsWindow.xaml`, `TrayMenuWindow.xaml` | `FontFamily="Segoe Fluent Icons, Segoe MDL2 Assets"`. | S |
| P2-6 | The error dialog says "Please try the action again" even for failures in background messages. | `App.OnStartup` | Reword, and mention the log. | S |
| P2-7 | Discovery runs on every reconnect when no static host is set. | `BraviaEngine.WorkerLoopCoreAsync` | Try the last discovered host first. | S-M |
| P2-8 | Unsupported paths are queried again on every 25 s keepalive; at Verbose each writes a log line. | `BraviaClient.GetInitialStatesAsync` | Remember unsupported paths per connection and skip them. | S |
| P2-9 | `ConfirmSignin`'s `success` field is ignored. | `BraviaClient.InitializeSessionAsync` | Treat `success == false` as a rejected handshake. | S |
| P2-10 | Dragging the rear-level slider sends one command per step, two RPCs each; volume is coalesced, rear is not. | `BraviaEngine.CommandDrainCoreAsync` | Coalesce `sound_setting.volume.rear` like `volume`. | S |
| P2-11 | Discovery accepts the first device that answers the control service; it does not check that it is the soundbar the credentials belong to. Since PR #12 the address must be local, but identity is unchecked. | `MdnsDiscovery.ParseResponse` | Compare an identity from the mDNS TXT record with the credentials' device id, if the firmware exposes one. | M |

### P3: maintainability and tests

| ID | Finding | Proposed fix | Effort |
| --- | --- | --- | --- |
| P3-1 | The orchestration code is the least tested: `App.xaml.cs` 4%, three windows 0%. WPF allows one `Application` per test run, so UI checks pile into one STA test. | Move startup, engine replacement, device recovery, and state dispatch into a WPF-free class with tests; add a shared STA fixture so UI tests can be separate. | M-L |
| P3-2 | The real `BraviaClient` (13%) is only exercised through fakes. | Test it against a fake HTTP/2 handler that speaks gRPC framing: session-random rotation, unsupported-path classification, renewal. | M |
| P3-3 | Parsers of untrusted network input are about half covered. | Seeded randomized tests that feed arbitrary bytes to `NotifyParser`, `StatesCodec`, `ProtobufWireCodec`, and `MdnsDiscovery.ParseResponse`, asserting they never throw and stay bounded. | S-M |
| P3-4 | Dead code, including a lenient OAuth code parser that skips the state check. | Remove `SonyOAuth.ParseAuthorizationCode` (used only by its tests), `StatesCodec.BuildGetStatesRequest`, `MdnsDiscovery.GetActiveIPv4Addresses`, `FlyoutWindow.ToggleFlyout`/`ShowFlyout()`/`PositionNearTray`, `FlyoutTransitionController.ForceHidden`, `NativeTrayIcon.LeftClickAction`, `SoundbarState.Input`, `AppSettings.Load()`/`Save()`. | S |
| P3-5 | `App.Log(string)` picks the level by matching words in the message, so rewording a message can silently change whether it is logged. | Pass explicit levels at call sites. | S-M |
| P3-6 | Win32 declarations are duplicated across four files and lack a DLL search-path restriction (CA5392, 27 hits). | One `NativeMethods` class using `LibraryImport`, with `DefaultDllImportSearchPaths(System32)`. | S-M |
| P3-7 | `BraviaEngine` is 1,500 lines; `ApplySnapshotCore` and `ApplyDeltaCore` each map every path to a field. | One table-driven path-to-field map used by both. | M |
| P3-8 | Small analyzer fixes worth taking. | Culture-explicit `StartsWith` in `SettingsWindow`, cached `JsonSerializerOptions`, `SHA256.HashData`. | S |

### P4: release, security, and project

| ID | Finding | Proposed fix | Effort |
| --- | --- | --- | --- |
| P4-1 | Release executables are unsigned, so SmartScreen warns about an unknown publisher. | Authenticode signing in `release.yml` (SignPath Foundation is free for open source; Azure Trusted Signing is low cost). | M |
| P4-2 | `main` has no branch protection or ruleset; Dependabot security updates are off; there is no code scanning. | Enable security updates and CodeQL for C#; optionally a ruleset requiring CI, with an owner bypass for direct commits. | S |
| P4-3 | The MIT-licensed repository ships artwork taken from Sony's app (Dolby Atmos, Dolby Audio, TrueHD, DTS-HD, DTS:X tiles; an IMAX mark) in `assets/icons/raw` and the PNGs built from it. MIT cannot license third-party artwork. | Have the licensing reviewed; replace with original badges or add a notice excluding third-party marks. (Not legal advice.) | S-M |
| P4-4 | 153 MB private bytes after days of running, against ~23 MB idle. Not a leak: WPF hardware rendering loads the NVIDIA driver (`nvgpucomp64.dll` 106 MB, `nvd3dumx.dll` 42 MB) on the first flyout open. | Try `RenderMode.SoftwareOnly`; check the acrylic backdrop visually first. | S to try |
| P4-5 | Native libraries are extracted to `%TEMP%` and leave a folder per release (ten on the reporter's PC). | Ship them beside the exe in the zip; the framework-dependent build would become a zip too. A release decision. | M |
| P4-6 | No update check and no way to remove local data. | Optional update check against GitHub releases; a "remove my data" action (credentials, logs, Run entry) and an uninstall section in the README. | M |

Looked at and found sound: bounded protobuf and mDNS parsing, OAuth with PKCE and a constant-time
state check, DPAPI credential storage with atomic replace, serialized credential renewal, theme
resources throughout the XAML (no hard-coded colors), automation names on icon buttons, hermetic
tests, CI with pinned action SHAs, gitleaks, Dependabot version updates, and a clean NuGet audit.

## 5. Working notes

- **Toolchain.** The reporter's PC had only the .NET 10.0.12 runtime. SDK 10.0.302 was installed
  system-wide with `winget install --id Microsoft.DotNet.SDK.10 --version 10.0.302 --exact`.
  `global.json` now pins 10.0.405, so building there next time needs
  `winget install --id Microsoft.DotNet.SDK.10 --version 10.0.405 --exact` (or any later 10.0.4xx).
- **Working from a Linux cloud container** (2026-11-14). The SDK download host is blocked there, but
  Ubuntu's archive has `dotnet-sdk-10.0` (10.0.1xx). With a copy of the tree that leaves out
  `global.json`, and `EnableWindowsTargeting=true` set in the environment (MSBuild reads it as a
  property, and `dotnet format` takes no `-p`), restore, `dotnet format --verify-no-changes` and the
  `-warnaserror` Release build all run, XAML included. WPF tests cannot run on Linux, but a scratch
  `net10.0` test project named `BraviaTheatre.Tests` (so Core's `InternalsVisibleTo` applies) that
  links the test files without WPF or UI references runs the Core tests: 367 of them on 2026-11-14.
  Extract the copy with fresh timestamps (`tar -m`): with the repository's old mtimes MSBuild reuses
  a stale Core build. PowerShell for testing workflow scripts: `dotnet tool install --tool-path
  <dir> PowerShell --version 7.6.0` (7.7.0 needs a newer runtime). `claude/**` branches do not run
  CI on push; start it with `workflow_dispatch` on the branch. Dependabot's branches show whole-file
  diffs against the CRLF tree; compare with `git diff --ignore-cr-at-eol`.
- **The reporter's install.** The standalone exe runs from `%USERPROFILE%\Documents\bin\`. It is
  not registered in `HKCU\...\Run` (it was started from Explorer), even though `settings.json` says
  `StartWithWindows: true`; see the finding in section 4. Backups in that folder follow the pattern
  `<name>.exe.<version>.bak`.
- **Reading a bundle.** The single-file manifest can be parsed from the exe: find the 32-byte bundle
  signature in the app host, read the header offset from the 8 bytes before it, then the
  `Microsoft.NET.HostModel` manifest (v6: offset, size, compressed size, type, path per entry). The
  bundle id is the extraction folder name.
- **Where messages come from.** Scanning IL for `newobj DllNotFoundException::.ctor()` showed that no
  WPF code throws the parameterless form. `Marshal.GetExceptionForHR(0x80131524)` produces the same
  text, which led to the missing `mscorrc.dll`.

## 6. Deployments to the reporter's PC

| When | Build | Result |
| --- | --- | --- |
| 2026-10-14 00:22 | Working tree with fixes from sections 1 and 2; standalone single-file publish, version still `2.2.7+4f0fa58`; SHA-256 `c67c2f4e72fe3d828e9efe74867b87e270e4e3dad236c56d0189e766fce53f49`; bundle id `1cLnBSe7xu02` | Reconnected to the soundbar within a second; `PenImc_cor3`, `PresentationNative_cor3`, `wpfgfx_cor3`, `D3DCompiler_47_cor3`, `vcruntime140_cor3`, and `WebView2Loader` all loaded from the extraction folder; nothing logged at Critical. Replaced at 00:31. |
| 2026-10-14 00:31 | Adds the session renewal from section 3; SHA-256 `17714fe884f502e59df9677c28fe093dc4107bb3f098fae9f6db4de15fe48d9c`; bundle id `ba0CB2aUid0j` | Running. Handshake at 00:31:18; all six native DLLs pinned. At 00:38:01 the engine reconnected as designed to renew the 24-hour local credentials (they expired at 00:42); the new connection's handshake at 00:38:09 restarted the device-session clock. At 01:28:21 the proactive renewal succeeded on the open connection and the notify stream reopened, with no errors. The connection then stayed up through the old drop window and past 01:43 (section 3). Restarted at 01:43:31 only to restore the log level; it reconnected within a second. |

For the verification window `LogLevel` in the reporter's `settings.json` was set to `Info` (00:31 to
01:43). It has been restored; the file is byte-identical to the original, and the app was restarted
so the running copy logs at `Critical` again.

The deployed build was made from `4f0fa58` plus these changes, so it lacks PR #12's discovery and
static-host hardening and reports itself as 2.2.7. Replace it with the v2.2.8 release build (same
procedure) to bring the install in line with `main`.

Procedure: stop the running copy (force-stop; a normal Exit from the broken v2.2.7 would hit the
missing `vcruntime140_cor3.dll` at shutdown), keep the original as
`Documents\bin\BraviaTheatrePC.exe.2.2.7.bak` (SHA-256 `ea1272602fa4c38ce89b2e4481c71c79ff193a771babf69773fdf178deecc95e`),
copy the new exe over `BraviaTheatrePC.exe`, and start it with `explorer.exe <path>` so it runs in
the desktop session, outside the agent's process tree. Rollback: stop it, copy the `.bak` back.

## 7. Overnight work, 2026-10-14 (released in v2.3.0)

The reporter asked for batches 1 to 3 from section 4, plus P4-4 (memory) and P4-5 (packaging), to
be implemented and tested on their PC while they slept. All of it was released as v2.3.0 the next
morning, at the reporter's request; PR #14, merged during batch 1, was already on `main`.

### Batch 1 (done; 427 tests pass)

- P1-1: `ControlEndpoint` builds IPv4 addresses from the decimal octets, so `192.168.1.010` is
  192.168.1.10. Tests added; reverting the fix fails three cases.
- P1-3: `AuthDialog` hosts popups in its own window on the same WebView2 environment and intercepts
  the `ssh-app://` callback there too; `ProcessFailed` (browser or renderer exited, unresponsive)
  switches to manual mode. Not exercised against Sony's page.
- P1-4: PR #14 rebased by Dependabot; its CI ran all 420 tests (including the pinning tests) against
  WebView2 1.0.4258.31; merged as `62a1c83` and pulled.
- P2-1: the engine's own cancellation, which gRPC reports as `RpcException(Cancelled)`, no longer logs
  "Notify stream ended". Test with a fake that cancels the way Grpc.Net.Client does.
- P2-3: `DurableFile.WriteNew` flushes to disk before the rename, for credentials and settings.
- P2-4: `AppSettings.StartWithWindows` removed (old files still load); Settings refuses to register
  autostart from a temp folder (`AutoStartService.IsTemporaryLocation`, tested).
- P2-5: icon font fallback `Segoe Fluent Icons, Segoe MDL2 Assets`; all nine glyphs used were checked
  present in both fonts.
- P2-6: the error dialog no longer assumes the user just did something.
- P2-7: the engine remembers the soundbar after a successful handshake and reconnects there first,
  forgetting it if that attempt fails before a session exists. Discovery is injectable for tests
  (`DiscoveryReuseTests`; removing either the remembering or the forgetting fails a test).
- P2-8: an unsupported path is logged once per connection, not on every 25 s keepalive. It is still
  queried each time: a path rejected in standby may be supported once the soundbar is on.
- P2-9: `ConfirmSignin`'s success flag is logged (Verbose) when false, not enforced. Proto3 reads an
  absent field as false, so enforcing it could break devices that never set it. Device evidence
  pending.
- P2-10: rear-level slider commands are coalesced like volume (theory test for both; there was no
  coalescing test at all before).
- P2-11: not feasible through mDNS. The reporter's soundbar advertises only `capId`, `dest`, `fwVer`,
  `ifVer`, `imName`, `ipAddr`, `mColor`, `mNumber`, `protoVer`, `rCounter`, none of which matches the
  account's device id. The handshake (`ConfirmSignin` sends the hash of the expected device id) is
  the identity check; whether a mismatch shows in its success flag needs the P2-9 evidence.
- P3-4: removed `SonyOAuth.ParseAuthorizationCode` (and its test), `StatesCodec.BuildGetStatesRequest`,
  `MdnsDiscovery.GetActiveIPv4Addresses`, three `FlyoutWindow` entry points,
  `FlyoutTransitionController.ForceHidden`, `NativeTrayIcon.LeftClickAction`, `SoundbarState.Input`,
  `AppSettings.Load()`/`Save()`, `AutoStartService.SetAutoStart`.
- P3-8: `SHA256.HashData`, cached `JsonSerializerOptions`, ordinal key-name check in Settings.

### P4-5 packaging (done; release assets unchanged)

Decision: keep shipping one executable; do not ship the DLLs beside it. The reporter keeps loose
single-file tools in `Documents\bin` with `.bak` copies for rollback. Seven files there would clutter
a shared folder, could be overwritten by another app's `wpfgfx_cor3.dll` or `WebView2Loader.dll`, and
an `.exe.bak` paired with newer DLLs is a broken rollback. Both reported problems are fixed without
changing the download:

- Deletion under the running app: fixed in v2.2.8 (every extracted library is pinned; loaded files
  cannot be deleted). The host restores missing files at the next start.
- A folder per release: new `BundleExtractionCleanup` runs at startup (background, after the
  single-instance check) and deletes other bundle folders under `%TEMP%\.net\BraviaTheatrePC`,
  `...\BraviaTheatrePC-FrameworkDependent` and the current executable's name, then the emptied
  parent. It keeps any folder in `NATIVE_DLL_SEARCH_DIRECTORIES` or holding a loaded module, and
  skips folders it cannot delete. Verified on the reporter's PC: 12 + 1 stale folders went, the
  running build's folder stayed. Tests: three cases; removing the keep check or the catch fails one.
- The publish folder now holds only `BraviaTheatrePC.exe` (`WebView2NeverCopyLoaderDllToOutputDirectory`
  drops the package's duplicate loader under `runtimes\`, `PublishReferencesDocumentationFiles` the
  XML docs; a development build still gets the loader under `runtimes\` from the SDK). CI and the
  release workflow fail if anything else appears beside the executable, and `PublishFootprintTests`
  pins `IncludeNativeLibrariesForSelfExtract=true` and keeps it off the command lines.
- Considered and rejected: `IncludeNativeLibrariesForSelfExtract=false` (measured: standalone exe plus
  six DLLs, framework-dependent exe plus `WebView2Loader.dll`); a custom extraction directory (the
  host only reads `DOTNET_BUNDLE_EXTRACT_BASE_DIR` from the environment, before managed code runs).

### P4-4 memory (done; software rendering)

`App.OnStartup` sets `RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly` before any window
exists. Measured on the reporter's PC (RTX 4080 SUPER, display off, 1280x720 fallback mode), same
code with and without the line, fresh start, then five flyout open/close cycles:

| Rendering | Private bytes idle | After 1 flyout | After 5 | Private WS after 5 |
| --- | --- | --- | --- | --- |
| Hardware | 54.8 MB | 71.3 MB | 73.0 MB | 35.5 MB |
| Software | 40.9 MB | 54.0 MB | 55.9 MB | 31.8 MB |

The long-running hardware build had reached 128.9 MB private bytes (215.7 MB working set) after
8 hours, and 153 MB after days. With the display off the hardware path never presents (WPF holds
frames while the output is occluded), so the hardware rows understate a normal day; re-measure with
the display on. WPF still loads `d3d9.dll` and the NVIDIA user-mode driver images in software mode
(it probes the adapter), but the driver's runtime allocations and `nvspcap64.dll`/`nvppex.dll` are
gone.

Appearance, checked with screenshots of the real desktop over a striped test window:
the flyout and tray menu show live acrylic (stripes blurred and dark-tinted through the panel),
rounded corners, crisp text; Settings shows Mica. A side finding: with the display off, the
hardware build showed the flyout as an empty acrylic rectangle (no content at all) because WPF
does not render while occluded; the software build draws normally. That is what a Remote Desktop
viewer would have seen with the monitor off.

Screenshot tooling for later sessions: `scratchpad` scripts posted the app's registered
`BRAVIA_THEATRE_PC_SHOW_FLYOUT` message, posted `WM_TRAYICON` (`0x0464`, lParam `WM_CONTEXTMENU`) to
the hidden `BraviaTheatre_TrayMsgWindow` for the tray menu, invoked buttons through UI Automation,
and captured with `Graphics.CopyFromScreen`.

### Batch 2 (done; needs the reporter's testing)

- P1-2: `app.manifest` declares PerMonitorV2 (with `true/PM` fallback), Windows 10/11 `supportedOS`,
  and Common-Controls v6 (themed message boxes; WPF's `MessageBox` is Win32's). The SDK default
  manifest had only `asInvoker`. The flyout and tray menu already placed themselves in physical
  pixels per monitor (`GetDpiForWindow`, `GetMonitorInfo`), and `ResolvePlacement` positions twice so
  a DPI change on the move is measured. Only one 100% monitor was available, so mixed-DPI and RDP
  placement are untested.
- P2-2: `NativeTrayIcon.ShowNotification` (`NIF_INFO`, `NIIF_USER | NIIF_LARGE_ICON |
  NIIF_RESPECT_QUIET_TIME`); Windows shows it as a toast. `TrayAttentionNotifier` turns engine states
  into one notification per transition into sign-in-needed or choose-soundbar (the engine republishes
  the same state on every retry, so a level trigger would repeat). Skipped while the sign-in or
  soundbar dialog is open. Selecting it (`NIN_BALLOONUSERCLICK`) opens the flyout, whose card has the
  action. Six tests. Not shown on the real desktop: that needs a revoked token or a reassociation.
- P1-5: the daily renewal no longer drops the connection. When the keys near expiry the keepalive
  calls `RefreshAsync`, then `IBraviaClient.ReauthenticateAsync(renewed)`: the client swaps
  credentials under its session lock, repeats ConfirmSignin/ConfirmKeys/GetSessionRandom on the open
  channel, and restores the old credentials if that fails. The notify stream is closed and reopened
  around it as in the hourly session renewal. Outcomes: sign-in or soundbar choice needed, or the
  handshake fails, so reconnect (the old path, which reports or retries); transient/unavailable
  renewal, so keep the still-valid keys and stop retrying on this connection (what the old path ended
  up doing after a reconnect). Four tests replace `KeepaliveBoundary_ReconnectsAndRenewsAuthoritativeSnapshot`
  (in place: one client, same generation, no disconnected state, stream reopened; rejection, so a
  second client with the renewed keys and stale-generation deltas ignored; sign-in needed; transient
  failure with three later polls and one refresh). Each of four mutations (always reconnect,
  transient reconnects, no stream reopen, ignore handshake failure) fails a test.
  **Device verification due at about 00:33 on 2026-10-15** (the keys expire 2026-10-14T21:38:09Z).
  At `Critical` the log shows `[Credential renewal] Trigger=proactive ... renewing on the open
  connection`, the renewal phases, then either `[Credential renewal] Handshake completed with the
  renewed credentials on the open connection.` (success) or `... failed on the open connection
  (...); reconnecting with them.` (fallback; still recovers).
- Keepalive cancellation reported as `RpcException(Cancelled)` during shutdown is no longer logged as
  a failure (the P2-1 treatment, for the other loop).
- `DescribeFailure` adds the transport cause chain by type, e.g. `RpcException (StatusCode=Unknown,
  Cause=HttpRequestException(ResponseEnded) <- ...)`, never messages (they carry addresses). Prompted
  by the log: at 02:20:20 a keepalive failed with only `StatusCode=Unknown` and the app reconnected;
  the following `Notify stream ended: RpcException (StatusCode=Cancelled)` line was the noise P2-1
  removes. Cause unknown; the next one will say more.

### Deployed 2026-10-14 10:26

Built from the working tree (batch 1, batch 2, P4-4, P4-5; reports 2.2.8). Standalone publish,
SHA-256 `D911185F9F85CC5AAAF29F8FF6A810158454CB1733E978416C20FA15FB33432E`, copied over
`Documents\bin\BraviaTheatrePC.exe` and started with `explorer.exe`. The build it replaced (00:31,
SHA-256 `17714FE8...8D9C`) is kept as `Documents\bin\BraviaTheatrePC.exe.2.2.8-pre.bak`; the original
`...2.2.7.bak` is untouched. Checked after start: running from `Documents\bin`, connected to
the soundbar on port 55051, all six native libraries loaded from the one remaining extraction folder,
40 MB private bytes. Rollback: stop it, copy either `.bak` over the exe, start it again.

The display reported 1280x720 while the monitor was off (the reporter suspected resolution changes).
The session was unlocked (console, active), so screenshots worked.

### Batch 3 (done)

- P3-1: `EngineStateRelay` (UI `Services/`) now owns the hand-off of engine states to the UI thread
  that lived in `App`: only the latest state waits, at most one dispatch is queued, a replaced
  engine's states are dropped, and a refused post does not block later states. `App` supplies the
  dispatcher. Five tests, one a four-thread stress test. Breaking the refused-post reset or the
  generation filter on publish fails a test; clearing the waiting state on a new generation is a
  second guard behind the dispatch-time check, so removing just one of those is not observable.
  `WpfApplicationFixture` (xUnit assembly fixture: one plain `Application` with
  `AppResources.xaml` on an STA thread) replaces the single STA test in `ReleasePolishTests`; its
  checks are now eight tests in `FlyoutWindowTests`. Found while building it: a pumped dispatcher
  raises Startup without `Application.Run`, so a fixture made from the real `App` ran
  `App.OnStartup` inside the test process. Here that hit the single-instance check and made the
  running app show its flyout (twice, closed again); on CI it would read settings and open sign-in.
  The App's three styles moved to `AppResources.xaml` (merged by `App.xaml`) so the fixture can load
  them without `App`; flyout and Settings checked on screen afterwards. Not extracted: engine
  replacement and device recovery. They are dialog-driven, and the fixture now makes them testable.
- P3-2: `BraviaClient` has an internal constructor taking `GrpcChannelOptions`.
  `BraviaClientProtocolTests` run the real client against a fake `HttpMessageHandler` that answers
  with gRPC framing and `grpc-status` trailers: the handshake proofs; the session random used and the
  rolling one adopted; an unsupported path skipped and reported once at Verbose; reauthentication
  switching every later call to the renewed keys; a rejected reauthentication keeping the working
  keys; an unconfirmed sign-in tolerated. Removing the restore, the rolling-random adoption, or the
  credential swap fails a test.
- P3-3: `ParserFuzzTests`: notification, delta, states, session-token, field and mDNS parsers, four
  seeds, 3,000 inputs each (random bytes, mutated valid messages, random protobuf trees). No parser
  failed. Removing the length bound in `TryDecodeField` fails 20 of the 24 cases.
- P3-5: `DiagnosticLevel` (Core) on every log call; `App.Log(string)` and its keyword classifier are
  gone. Levels were kept as the classifier chose them except where it was wrong: sign-in and
  soundbar-choice decisions and handshake rejections are Critical (were Verbose, so the default log
  never said why sign-in was asked for); cleanup, dispose and cancellation warnings are Info (were
  Critical only because a type name contains "Exception"); credential renewals and session events
  are Info. Credential-renewal diagnostics stay Critical through `App.LogCredentialDiagnostic`. A
  test pins the sign-in requirement at Critical.
- P3-6: `NativeMethods` (`LibraryImport`) holds the Win32 calls used in more than one place (cursor,
  monitor, window rectangle and position, DPI, message time, registered messages); the duplicates in
  `FlyoutWindow`, `TrayMenuWindow`, `WindowBackdropService`, `NativeTrayIcon` and `App` are gone.
  `[assembly: DefaultDllImportSearchPaths(System32)]` covers every import (CA5392). Single-use
  imports, and those with string structs such as `NOTIFYICONDATA`, stay `DllImport` beside their
  caller. Checked on the desktop: flyout and tray-menu bounds identical before and after
  (846,253-1230,660 and 898,444-1178,664), and a second launch still opens the running copy's flyout.
- P3-7: one `StateFields` table in `BraviaEngine` maps paths to fields for snapshots and
  notifications; codec and channel keep their clearing rule with shared path lists. Behavior change:
  snapshots now accept `playback_control.power`, which only notifications knew. Tests: every queried
  path is mapped, 17 values read the same through a snapshot and a notification, unusable values
  leave a field alone, and the alternative power path works in both.

### Final deployment, 2026-10-14 10:52

Everything above, built from the working tree: 508 tests pass, `dotnet format` clean, publish folder
holds only the exe. SHA-256 `16A959BF7A6E473742196173CC3FB64662E607803A0EDB567FC0192ED9F0A215` over
`Documents\bin\BraviaTheatrePC.exe` (the 10:26 build it replaced was not kept; it is reproducible).
Checked: running from `Documents\bin`, connected to the soundbar on port 55051, all six native libraries
loaded, one extraction folder in `%TEMP%\.net`, 40 MB private bytes at start. Rollback as above
(`.2.2.8-pre.bak` is the 00:31 build, `.2.2.7.bak` the original).

### Open items for the reporter

1. Done: the in-place credential renewal (P1-5) works on the device. The logs kept on 2026-11-06
   (from 2026-10-25) show `[Credential renewal] Handshake completed with the renewed credentials on
   the open connection.` for every daily renewal from 2026-10-27 to 2026-11-06, and no fallback line.
2. With the display on, compare private bytes against the hardware-rendering figures (P4-4).
3. P1-2 needs a second monitor with another scale, or a Remote Desktop session, to check placement.
4. P2-2's notification appears only when sign-in or a soundbar choice is really needed.
5. P2-9 evidence: a Verbose log over one handshake shows whether ConfirmSignin reports success.
6. Done: `Documents\bin` runs the v2.3.4 framework-dependent release asset (section 11).

## 8. Framework-dependent download never started (fixed in v2.3.2)

### Symptom

The reporter downloaded v2.3.0's `BraviaTheatrePC-FrameworkDependent.exe`, renamed it to
`BraviaTheatrePC.exe` in `Documents\bin` (replacing the standalone build), and double-clicking it did
nothing. They had seen the same with earlier releases and suspected their .NET install. (The PC had
also rebooted at 11:31, and the app is not set to start with Windows, so nothing was running.)

### Evidence

- Application log: `APPCRASH` at 14:37 and 16:00, faulting module `coreclr.dll` 10.0.12, exception
  `0xc0000602` (fail-fast). WER archives hold the same crash for the framework-dependent exe on
  2026-09-21. No `.NET Runtime` event and nothing on stderr; the crash report's loaded modules stop
  at `coreclr`, `System.Private.CoreLib`, `clrjit` and `icu.dll`, so it died before `Main`.
- The download is intact (SHA-256 matches the release's `.sha256`), and a local build crashes too.
- .NET is fine: `Microsoft.WindowsDesktop.App` 10.0.10 and 10.0.12 are installed, a host trace
  (`COREHOST_TRACE`) resolves both frameworks, and the test host runs WPF on the same runtime.
- Not a version gap: SDK 10.0.302 builds against 10.0.10, the app rolls forward to 10.0.12, and
  forcing 10.0.10 (a private `DOTNET_ROOT` of junctions, confirmed by trace) crashes the same way.
- The shipped exe starts with `DOTNET_ReadyToRun=0`, so the precompiled code is what kills it.
- **Root cause, found later:** the v2.3.0 asset contains 11 references to `BraviaTheatrePC.r2r.dll`;
  every build that starts contains none. For a self-contained single file the SDK compiles
  ReadyToRun as one composite image (`PublishReadyToRunComposite` defaults on for single file with
  ReadyToRun, off unless self-contained) and rewrites each assembly into a stub pointing at it. Both
  variants write that to the same `obj\Release\net10.0-windows\win-x64\R2R` (`_ReadyToRunOutputPath`
  is set inside an SDK target). The release publishes self-contained first; the framework-dependent
  publish's ReadyToRun compile is incremental, found up-to-date outputs, and bundled the stubs
  without the composite image, and the runtime fails fast at the first one.

A dead end worth knowing: the first bisect (single file + ReadyToRun crashes, folder + ReadyToRun
starts, excluding only the main assembly starts) depended on which variant had last written that
shared folder. It led to the wrong conclusion that a ReadyToRun main assembly cannot run in a
framework-dependent bundle, which went into v2.3.1. `DOTNET_ReadyToRunExcludeList` had no effect.

### Fix

- v2.3.1 made `PublishReadyToRun` conditional on `SelfContained` being true. Its release run failed
  at the self-contained publish with `NETSDK1094`: the release restores once without naming a
  variant, so the restore no longer fetched the crossgen pack, and the publish skips restore. CI
  passed because its publishes restored on their own. The v2.3.1 tag exists; nothing was released.
  Not reproducible here because this PC's NuGet cache already held the pack.
- v2.3.2: `PublishReadyToRun` is true by default, and a publish with `SelfContained` explicitly
  false turns it off, so framework-dependent publishes never touch the shared folder. A restore that
  names neither variant still lists `Microsoft.NETCore.App.Crossgen2.win-x64` (checked with a forced
  restore). `PublishFootprintTests` pins both properties.
- CI now restores with `-r win-x64` and publishes with `--no-restore`, exactly as `release.yml` does
  (pinned by `CiRestoresAndPublishesTheWayTheReleaseDoes`), and both workflows launch both published
  executables and fail if either exits within 20 seconds; without credentials the app opens sign-in
  and waits. The first CI run with that step (on v2.3.1's commit) passed on GitHub.
- Checked locally with the release's sequence (forced restore, self-contained publish, then
  framework-dependent publish, same folder): the self-contained bundle is composite, the
  framework-dependent one has no references to the composite image, and both start. With the app
  already running they reach its single-instance check and hand over, exit code 0.
- Deployed at 16:14: a framework-dependent build without ReadyToRun (SHA-256 `F04E10A9...F95FF400`)
  over the broken download in `Documents\bin`, started in the reporter's Remote Desktop session. It
  runs on the installed 10.0.12. It had not connected by 16:40: the soundbar answered ping but
  refused TCP 55051 (its control service was not listening; it accepted connections in standby that
  morning). The app keeps retrying.

## 9. Soundbar control service down (open, not an app fault)

From 2026-10-14 16:15 the app could not reach the soundbar, and it still could not on 2026-10-15
at 14:00. The reporter suspected a forced re-sign-in; there was none (credentials untouched since
the 00:38 renewal, no sign-in state logged, no notification).

- The soundbar stays on the LAN at the same address and MAC and advertises `_airplay._tcp`,
  `_raop._tcp` and `_spotify-connect._tcp` (as "BRAVIA Theatre Bar 9", host `sonyaudio.local`), but
  not `_sonysmarthome._tcp`, and TCP 55051 refuses connections. Chromecast (`_googlecast._tcp`) is
  absent too, so the soundbar's main Sony system services are not running while its streaming
  module is.
- A full power cycle (unplugged) changed nothing, and BRAVIA Connect on the reporter's iPhone
  cannot connect either. Sony's cloud (`v1.api.auth.seeds.services`, `v1.api.iot.seeds.services`)
  answers from the reporter's network.
- Not caused by the app: the service was fine at 10:52 with the app connected; between the PC's
  restart at 11:31 and 16:08 nothing on the PC talked to it, and it was already refusing at 16:15.
- The app behaves correctly: v2.3.2 stays "Disconnected" and keeps retrying, and reconnects by
  itself once the service is back.
- Suggested to the reporter: look for a pending or failed firmware update or a re-setup prompt in
  BRAVIA Connect or the soundbar's menu, check Network/Bluetooth standby, and as a last resort reset
  network settings or factory-reset and set the soundbar up again (the app then offers Choose
  soundbar or sign-in as needed).
- Idea, not done: tell this state apart in the UI ("soundbar found, control service off") instead of
  a plain "Disconnected", using the AirPlay/Spotify announcement or a refused 55051 on a known host.
- Diagnostics used: a small mDNS PTR prober (`_services._dns-sd._udp.local` lists every service
  type per responder) and a TCP connect to 55051 that distinguishes refused from unanswered.
- Resolved on the soundbar's side; what changed is not known. On 2026-11-06 the oldest log kept
  (2026-10-25) already shows the app connected, and it has stayed connected through daily renewals.

## 10. Flyout three times too wide after a scale change (fixed in v2.3.3)

On 2026-10-16 the reporter found the flyout spanning most of the screen. Measured: 3,456 px wide
on a 4K display at 300% (AppliedDPI 288) instead of 1,152 px (384 DIP x 3); the height was right.
After restarting the app at 300% it was 1,152 px. The display switches between a 1280x720 fallback
at 100% (TV off) and 4K at 300% (TV on), and since v2.3.0 (P1-2, PerMonitorV2) WPF rescales the
windows itself. The flyout had `Width="384"` on the window with `SizeToContent="Height"`: the height
was re-measured from content at the new scale, but the fixed window width kept a rescaled value.
The reporter remembered me "fiddling with resolution"; I only read it (screenshots), and the scale
change came from the display.

- Reproduced by sending the hidden flyout `WM_DPICHANGED` for 96 then 288 DPI with matching
  suggested rectangles: v2.3.2 came back at the wrong width (384 px).
- Re-applying `Width` on DPI change and before opening fixed the flyout but not reliably (setting an
  unchanged property does not resize the window). The fix: both windows use
  `SizeToContent="WidthAndHeight"` with the width (384, 280) on their `RootBorder`, so the width
  follows the content exactly as the height already did. Same simulation afterwards: flyout
  1,152 x 1,222 px and tray menu 840 x 660 px before and after.
- Found on the way: the tray menu accepted `WM_CLOSE` (Alt+F4 while focused, or my test helper)
  and was destroyed, but `App` reuses the one instance, so every later right-click threw
  `Show after Close` into the error dialog (four such entries on 2026-10-16 03:47-03:49 came from my
  helper, and the 1,298 x 546 "menu" I first measured was that dialog). `TrayMenuWindow.OnClosing`
  now cancels and dismisses unless shutting down, like the flyout.
- `TrayWindowSizingTests`: both windows size to content with the width on `RootBorder`; the menu
  survives a close request and opens again (fails without the `OnClosing` change). 513 tests pass.
- Deployed: a framework-dependent build of this working tree over the v2.3.2 download in
  `Documents\bin` (reports 2.3.2). Released as v2.3.3 at the reporter's request.
## 11. Flyout fully transparent, without its edge (fixed in v2.3.4)

### Symptom

On 2026-11-06 at 01:53 the reporter sent a screenshot of the flyout with no backdrop at all: the
wallpaper behind it sharp and untinted, no edge, only the controls floating on the desktop. The
running copy was the v2.3.3 working-tree build from section 10 (reports 2.3.2), up since
2026-11-03 14:15, at 4K and 300%.

### Evidence

- Reproduced on the running copy (show-flyout message, then a screen capture): browser text behind
  the flyout showed through sharp. DWM reported system backdrop `None`, which is what the acrylic
  path sets; window size, DPI and corners were right.
- Not the Windows build and not the API: a harness on the same build (26300.9711) that compiles
  `WindowBackdropService.cs` and `NativeMethods.cs`, with software rendering, PerMonitorV2 and a
  flyout-like window over a striped window, drew live acrylic.
- Re-applying did not help. A posted `WM_DWMCOLORIZATIONCOLORCHANGED` made the visible flyout run
  `ApplyAppearance`, and setting the identical accent from another process: both still transparent.
  Setting `ACCENT_DISABLED`, waiting 300 ms, then the acrylic accent brought the material back at
  once (blur, tint, edge, rounded corners). Windows ignores an accent equal to the one the window
  has, so the refresh the flyout runs on every open could never repair it.
- The tray menu, which uses the same path, was intact at the time.
- `GetWindowCompositionAttribute(WCA_ACCENT_POLICY)` fails both in-process and across processes, so
  the accent cannot be read back from Windows.
- Trigger not reproduced. Since the app started: DWM had not restarted (it started at logon,
  14 s before the app), no Remote Desktop session, and four sleep/resume cycles, each followed by a
  display mode re-enumeration (System log, Display event 4107, `SDC_FORCE_MODE_ENUMERATION`). One of
  those most likely dropped the hidden flyout's material. These kept the material in the harness:
  hide and show, `WM_DPICHANGED` for 96 then 288 DPI while hidden, switching
  `DWMWA_SYSTEMBACKDROP_TYPE` to transient and back, toggling the accent while hidden. Not tried: a
  real sleep or display reconfiguration, which would disturb the reporter's display.

### Fix

`WindowBackdropService`, acrylic path (the flyout and the tray menu): the accent is on only while
the window is shown. `WM_WINDOWPOSCHANGING` with `SWP_SHOWWINDOW` turns it on before the window
appears, so no frame is drawn without a backdrop; `WM_WINDOWPOSCHANGED` with `SWP_HIDEWINDOW` turns
it off once the window is gone; `ApplyAppearance` applies the state that matches `IsVisible`. Every
show is therefore a real off-to-on change, which is what repaired the live window, and a hidden
window holds no material for DWM to drop. Rejected: an off-and-on toggle back to back while
visible, like the system-backdrop path's reset. It cannot be checked without a broken window,
because on a healthy one it shows no difference.

### Verification

- `AcrylicBackdropTests`: a transient window's accent is on when shown, off when hidden, stays off
  through a refresh while hidden, and is on again at the next show (the service records the state it
  applied, since Windows will not report it); plus the window-position message decision. Four
  mutations fail the test: the old behavior, the hook removed, the accent always on, and the hook
  never switching on.
- Harness with the fixed file: the first show and three hide/show cycles all draw live acrylic,
  pixel for pixel like the old code (mean luminance 40.5, range 38 to 43 over the striped area).
- `dotnet format` clean, Release build with `-warnaserror` has no warnings, 521 of 521 tests pass.
- Real app, after deploying (below): the flyout's first open, and a second open after it had hidden
  behind the tray menu (the path the fix changes), both drew tinted, blurred acrylic with its edge
  and rounded corners; the tray menu too. A reopen right after a hide is ignored by design
  (`FlyoutPresentation`'s correlated tray toggle), so wait a moment between the two when testing.
- Not verified: the actual trigger. The next sleep and resume will show whether the flyout keeps its
  backdrop.

### Deployed 2026-11-06 02:12

Framework-dependent publish of the working tree before it was committed as `01f7463` (same code;
reports `2.3.3+efab28f`, no references to the
composite ReadyToRun image), SHA-256 `4CFEB17F1C26067BD3CF17C79414028A158530D5F602358242AAD9238AB86687`,
over `Documents\bin\BraviaTheatrePC.exe`, started with `explorer.exe`. The build it replaced (the
section 10 build, reports 2.3.2, SHA-256 `A6A38271...C97E3E6A`) is kept as
`BraviaTheatrePC.exe.2.3.3.bak`. Checked: running from `Documents\bin`, connected to the soundbar on
port 55051, 43 MB private bytes, nothing logged since the start.

A trap on the way: the copy failed because the stopped process had not released the file yet, and
the next line started the old exe again. Retry the copy until it succeeds and compare the hash before
starting.

Side observation, not investigated: the replaced copy had 117 MB private bytes after 2.5 days,
against about 40 MB at start (section 7).

### Released as v2.3.4

At the reporter's request: `Directory.Build.props` moved to 2.3.4 (`37f258e`), annotated tag
`v2.3.4`, `main` pushed before the tag. The Release run's first attempt built, tested, smoke-tested
both executables and attested them, then failed at "Create GitHub release": GitHub's API answered
500, then 502 twice, and no release or draft was created. Re-running the failed job published the
release (all five assets, marked Latest) at 2026-11-05 23:26 UTC. CI on `main` passed for
`37f258e`. Both attempts produced byte-identical executables, so the asset has two matching
attestations.

### Release asset installed 2026-11-06 02:29

`BraviaTheatrePC-FrameworkDependent.exe` from the v2.3.4 release (reports `2.3.4+37f258e`), SHA-256
`1759D19D17273AB2BC94F15919243A46600C161CE2A298D9F98B741E638D1DDD`, matching the published `.sha256`;
`gh attestation verify` confirms it was built by `release.yml` at `refs/tags/v2.3.4`. Copied over
`Documents\bin\BraviaTheatrePC.exe` and started with `explorer.exe`; the 02:12 working-tree build
it replaced (SHA-256 `4CFEB17F...8AB86687`) is kept as `BraviaTheatrePC.exe.2.3.4-pre.bak`.
Checked: running from `Documents\bin`, connected to the soundbar on port 55051, 43 MB private
bytes, nothing logged since the start. The flyout drew tinted, blurred acrylic with its edge on its
first open and on a reopen after hiding behind the tray menu.

## 12. Second full audit (2026-11-14, on v2.3.4, `7dde80f`)

### Scope and limits

Read in full: every file under `src/` (Core, UI, XAML). Surveyed, not read line by line: the tests.
Also checked: both workflows, the Dependabot and gitleaks configuration, the policy documents, the
packages' current versions on nuget.org, .NET's release metadata (dotnet/core,
`release-notes/10.0/releases.json` and the per-release notes), and the repository's pull requests,
branches, issues and workflow runs through the GitHub API.

**Nothing was built or run.** The audit ran in a Linux container with no .NET SDK, and its network
policy blocks the SDK download host. So there is no build, test run, analyzer sweep or coverage
figure behind this section (section 4 had all four), and UI behaviour is inferred from the code.
Each row says how it was checked. IDs continue section 4's numbering.

No new defect of section 4's P1 kind was found. The item to take first is P4-7, then P4-8 (it only
needs merging), then P2-12 to P2-14; most other rows are under an hour each.

### P2: reliability and user experience

| ID | Finding | Evidence | Proposed fix | Effort |
| --- | --- | --- | --- | --- |
| P2-12 | The subnet probe runs on whatever network the PC is on. In every discovery round that mDNS does not answer, it opens TCP connections to port 55051 on up to 512 addresses per interface, 24 at a time, and a round repeats every 11 to 66 s for as long as no soundbar is found. On a laptop at an office, a hotel or a café, or over a VPN adapter that reports as Ethernet with a gateway, that is a recurring port sweep of someone else's network. In an outage like section 9's (about ten days) it runs the whole time, unless a static host is set. | `MdnsDiscovery.GetActiveIPv4Interfaces` (eligible: up, not loopback or tunnel, private or 100.64/10 address, IPv4 gateway), `DelayedSubnetProbeAsync`, and the backoff in `BraviaEngine.WorkerLoopCoreAsync` (5 s doubling to 60 s, plus the 6 s round). Read, not run. | Probe only a network the soundbar has been seen on: remember the subnet or gateway of the last successful handshake, and elsewhere use mDNS and the last known address only. Lengthen the pause between sweeps after repeated misses. | M |
| P2-13 | Where unused addresses do not answer, a round reaches only about the 120 addresses nearest the PC's own, and every round starts from the same place. A soundbar further away in the range is never found by the probe, however long the app retries. | A probe times out after 1.2 s, 24 run at once, and the round ends 5.1 s after probing starts. A simulation of that schedule (not the real code): from .10 in a /24 it covers .1 to .121; from .128, .68 to .188. It matters only when mDNS fails (multicast filtered by an access point, for instance), which is the case the probe exists for. | Continue each round where the last one stopped, or give the sweep its own time budget. Add a test with a fake probe that times out. | S-M |
| P2-14 | One rejected or failed command ends the connection: Disconnected state, a 5 s backoff, a new handshake. The soundbar rejects a path the model lacks with `InvalidArgument`, so moving the rear-level slider without rear speakers, or choosing an input the model does not have, drops the connection each time. `ParseExecResponse` also treats a success reply with any extra field as a rejection. | `BraviaEngine.CommandDrainCoreAsync` returns on a false result or an exception. `RejectedCommandTearsDownConnectionAndClearsOptimisticState` pins that as intended; `WireCodecTests` pins `08 01 10 01` as rejected. | Keep the connection: read the snapshot again to replace the optimistic state, and reconnect only if that fails. Accept a reply whose field 1 is true whatever follows it. | S-M |
| P2-15 | A `settings.json` that fails to parse is replaced with defaults during the same start. The warning is shown, defaults are used, and `ShowTrayIconGuidanceOnce` saves them at once, because the defaults have `TrayIconGuidanceShown` false. Shortcuts, static host and log level are lost and no copy is kept. | `AppSettings.Load`, `App.OnStartup`, `App.ShowTrayIconGuidanceOnce`. Read, not run. | Rename the unreadable file (for example `settings.json.bad`) before the first save, and name it in the warning. | S |
| P2-16 | The sign-in dialog cannot try again in automatic mode. After a failed code exchange (network or Sony error) or a cancelled device choice, the authorization code is spent and nothing reloads the sign-in page, so the dialog has to be closed and reopened. On first run, closing it exits the app. | `AuthDialog.ProcessAuthCallbackAsync` only resets its flags; `AuthWebView.Source` is set once, in `InitializeAutoLoginAsync`. What the page shows after the cancelled redirect was not observed. | On failure, start a new login (`StartOAuthLogin`) and navigate the view to it. | S |
| P2-17 | If Windows refuses the tray icon when the app starts, it is never added: only an Explorer restart (`TaskbarCreated`) triggers another attempt. `Shell_NotifyIcon(NIM_ADD)` can time out while Explorer is busy at sign-in, which is when an autostarted app calls it. The app then runs with no icon; starting it again shows the flyout but still no icon. | `NativeTrayIcon.Show`, `Add`, `UpdateIcon`. Not reproduced. | Retry the add on a timer, as `BeginExplorerRecovery` already does after an Explorer restart. | S |
| P2-18 | Saving Settings with both a new host or port and a shortcut that Windows refuses reports nothing and leaves no shortcut registered. That path replaces the engine, which registers hotkeys with `showUserError: false` on a new service that has no previous bindings to restore. | `App.OpenSettingsWindow` (the `connectionChanged` branch), `App.ReplaceEngine`. Read, not run. | Report the failure on this path too. | S |
| P2-19 | The sign-in dialog's button reads "Switch to manual mode (F12)", but nothing handles F12. | No `KeyBinding`, `InputBindings` or `Key.F12` anywhere in `src/`. | Add the key handler or drop the hint, and use one spelling of the caption (XAML and code differ in capitals). | S |
| P2-20 | While Sony's cloud keeps failing a renewal for expired credentials, the app asks again on every reconnect attempt, every 11 to 66 s, with no limit of its own. A token exchange that succeeds while the session-key call fails also rotates and rewrites the refresh token each time. | The preflight renewal in `WorkerLoopCoreAsync`; `SonyCredentialLifecycle.RefreshAsync` reuses an earlier result only for `AuthenticationRequired`. Read, not run. | Give failed renewals their own, longer backoff, independent of the connection's. | S |
| P2-21 | Moving the executable leaves the old Run entry behind. Settings then shows "Start with Windows" unchecked, while the old copy, if it still exists, keeps starting at sign-in. | `AutoStartService.IsAutoStartEnabled` compares the registered path with the running one. | Show the mismatch, or repoint the entry at startup when it names a file that is gone. | S |

### P3: maintainability and tests

| ID | Finding | Proposed fix | Effort |
| --- | --- | --- | --- |
| P3-9 | An `ObjectDisposedException` or `OperationCanceledException` that reaches the dispatcher is dropped without a log line (`App.OnStartup`), so a real use-after-dispose on the UI thread leaves no trace. | Log it at Info before marking it handled. | S |
| P3-10 | Snapshots and notifications decode an entry's value with two separate functions that disagree (`StatesCodec.ParseStateEntry`, `NotifyParser.ExtractValue`): the field precedence differs, and a string in field 2 is read correctly from a snapshot but from a notification comes out as the raw bytes, tag and length included, or as a hex string. P3-7 unified the path-to-field map above them, not these. No capture shows the device sending a string in field 2. | One shared value decoder; extend P3-7's parity test to it. | S-M |
| P3-11 | Credential expiry is checked against the wall clock (`BraviaEngine.IsNearingExpiry` uses `DateTimeOffset.UtcNow`) while the rest of the engine takes a `TimeProvider`, so expiry tests depend on real time. | Use `_timeProvider.GetUtcNow()`. | S |

### P4: release, security, and project

| ID | Finding | Evidence | Proposed fix | Effort |
| --- | --- | --- | --- | --- |
| P4-7 | **The self-contained download ships a .NET runtime that is five security releases old.** `global.json` and both workflows pin SDK 10.0.302, which builds a self-contained app with runtime 10.0.10 (2026-07-14). v2.3.4 was released on 2026-11-05, after 10.0.11, 10.0.12, 10.0.13 and 10.0.14, all security releases; 10.0.15 followed on 2026-11-10. The 10.0.3xx band ended with 10.0.303 in August, so `latestPatch` cannot reach a current runtime; the current SDK is 10.0.404. The fixes in between include several rated remote code execution, one of them a memory corruption in `SocketAsyncEventArgs` (CVE-2026-70197), in the socket layer the app uses for discovery and the control connection. Which of them can be reached in this app was not assessed. The framework-dependent download is not affected: it runs on the installed runtime. Nothing flags the gap: CI's NuGet audit passes (run of 2026-11-13) because it does not cover the bundled runtime, and Dependabot does not watch the SDK. | dotnet/core `release-notes/10.0/releases.json` and release notes (SDK-to-runtime mapping, dates, CVE lists); publish dates of `Microsoft.NETCore.App.Runtime.win-x64` on nuget.org; section 8 ("SDK 10.0.302 builds against 10.0.10"). The released exe was not opened to read its runtime version. | Move `global.json` to 10.0.404. Have both workflows read it (`global-json-file: global.json`) instead of repeating the version. Add the `dotnet-sdk` ecosystem to `dependabot.yml`. Update CLAUDE.md, README and CONTRIBUTING, then release. CI's publish and startup checks cover section 8's ReadyToRun behaviour on the new SDK. | S |
| P4-8 | Three Dependabot pull requests are open with green CI: #20 (Grpc.Net.Client and Grpc.Tools 2.85.0, WebView2 1.0.4314.35, Microsoft.NET.Test.Sdk 18.12.0, xunit.v3.mtp-off 4.0.3), #19 (softprops/action-gh-release 3.0.4) and #18 (actions/setup-dotnet 6.1.0, open since 2026-11-06). No NuGet update has been merged since #14 on 2026-10-14; #15, #16 and #17 were each superseded by the next week's. | GitHub API, 2026-11-14. #20's run included the pinning tests against the new WebView2. | Merge them. | S |
| P4-9 | `SECURITY.md` names 2.2.x as the supported line and "2.1.x and older" as unsupported. The current release is 2.3.4. | `SECURITY.md`. | Say "the latest release", or update the table at each minor version. | S |
| P4-10 | The app never checks that it is talking to the real soundbar. Replies carry a 32-byte auth token (`GetSessionRandomResponse.auth_token`, and the token in state replies) that the client parses and discards, so whatever answers the handshake is trusted for state. That host also receives the device-id hash, the key id and the key-confirmation HMAC, which are the same for the life of the credentials (no nonce), so they could be replayed to the real soundbar's handshake; commands still need the key. This is the identity check P2-11 looked for in mDNS and did not find. | `BraviaClient.GetSingleStateAsync` (`var (newRandom, _, newSessionId)`), `ApplySessionRandomResponse`, `HandshakeAsync`. Whether the token is an HMAC under `hmac_key`, and over which bytes, is not known. | Work out the token's input from a one-off capture on the reporter's device, with the app stopped. If it verifies under `hmac_key`, reject replies that fail. | M |
| P4-11 | `feature/tv-follow` (one commit, 2026-10-20: turn the soundbar on when a Samsung TV turns on) is unmerged, and `main`'s handoff does not mention it. It branched from v2.3.3, CI passed on it, and its own HANDOFF section says it still needs a test on the device. That section is numbered 11, like the acrylic section added to `main` since, so this file will conflict on merge. Four merged branches are still on the remote. | GitHub API and `git diff main...origin/feature/tv-follow`, 2026-11-14. | Test and merge it (renumbering its section), or close it. Delete the merged branches. | S |
| P4-12 | A `v*` tag on any commit publishes a release. The workflow does not check that the commit is on `main` or that the tag matches `<Version>` in `Directory.Build.props`. The `release` environment's protection rules could not be read from here. | `release.yml`. | Fail early unless the tag's commit is an ancestor of `origin/main` and the tag equals `<Version>`. Give the `release` environment a required reviewer if it has none. | S |

### Section 4 items that are still open, re-checked 2026-11-14

- P4-2: `main` is still unprotected (the API reports `protected: false`) and there is no code-scanning
  workflow. Dependabot security updates could not be read from here.
- P4-1 (unsigned executables), P4-3 (third-party artwork under MIT), P4-6 (no update check, no way
  to remove local data): unchanged.
- P2-9 (does `ConfirmSignin` report success) and P2-11 (device identity): still waiting on device
  evidence; P4-10 above is a second route to P2-11.
- Section 7's open items 2 to 5 for the reporter: unchanged.

### Smaller observations, not numbered

- When a renewal on the open connection finds that sign-in is needed, the UI shows plain
  "Disconnected" for one 5 s backoff before the sign-in prompt and notification: the keepalive's
  `authRequired` is a local that the worker loop never sees (`RenewCredentialsInPlaceAsync`).
- The rear-level slider has no drag guard like the volume slider's `_isDraggingSlider`, so a snapshot
  that arrives mid-drag moves the thumb.
- A second launch asks the running copy to show its flyout but does not pass on foreground rights
  (`AllowSetForegroundWindow`), so the flyout may open unfocused and then not close by itself.
  Unverified; section 7 checked only that it opens.
- `SonyOAuth.IotUserAgent` carries a fixed BRAVIA Connect version (3.6.3) and install id, and the
  authorize URL a fixed `country=US`. If Sony starts rejecting old app versions, sign-in and renewal
  fail for every user at once.
- gitleaks is held at 8.29.0 because of a regression in 8.30.1; check whether a fixed release exists.
- The engine logs the soundbar's LAN address at Info ("Discovered soundbar at ..."), while failure
  lines leave addresses out on purpose. Fine for a local log; worth knowing before asking a user for
  an Info-level log.

### Fixes, 2026-11-14 (branch `claude/gifted-hopper-4e650w`, squash-merged into `main` 2026-11-17)

The commit ids below are on that branch. `main` has the branch's final tree as one commit, so neither
the TV follow merge nor its revert is in `main`'s history.

At the reporter's request every finding above was fixed on the branch, except P4-10 and two settings
only the owner can change. Commits: `b8acc7f` (SDK and dependencies), `7d32dd0` (discovery and
engine), `5c1e6f5` (UI), `575e080` (release guard, policy). `b3d3812` merged `feature/tv-follow`
without the owner asking for it; `c441bd7` reverts it (see P4-11).

How it was checked, overall: in the Linux container (section 5) `dotnet format` is clean, the
Release build with `-warnaserror` has no warnings, and the 367 Core tests pass, five runs in a row.
For every engine and discovery fix, reverting it in a scratch copy made its new test fail (15
mutations, all caught). CI on the branch (`workflow_dispatch`): runs 67 (`7d32dd0`) and 68
(`575e080`, which still had TV follow) passed, and run 71 on the final tree (`c441bd7`) passed: SDK
10.0.404 restore, format, build with 0 warnings, 573 of 573 tests on Windows, NuGet audit clean,
both publishes containing only the executable, both executables still running after 20 s, gitleaks
clean.
Not exercised on a real desktop or against the soundbar: everything below marked "compile only".

| ID | What changed | Verified |
| --- | --- | --- |
| P4-7 | `global.json` pins SDK 10.0.404 (runtime 10.0.15). Both workflows install the SDK from it (`global-json-file`) and Dependabot watches it (`dotnet-sdk`). CLAUDE.md, README, CONTRIBUTING updated. | CI installed 10.0.404 and runtime 10.0.15 from `global.json`; `WorkflowsInstallTheSdkThatGlobalJsonPinsAndDependabotWatchesIt`. The released exe gets the new runtime only with the next release. |
| P4-8 | The three Dependabot updates applied on the branch instead of merged on GitHub (the branch rule forbids writing to `main`). The PRs should close by themselves once `main` has the versions. | CI green with Grpc 2.85.0, WebView2 1.0.4314.35 (pinning tests included), Test.Sdk 18.12.0, xunit 4.0.3, setup-dotnet 6.1.0, action-gh-release 3.0.4 (not exercised: it runs only on release). |
| P2-12 | `SubnetProbePlan` (Core/Discovery): once the soundbar is found, the subnet probe sweeps only its network, kept in `settings.json` as `SoundbarNetwork` and updated when it is found elsewhere. With none known, any private network may be swept, as before. After a full pass without a soundbar sweeping pauses: 5 minutes, doubling to 30, measured on the monotonic clock. mDNS is unchanged. Moving the soundbar to a new network where mDNS fails now needs a static host (README). | `SubnetProbePlanTests`, `ConnectingToADiscoveredSoundbarRemembersItsNetworkForLaterSweeps`. The App's saving of the network: compile only. |
| P2-13 | Each sweep continues where the last stopped: `ProbeCandidatesAsync` reports the first probe that did not finish, and the plan rotates the list. | `EachSweepContinuesWhereTheLastOneStopped`, `ASweepThatRunsOutOfTimeReportsTheFirstProbeThatDidNotFinish`. |
| P2-14 | A rejected or failed command reads the state again (optimistic changes are replaced) and keeps the connection; only a failed or empty read reconnects. `InvalidArgument` is logged at Info as a rejection. `ParseExecResponse` accepts field 1 true with other fields. | `RejectedCommandKeepsTheConnectionAndRestoresTheDeviceState` (false result and `InvalidArgument`), `FailedCommandWhoseStateCannotBeReadAgainReconnects`, `TestExecResponseParsing`. Replaces `RejectedCommandTearsDownConnectionAndClearsOptimisticState`, which pinned the old behaviour. |
| P2-15 | An unreadable `settings.json` is moved to `settings.json.bad`, named in the warning, before defaults are used. | `AppSettingsTests` (CI). |
| P2-16 | After a failed or cancelled exchange, automatic sign-in starts a new login (new PKCE pair and state) in the same view. Manual mode is unchanged: opening the browser again yields a new code. | Compile only; not run against Sony's page. |
| P2-17 | If the tray icon cannot be added at start, it is retried every 2 s for five minutes; failures in a retry series are logged once. | Compile only. |
| P2-18 | Saving a new host or port reports a shortcut Windows refuses. | Compile only. |
| P2-19 | F12 toggles manual mode (window `PreviewKeyDown`); one caption style. Inside the web view F12 reaches WPF only if WebView2 forwards it as an accelerator key, which is expected but not checked. | Compile only. |
| P2-20 | A transient or failed renewal starts its own backoff: 1 minute, doubling to 15, on the monotonic clock. The preflight, reactive and keepalive renewals all wait for it. A new sign-in starts fresh; Sony's rotated-token checkpoint does not. | `FailedRenewalWaitsForAGrowingBackoffInsteadOfEveryReconnect` (with a token rotated on every attempt), `NewCredentialsAreNotHeldBackByTheOldOnesRenewalBackoff`. `FailedPreflightAndImmediateConnectionFailureUseGrowingBackoff` now expects 1 renewal, not 3; the checkpoint-recovery test advances a clock past the backoff. |
| P2-21 | A Run entry naming a vanished executable is repointed at this copy at start (not from a temp folder). Settings shows an entry that starts another existing copy, and saving writes the entry only when the box changed (it used to delete the other copy's entry); a failed settings save restores the exact previous command. | `TheRunEntryIsClassifiedAgainstTheRunningCopy` (CI). Registry writes: compile only. |
| P3-9 | Cancellations and disposals reaching the dispatcher are logged at Info. | Compile only. |
| P3-10 | `StateValueCodec` (Core/Wire) decodes values for both parsers with the snapshot's rules (field 4, then 2, 3, 5). Notifications no longer turn a string nested in field 2 into raw bytes or hex. | `SnapshotAndNotificationDecodeAnEntryValueTheSameWay` (11 cases). |
| P3-11 | Credential expiry uses the engine's `TimeProvider`. | `NearExpiryIsJudgedByTheEnginesClock`. |
| P4-9 | `SECURITY.md` supports the latest release instead of naming a version line. | Read. |
| P4-10 | **Open.** Needs a one-off capture on the reporter's device (app stopped) to learn what the reply token signs. Reading the reference implementation was not possible: adding `steamEngineer/pybravia-connect` to the session was declined. | |
| P4-11 | **Not merged, by the owner's decision (2026-11-14): no TV-specific features in this project.** The branch had been merged here (`b3d3812`) on the audit's "test and merge it, or close it" without the owner asking; the merge is reverted (`c441bd7`), and CLAUDE.md now records the scope. Closing `feature/tv-follow`, and deleting the four merged remote branches (`claude/practical-mayer-b95xzo`, `codex/recover-stale-sony-association`, `fix/ci-hardening`, `perf/lightweight-publish`), is left to the owner: it writes to other branches. | The revert leaves the code exactly as before the merge plus `575e080` (`git diff` against a tree rebuilt without the merge is empty). |
| P4-12 | `release.yml` checks out full history and fails before building unless the tag's commit is on `main` and the tag equals `<Version>` (a prerelease tag may preview it). **Still open:** a required reviewer on the `release` environment, a repository setting. | Tested with PowerShell 7.6 against a scratch remote (on main and matching passes; off main, or a mismatched version, fails); `ReleaseOnlyPublishesACommitOnMainAtItsDeclaredVersion`. Passed in the real v2.3.5 Release run (the accepting path only). |

Smaller observations: the sign-in prompt is now published with the disconnect
(`KeepaliveRenewalNeedingSignIn_AsksForItBeforeTheReconnectBackoff`); the rear-level slider ignores
snapshots during a drag (`RearSliderIgnoresSnapshotsDuringADragAndFollowsAfterIt`, CI); a second
launch calls `AllowSetForegroundWindow(ASFW_ANY)` before signalling the running copy (compile
only). Unchanged: the fixed BRAVIA Connect user agent, and the LAN address at Info. gitleaks: no
release after 8.30.1 was found (web search, 2026-11-14; the GitHub API for that repository is outside
this session), so the 8.29.0 pin stays. An advisory says versions before 8.30.1 have a
template-injection flaw; whether CI's use is affected was not checked.

Merged and released as v2.3.5 (2026-11-17), and installed on the reporter's PC at 08:13: the
framework-dependent asset, SHA-256 matching the published `.sha256`, `gh attestation verify` naming
`release.yml` at `refs/tags/v2.3.5`, copied over `Documents\bin\BraviaTheatrePC.exe` and started with
`explorer.exe`. The v2.3.4 exe it replaced is kept as `BraviaTheatrePC.exe.2.3.4.bak`. Checked 30 s
after the start: product version 2.3.5, connected on port 55051, 41 MB private bytes, nothing logged
since the start, and `settings.json` now holds `SoundbarNetwork` (P2-12 saving works; the Info line
was not seen because the log level is Critical). Not checked: the UI fixes marked compile only.
The framework-dependent build runs on the installed Desktop Runtime, so P4-7's runtime fixes need
that updated too: at the owner's request the Desktop Runtime went from 10.0.12 to 10.0.15 the same
morning (`winget upgrade Microsoft.DotNet.DesktopRuntime.10`, installer hash verified by winget),
and the app was restarted at 08:17. Checked: its `coreclr.dll` and `wpfgfx_cor3.dll` load from the
10.0.15 folders, it connected on port 55051, 41 MB private bytes, nothing logged since the start.
The SDK there was still 10.0.302 at deployment. See section 5 for the current build requirement.

### Looked at and found sound

The parsers stay bounded (protobuf fields and groups, mDNS names with a pointer-loop guard, TXT
records). The credential lifecycle is serialized, checkpoints a rotated refresh token before using
it, and keeps a sign-in-needed result until the credentials change. The DPAPI store replaces its file
durably. OAuth uses PKCE, compares the state in constant time, parses the callback strictly, and its
exceptions never carry response content. Logs record exception types, not messages, and the
credential records override `ToString`. Engine generations, publish ordering and the notify gate
hold together under the reconnect and renewal paths as read. Every native import resolves from
System32. The workflows use least-privilege permissions, SHA-pinned actions and build attestation,
and CI publishes the way the release does. No user secret is in the tree: the client id and API key
in `SonyOAuth` are the Sony app's public identifiers and are allow-listed in `.gitleaks.toml`.

## 13. UI redesign and third audit (2026-12-22, on v2.3.5)

### Scope

The owner asked for an audit with the UI first, for the bugs to be fixed, and for the app to feel
better to open and use every day. Everything below is in the working tree on `main` (`7091f82`),
**not committed, not released, not installed**: the reporter's PC still runs the v2.3.5 release.

### Evidence from the reporter's logs (2026-12-13 to 12-22, level Critical)

- After the PC woke, the soundbar stayed disconnected for 94 s on 12-13 (12:29:21 to 12:30:55) and
  80 s on 12-19 (16:27:30 to 16:28:50). Both times the first retry, 5 s after the stream ended, hit
  `SocketException(NetworkUnreachable)`; the credential renewal failed within 18 ms for the same
  reason and started the one-minute renewal backoff; the handshakes at +15 s and +35 s used expired
  keys and were rejected; the failed first attempt had also dropped the remembered address, so each
  recovery included a discovery of about 5 s. On 12-22 the network was there at the first retry and
  the recovery took 8 s.
- 12-13 12:29:21: "Tray icon update failed (Win32 error 1460)", a timeout. It was never retried, so
  the icon kept showing the old state until the next change.

### Findings and fixes

| ID | Finding | Fix | Verified |
| --- | --- | --- | --- |
| P2-22 | Disconnected for 80 to 94 s after a wake (above). | `BraviaEngine.CheckConnection` ends whatever wait is running. `NetworkChangeWatcher` calls it one second after the last network change and on resume (`WM_POWERBROADCAST`); opening the flyout calls it too, but only when disconnected. A renewal that never reached Sony (`ReachedSony`: no name resolution, no connection) retries after 10 s, doubling to 1 minute, and at once after a network change; failures that did reach Sony keep 1 to 15 minutes. The address is kept while the PC has no network. A connection that held for 30 s is retried after 1 s, others after 5 to 60 s. | `ConnectionRecoveryTests`, `NetworkChangeWatcherTests`. Not seen on a real wake yet. |
| P2-23 | Every (re)connect published "connected" with zeros before the first snapshot: the flyout and the tray flashed "Standby, volume 0". | Nothing is published, and no command taken, before the first snapshot. | `NothingIsPublishedAndNoCommandTakenBeforeTheFirstSnapshot` |
| P2-24 | The report of an earlier volume command moved the slider back and lost the wheel steps made since. | The engine remembers what it sent per field (`OwnWrites`) and ignores a report of a value it has since replaced, for at most 3 s (`SettleWindow`); a change made elsewhere still applies at once. `StepVolumeAsync` adds up steps made faster than the soundbar answers. | `OwnCommandReportTests` |
| P2-25 | A notification that carries several changes was read only up to its first entry. | `NotifyParser.ParseNotifyEntries`. | `NotificationWithSeveralChangesYieldsAllOfThem` |
| P2-26 | A tray icon update that Windows did not take was never retried (above). | Retried every few seconds with the newest text and icon, for a limited time. | `TrayIconTests` |
| P2-27 | The tray icon was a blurry shrink of a 64-pixel image, its edges had a dark fringe (`Bitmap.GetHicon` stores premultiplied colours), and the idle and standby tile was nearly invisible on a dark taskbar. | Drawn at the exact size for the taskbar's scale and built as a PNG icon. Shows the format, a soundbar when nothing plays, dimmed when off or away, a red mark when muted. | `TrayIconTests`; renders at 16 to 48 pixels |
| P2-28 | Holding a volume shortcut changed the volume once, and no shortcut gave any feedback. | Held volume shortcuts repeat evenly. A small on-screen display (`OsdWindow`) shows the result, or why nothing happened. | `VolumeShortcutTests`, `OsdWindowTests` |
| P2-29 | Sliders: a press on the track jumped but could not be dragged on; each small step of a touchpad or fine wheel counted as a whole one; End set the volume to 100; the rear level at 0 looked half full; disabled sliders stayed bright blue. | `LevelSlider` (`Controls/`), `WheelStepCounter`. The wheel works anywhere in the flyout, and over the rear slider changes the rear level. | `LevelSliderTests`, `WheelCountsWholeNotches` |
| P2-30 | A thick focus ring stayed after a mouse click and came back on every open. | Focus visuals (keyboard only); the focus is cleared on open. | Renders |
| P2-31 | A card that appeared while the flyout was open could push it down over the taskbar. | It keeps its lower edge when its height changes. | Hidden desktop (below) |
| P2-32 | The flyout flashed at a default position when it opened, moved by a 16 ms timer, and its first opening took about 0.3 s. | Cloaked by DWM until it is placed and drawn; moved once per frame (`FrameAnimation`); created and laid out while the app is idle (`Prepare`). | `PreparedFlyoutIsLaidOutButNotShown`; measurements below |
| P2-33 | A mode tile flipped on every click, also when the command could not be sent. | `ActionTile` shows only what the soundbar reports. | `TileShowsTheSoundbarsStateNotTheClick` |
| P2-34 | Everything dropped to zeros when the connection was lost; muted was barely visible; the channel count appeared twice; inputs had three spellings. | The last levels stay, dimmed; muted is grey with a crossed-out speaker; one label per format (`CodecTaxonomy.Describe`) and one name per input. | `LastLevelsStayWhileTheSoundbarIsAway`, `FormatSplitsIntoItsNameAndItsVariant`, `ChannelsAreNamedOnce` |
| P2-35 | Disabled buttons looked more active than enabled ones, tile names sat at different heights, accent buttons had square corners, light-theme chips were white on white, and the flyout's 12-pixel corners sat inside the 8-pixel ones Windows draws. | Shared styles in `AppResources.xaml`, one icon slot for every tile, 8-pixel corners. | Renders |
| P2-36 | While Settings was open, a click on the tray icon only brought Settings forward. Shortcut keys were shown by their code names (`OemPlus`), and recording one that is in use triggered it. | Settings is modeless; keys are shown as printed; shortcuts are released while one is recorded. A refused Save opens the page with the field in question. | `SettingsWindowTests` |
| P2-37 | Settings: every description was semi-bold (inherited from the selected tab), pages started at different heights, and the last shortcut was cut off. | New layout: pages in a side list, one row style (`SettingRow`), switches instead of check boxes. | `EveryPageLooksLikeTheOthers`; renders |
| P2-38 | The sign-in window's progress was never visible: the embedded browser is a window of its own and Windows draws it over WPF content. Fetching the keys looked like a hang. | The browser is hidden while progress shows, and the text says what is happening. | An isolated WebView2 with a local page: it covers WPF content while visible, and loads its page while hidden. `BrowserIsOutOfSightWhileProgressShows`. **Not run against Sony's page.** |
| P2-39 | The soundbar picker opened in a corner instead of the centre when nothing owned it, a double-click on empty space chose the selected soundbar, each row showed the type ("Speaker") instead of the model, and a screen reader read out the class name. | Centred; only a double-click on a row counts; the model is shown when it differs from the name; rows are named. | `SoundbarsAreNamedForEveryone`, `ModelIsShownOnlyBesideAnotherName`; renders |
| P2-40 | In Windows contrast themes the text on accent buttons and active tiles and the link in the sign-in window could hardly be read: WPF's dictionary for these themes keeps the user's accent colour. It also paints strong fills in the window's own colour, which made the redesign's slider rails and a muted level invisible. | `ContrastColors` puts the contrast theme's own colours over WPF's whenever a window's appearance is applied. | `ContrastThemeGetsItsOwnColorsAndTheThemeItsOwnBack`; every window rendered in a dark and a light contrast theme, simulated in the harness by filling WPF's `SystemColors` cache. **Not seen under a real one.** |
| P2-41 | A minimized Settings, sign-in or soundbar-picker window did not come back when it was asked for again. With one of the last two open, a click on the tray icon did nothing visible. | `WindowActivation.BringForward` restores it first; `Window.Activate` alone leaves it minimized. | Hidden desktop: Settings comes back normal or maximized, as it was. No unit test, because it would take the focus from whoever runs it. |

New besides the fixes: the wheel over the tray icon changes the volume and a middle click mutes; an
announcement of a new sound format (off by default); mute and power in the tray menu; keys in the
flyout (arrows, Page Up/Down, M, N, S, V; everything but the arrows counts once while held, or a held
M would flip back and forth); a colour glow behind the badge that follows the format; "Turn on" where
the format is shown in standby; "Soundbar not found" after 12 s of searching with the flyout open.

### How it was checked

- `-warnaserror` Release build and `dotnet format --verify-no-changes` clean. Tests: 573 before, 681
  now, none failing. The PC has SDK 10.0.302, which `global.json` refuses, so the format check and
  the publishes ran in a scratch copy without that file.
- Each fix with a test was reverted on its own in a scratch copy to see the test fail: 14 in the
  engine and parser, 51 in the UI. Two UI ones were missed at first. One was a `catch` that could
  never run (`Timer.Change` after `Dispose` does not throw on .NET 10; removed), the other a test
  that compared a setting with itself (fixed).
- Both variants were published in the release's order; each folder holds one executable. The render
  harness was published as a single file both ways and opened every window without an error. The
  framework-dependent app itself has run since the install below; the self-contained one was not
  started, because a second copy only signals the first.
- Windows were rendered in a harness outside the repository, on a private Windows desktop
  (`CreateDesktop`), so nothing appeared on the reporter's screen: every state of the flyout in dark
  and light at 300 % and 100 %, the other windows in dark and light, everything in two contrast
  themes.
- DWM reports the flyout cloaked right after the call that opens it and not cloaked afterwards
  (`DWMWA_CLOAKED`), also when it is opened and closed in quick succession. While it moves, a frame
  comes every 15 to 23 ms on average at 300 %.
- Processor time with the windows hidden: 0.0 % of one core when connected, below 1 % while searching,
  before and after the flyout and the on-screen display were open. The turning ring costs 15 % of one
  core at 300 %, only while the flyout is open and searching.
- First opening, from the click to the first visible frame, at 300 % on that desktop: v2.3.5
  326 ms; now 62 to 65 ms (about 215 ms without `Prepare`). Preparing costs about 9 MB while the
  flyout has not been opened; after the first opening the memory equals v2.3.5's (67 to 69 MB).

### Installed 2026-12-23 01:30

The framework-dependent publish of this working tree (on `7091f82`; product version `2.3.5` without a
commit, because it was built in a copy without a repository), SHA-256
`433F16B221EF2F10BCD952333E0397816507E7F177B1ADAAA996690C44A0C3C2`, copied over
`Documents\bin\BraviaTheatrePC.exe` and started with `explorer.exe`. The v2.3.5 exe it replaced
(SHA-256 `6D8DB948...73F2D54A`) is kept as `BraviaTheatrePC.exe.2.3.5.bak`. Rollback: exit the app,
copy the `.bak` over the exe, start it again; v2.3.5 ignores the three new settings.

The running copy was not force-stopped this time. `WM_QUERYENDSESSION` with `ENDSESSION_CLOSEAPP`,
sent to its windows, is what Windows' Restart Manager does for an installer, and WPF answers it with
a normal shutdown: it was gone after 43 ms. Prefer this to `Stop-Process` for the next install.

- Connected on port 55051 1.1 s after the start; 47 MB private bytes, 58 MB once the flyout had been
  opened. No processor time at all in 45 s once settled (7 minutes in); short bursts in the first
  two minutes. `coreclr.dll` comes from the 10.0.15 folder, `WebView2Loader.dll` is pinned,
  `settings.json` is unchanged, nothing was logged and no crash was reported.
- On the real screen at 300 %, over a patterned window and after 20 s without input, the message
  Explorer sends for a click opened the installed copy's flyout: tinted, blurred acrylic with its
  edge, the soundbar's real state, a smooth slide and fade both ways. It was visible 150 to 190 ms
  after the click, with a screen recorder running; without one it was not measured. The figures for
  the first opening above are from the private desktop.
- The tray icon is sharp on the taskbar. The tray menu and the on-screen display (volume and format)
  were shown there by the harness, with the same code and a simulated soundbar.

### After the first day in use, 2026-12-23

- The owner likes the redesign and asked for "Idle" where the flyout said "Nothing playing" and
  "Waiting for sound". It is that one word now, as in v2.3.5, in the flyout, the tray menu and the
  tooltip (`SoundbarPlayingNothingIsIdleEverywhere`).
- First real wake with it, at 13:51:03: the keepalive failed at 13:51:06 and no connection attempt
  failed after that. (The log level is Critical, so the reconnect itself is not in the log.) On
  2026-12-19 v2.3.5 still had failing attempts 35 s after a wake.
- The daily credential renewal at 13:56 ran on the open connection.
- It held 115 MB private bytes by then, 58 MB the night before. That is not a leak: 61 MB of it was
  the managed heap, which .NET lets grow in proportion to the processor's L3 cache (96 MB there)
  before it collects. In the harness the live heap, handles, GDI and USER objects are the same
  after 70 openings of the flyout, the tray menu and the on-screen display, and after 62 of
  Settings, as after 6. Settings leaves the most to collect.

### Released as v2.4.0 and installed, 2026-12-23

The work was rebased onto the dependency updates of 2026-12-12 (only this file conflicted), then
rehearsed in a scratch copy the way `release.yml` does it: restore for `win-x64`, build and 681 tests
with warnings as errors, both publishes. `main` was pushed first and the tag only after CI had
passed on it.

`BraviaTheatrePC-FrameworkDependent.exe` from the release (reports `2.4.0+87544f2`), SHA-256
`D89AB870351D4F20F83A16932F59119ABD7077E046CD1FB09EB682843E607F37`, matches the published `.sha256`;
`gh attestation verify` names `release.yml` at `refs/tags/v2.4.0`. It replaced the build of 01:30 at
14:14, with the same procedure: the running copy exited 37 ms after `WM_QUERYENDSESSION`. That build
is not kept, because the release is the same code apart from the idle wording and the packages; the
rollback is `BraviaTheatrePC.exe.2.3.5.bak`. Checked: connected on port 55051 1.0 s after the start,
46 MB private bytes, nothing logged, no crash reported, the Run entry still points at it. Opened once
on the real screen the same way as at 01:30: acrylic, live state, and "Idle" with nothing playing.

### Dead ends

- Fading the acrylic itself (layered-window alpha) was not tried: the experiment waited for a
  minute without input, which never came. The content fades and the window slides, as before.
- `TabPanel` ignores its children's margins; the Settings list uses a `StackPanel` as items host.
- A lighter `Prepare` that only creates the flyout left 103 ms; one that also shows it cloaked
  gained another 10 ms for 8 MB more. Creating and laying out was the best trade.

### Open

- Not checked on the reporter's PC by an agent, because it needs their hands or changes the volume:
  the slider under a real mouse, wheel and middle click over the tray icon, held shortcuts, recording
  a shortcut, the format announcement, and signing in on Sony's page.
- The screenshots in the README show the design of August. They are captures of the owner's desktop,
  so retaking them is left to the owner.
- The reporter's PC has Desktop Runtime 10.0.15, and the framework-dependent build uses the installed
  one. 10.0.16 came out on 2026-12-08 and lists 23 CVEs. Updating it is an install, so it needs the
  owner's go-ahead: `winget upgrade Microsoft.DotNet.DesktopRuntime.10`, then restart the app.
