# Phone Mirror executable security check

| Check | Result |
| --- | --- |
| File | `PhoneMirror.exe` 1.0.0, Windows x64 |
| Build | .NET 10 SDK 10.0.404, framework-dependent single file |
| SHA-256 | `44862b8250361d054d76c140fbc23dc5a86e7f906b9b37fa06444c98ad6a01be` |
| Authenticode | Unsigned (`NotSigned`) |
| Antivirus | Kaspersky 21.27 local file scan on December 2, 2026, using databases dated December 2, 2026 |
| Antivirus result | 6 objects processed, 6 OK, 0 detections, 0 suspicions, 0 skipped, 0 errors |
| Runtime check | The release executable displayed its built-in sample video on Windows 11 |

The scan covered the exact executable identified by the hash above. A scan result reflects one engine and its definitions at scan time. A matching hash verifies file integrity against this report. Publisher identity requires a digital signature.

From the folder containing your download, run:

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\PhoneMirror.exe
Get-AuthenticodeSignature -LiteralPath .\PhoneMirror.exe | Select-Object Status
```

The viewer source is in [PhoneMirror/](../PhoneMirror/). ADB, scrcpy, and FFmpeg are installed separately and fall outside this executable scan. The preview and screenshots used a generated test pattern. Live mirroring was outside the scope of this check.
