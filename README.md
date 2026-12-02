# Android phone ADB

Use this Codex skill to work with your Android phone over Wi-Fi using Android Debug Bridge (ADB). It can check device status, install or launch an APK, inspect app diagnostics, or transfer a specific file.

## 1. Install with one Codex prompt (preferred)

This guide covers **Windows 11 x64**. The skill uses ADB for phone tasks. **Phone Mirror** is an optional Windows viewer available as a separate download.

Open Codex on the Windows PC you want to use and paste this prompt.

> Install the `android-phone-adb` skill from https://github.com/DouglasOttoDavila/android-phone-adb. Its `SKILL.md` is at the repository root. Also set up Phone Mirror using the README. Check for missing prerequisites, download `PhoneMirror.exe` from GitHub Releases, verify its SHA-256 against the published scan report, and install it in `%LOCALAPPDATA%\Programs\PhoneMirror\`. Run the built-in Preview to verify it works, then guide me through enabling Wireless debugging and pairing my phone.

Include the Phone Mirror request if you want the viewer installed. A request to install the skill alone installs the skill files. Codex needs local access to the PC and may ask you to approve prerequisite installs. On the phone, you enable Wireless debugging and open the pairing dialog. Enter the pairing code locally at the terminal prompt or pair through Android Studio.

### Manual installation

1. Install [Android SDK Platform-Tools](https://developer.android.com/tools/releases/platform-tools) using Android Studio's SDK Manager or the standalone download. Add `platform-tools` to your `PATH`, open a new terminal, and run `adb version`.
2. Clone or download this repository. Copy [SKILL.md](SKILL.md) to `%USERPROFILE%\.agents\skills\android-phone-adb\SKILL.md` for personal use, or to `<project>/.agents/skills/android-phone-adb/SKILL.md` for one project.
3. Open Codex and select **android-phone-adb** in the skill picker or use `$android-phone-adb` in a prompt. Restart Codex if it was open when you updated `PATH` or if the skill does not appear.
4. For the optional viewer, follow [Install and run the viewer](#install-and-run-the-viewer).

[Codex skill documentation](https://learn.chatgpt.com/docs/build-skills)

## 2. Enable Wireless debugging on Android

1. Use a phone running **Android 11 or later**. Connect the phone and computer to the same Wi-Fi network.
2. On the phone, open **Settings → About phone → Build number**. Tap **Build number** seven times and enter your screen-lock PIN if prompted. On many Samsung phones, **Build number** is under **About phone → Software information**.
3. Find **Developer options** in Settings, often under **System**. Open **Wireless debugging**, turn it on, and approve the network prompt if it appears.
4. To pair this computer for the first time, tap **Pair device with pairing code**. Keep that screen open and run this command in a terminal on the computer. Replace the placeholder with the IP address and port from the pairing dialog.

   ```text
   adb pair "PAIRING_IP:PAIRING_PORT"
   ```

   Enter the six-digit code at the terminal prompt and keep it out of chat. You can also pair through Android Studio's **Pair Devices Using Wi-Fi** flow.

5. After pairing succeeds, return to the main **Wireless debugging** screen. Use the **IP address & port** shown there for the connection. The pairing dialog has its own port.

[Android Developer options](https://developer.android.com/studio/debug/dev-options) · [Android wireless ADB guide](https://developer.android.com/tools/adb#connect-to-a-device-over-wi-fi)

## 3. Use the skill

Start with a read-only request.

> Use $android-phone-adb to verify the model of my phone over Wireless debugging.

Give Codex the current connection IP address and port from the main **Wireless debugging** screen when asked. Codex connects, checks the device model, and targets that phone for the requested work. You can also ask it to install a named local APK, check diagnostics for a specific app package, or transfer a file between two named paths.

If the connection fails, check that Wireless debugging is still on, both devices can reach each other on the same network, and the connection port still matches the phone's screen. If the computer is missing from **Paired devices**, repeat the pairing step. When you're finished, you can turn off Wireless debugging. To revoke pairing, select the computer under **Paired devices** and tap **Forget**.

## Phone Mirror for Windows

**PhoneMirror.exe** gives you a live, view-only window while Codex works with your Android phone. You can pin or resize the window. **Keep phone screen on** is enabled by default. Clear it before connecting if you want the phone's normal screen timeout. The viewer shows video without audio or remote input and keeps the stream and connection address in memory.

| Ready to connect | Built-in preview |
| --- | --- |
| <img src="docs/phone-mirror-ready.png" width="240" alt="Phone Mirror controls with an empty address field"> | <img src="docs/phone-mirror-preview.png" width="240" alt="Phone Mirror playing its built-in color-bar sample"> |

### Live demo

https://github.com/user-attachments/assets/f9880125-d4d4-4291-9178-749950a7b1bc

### Install and run the viewer

1. On **Windows 11 x64**, install the x64 **.NET 10 Desktop Runtime** and Android Platform-Tools. [Microsoft .NET downloads](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) · [Android Platform-Tools](https://developer.android.com/tools/releases/platform-tools)
2. Extract the Windows x64 **scrcpy 5.0.1** release. Add its directory to `PATH` and keep `scrcpy.exe` next to its matching `scrcpy-server`. Add a Windows FFmpeg build to `PATH` as well. The built-in Preview button requires FFmpeg with `libx264`. Open a new terminal and check `scrcpy --version` and `ffmpeg -version`. Restart Codex to pick up the updated `PATH`. [scrcpy 5.0.1](https://github.com/Genymobile/scrcpy/releases/tag/v5.0.1) · [FFmpeg downloads](https://ffmpeg.org/download.html)
3. Download **PhoneMirror.exe** from [GitHub Releases](https://github.com/DouglasOttoDavila/android-phone-adb/releases/latest) and check its SHA-256 against the [scan report](docs/phone-mirror-security.md). The build is unsigned and Windows may show a publisher warning.
4. Run **PhoneMirror.exe** and select **Preview** to check video playback without a phone. After [pairing your phone](#2-enable-wireless-debugging-on-android), enter the current **IP address & port** from the main Wireless debugging screen and select **Connect**. Select **Stop** or close the window when you're done.

To let the skill launch the viewer, place `PhoneMirror.exe` in `%LOCALAPPDATA%\Programs\PhoneMirror\` and ask Codex to open Phone Mirror as part of your phone task.

> Use $android-phone-adb to verify my phone model, then open Phone Mirror so I can watch.

### Build from source

Install the x64 .NET 10 SDK on Windows and run this from the repository root. The output is `release-assets/PhoneMirror.exe`. This builds the viewer from [source](PhoneMirror/) and uses your separately installed ADB, scrcpy, and FFmpeg.

```powershell
dotnet publish PhoneMirror/PhoneMirror.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -p:ContinuousIntegrationBuild=true -o release-assets
```
