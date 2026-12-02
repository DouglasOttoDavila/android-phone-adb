---
name: android-phone-adb
description: Access the user's Android phone over authorized wireless ADB for a requested device task, such as checking device status, installing or launching an APK, inspecting app diagnostics, or transferring a named file. Ask for the phone's current Wireless debugging IP address and port when access is needed.
---

# Android phone access over wireless ADB

Use this skill for a specific task on the user's phone. When the user asks only whether access is possible, explain what is needed and wait for a device task.

## Get the current endpoint

At the start of each new phone-access request, before connecting or running a device command, ask: **What is the current IP address and port shown under Settings → Developer options → Wireless debugging → IP address & port?** A current endpoint the user explicitly supplies for this request satisfies this step. If access drops and the endpoint no longer works, ask for the current one again.

Use the address and port only during that task. Never save them in skill files, project config, evidence, or memory, and never reuse an endpoint from an earlier request or silently select a discovered device. The port in **Pair device with pairing code** is for pairing and can differ from the connection port on the main Wireless debugging screen.

## Connect and verify the target

1. Find the installed Android SDK Platform-Tools `adb`. Check the user-supplied executable path, the SDK platform-tools directory, and PATH. Prefer the SDK copy over an older bundled executable when both are available. Check `adb version`.
2. Validate the literal IP and numeric port and pass them as a single argument. Use `adb connect <current-ip:port>`, then `adb devices -l`. Make sure the requested endpoint maps to a device in state `device` and verify the model with `adb -s <endpoint> shell getprop ro.product.model`. Use that explicit `-s` target on every device command.
3. If connection fails, confirm Wireless debugging is on and the phone and computer can reach each other on the same local network. Use `adb mdns services` as a diagnostic if available. A discovered `_adb-tls-connect._tcp` entry can help spot a typo or a changed port. Ask the user to confirm a differing endpoint before connecting to it.
4. If pairing is required, have the user pair locally through Android Studio or let them complete the pairing-code flow in their own terminal using `adb pair <pairing-ip:port>`. Keep the pairing code out of chat, evidence and command history. Once paired, use the current connection endpoint from the main Wireless debugging screen. If Android needs an unlock or on-device approval, ask the user to do it on the phone.

## Open Phone Mirror on request (Windows)

When the user requests Phone Mirror, launch it visibly after verifying the device, or reuse a viewer already streaming the verified phone. Use the path the user supplied or the standard install location below. Pass the verified endpoint for this task. Add `--allow-sleep` after the endpoint when the task depends on the phone's normal display timeout.

```powershell
$viewer = Join-Path $env:LOCALAPPDATA 'Programs/PhoneMirror/PhoneMirror.exe'
Start-Process -FilePath $viewer -ArgumentList '--endpoint', $verifiedEndpoint
```

Check for **Live · View only** before reporting a successful stream. If the viewer is unavailable or cannot stream, report that and continue the authorized ADB task when possible. Leave the viewer open for the user. Closing it stops the stream and attempts to remove its ADB forward and temporary server from the phone.

## Carry out the requested task

- Start with the smallest read-only check that establishes the device or app state. For an APK install, verify the local APK and use `adb -s <endpoint> install -r <apk>` when preserving the existing app's data. Verify the installed package/version and launch only if requested or needed for the test. If the signer or version prevents the update, report it and preserve the existing installation.
- For diagnostics, filter at the device to the requested app, process or service where tooling allows. Large system dumps often contain unrelated notifications or app data. Capture only the evidence needed. For file transfer, use named, authorized paths with `adb -s <endpoint> push` or `pull` and verify the resulting file at the destination.
- Keep changes within the requested task. Get separate authorization for destructive or device-wide changes outside its scope. Preserve the existing installation, app data and permissions during test work. Remove synthetic test entries, temporary notifications and any ADB forward or reverse created solely for the test. Avoid interrupting wireless ADB with global radio changes during a phone test. Disconnect this endpoint only if requested or if the task called for a temporary connection. Let the viewer close before disconnecting a temporary connection it uses.
- Report the verified device model, actions performed, and results or blockers. Keep the endpoint and unrelated phone data out of durable evidence.

[Official Android ADB guide](https://developer.android.com/tools/adb)
