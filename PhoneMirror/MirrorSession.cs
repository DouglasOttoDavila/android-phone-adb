using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace PhoneMirror;

internal static class MirrorSession
{
    internal const int Width = 400;
    internal const int Height = 928;
    internal const int Stride = Width * 4;
    private const string ScrcpyVersion = "5.0.1";

    internal static string? ParseEndpoint(string value)
    {
        value = value.Trim();
        var parts = Regex.Match(value, @"^(?<host>[0-9.]+|\[[0-9a-fA-F:]+\]):(?<port>[0-9]{1,5})$");
        if (!parts.Success || !IPEndPoint.TryParse(value, out var endpoint) || endpoint.Port == 0)
            return null;

        // Reject shorthand or alternate forms of IPv4 so the selected device is unambiguous.
        if (endpoint.AddressFamily == AddressFamily.InterNetwork &&
            parts.Groups["host"].Value != endpoint.Address.ToString())
            return null;
        return endpoint.ToString();
    }

    internal static async Task RunPhoneAsync(string endpoint, bool keepScreenOn, Action<string> report,
        Action<byte[]> render, CancellationToken token)
    {
        string adb = FindAdb();
        string ffmpeg = FindProgram("ffmpeg");
        string scrcpy = FindProgram("scrcpy");
        var serverFile = Path.Combine(Path.GetDirectoryName(scrcpy)!, "scrcpy-server");
        var version = await CommandAsync(scrcpy, token, "--version");
        if (!File.Exists(serverFile) || !version.StartsWith($"scrcpy {ScrcpyVersion} "))
            throw new InvalidOperationException($"This viewer requires scrcpy {ScrcpyVersion} with its matching server.");

        var connection = await CommandAsync(adb, token, "connect", endpoint);
        if (!connection.Contains("connected to ", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Check Wireless debugging and use the connection port. Pair the phone locally if needed.");

        var state = await CommandAsync(adb, token, "-s", endpoint, "get-state");
        if (state.Trim() != "device")
            throw new InvalidOperationException("Authorize this computer in Wireless debugging and try again.");

        var model = (await CommandAsync(adb, token, "-s", endpoint, "shell", "getprop", "ro.product.model")).Trim();
        report(string.IsNullOrWhiteSpace(model) ? "Waiting for phone video…" : $"Waiting for {model}…");
        var sessionId = RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString("x8");
        var remoteFile = $"/data/local/tmp/phone-mirror-{sessionId}.jar";
        string? forward = null;
        try
        {
            await CommandAsync(adb, token, "-s", endpoint, "push", serverFile, remoteFile);
            // Read back the forward after it is allocated, even if Stop was pressed during setup.
            using var setup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            string allocatedPort = (await CommandAsync(adb, setup.Token, "-s", endpoint,
                "forward", "tcp:0", $"localabstract:scrcpy_{sessionId}")).Trim();
            if (!int.TryParse(allocatedPort, out int port) || port is < 1 or > 65535)
                throw new InvalidOperationException("ADB could not allocate a video tunnel.");
            forward = $"tcp:{port}";
            token.ThrowIfCancellationRequested();

            string wakeEnabled = keepScreenOn ? "true" : "false";
            using var server = Start(adb, "-s", endpoint, "shell", $"CLASSPATH={remoteFile}",
                "app_process", "/", "com.genymobile.scrcpy.Server", ScrcpyVersion, $"scid={sessionId}",
                "tunnel_forward=true", "audio=false", $"control={wakeEnabled}", "raw_stream=true", "send_dummy_byte=true",
                "video_codec=h264", "max_size=1080", "max_fps=30", "video_bit_rate=4000000",
                $"power_on={wakeEnabled}", $"keep_active={wakeEnabled}", "clipboard_autosync=false");
            var serverOutput = server.StandardOutput.ReadToEndAsync();
            var serverErrors = server.StandardError.ReadToEndAsync();
            try
            {
                using var socket = await OpenVideoAsync(port, server, token);
                // scrcpy starts its keep-active controller after accepting the second connection.
                // The viewer never sends control messages on this socket.
                using var wakeChannel = keepScreenOn ? new TcpClient(AddressFamily.InterNetwork) : null;
                if (wakeChannel is not null)
                    await wakeChannel.ConnectAsync(IPAddress.Loopback, port, token);
                await DecodeAsync(ffmpeg, socket.GetStream(), render, token);
                throw new IOException("Phone video ended.");
            }
            catch (Exception) when (!token.IsCancellationRequested && server.HasExited)
            {
                await serverOutput;
                await serverErrors;
                throw new IOException("The phone’s video stream ended. Check Wireless debugging and reconnect.");
            }
            finally
            {
                // Closing the video socket lets the device server finish normally.
                using var grace = new CancellationTokenSource(TimeSpan.FromMilliseconds(700));
                try { await server.WaitForExitAsync(grace.Token); }
                catch (OperationCanceledException) { Stop(server); }
            }
        }
        finally
        {
            if (forward is not null)
                await CleanupAsync(adb, endpoint, "forward", "--remove", forward);
            await CleanupAsync(adb, endpoint, "shell", "rm", "-f", remoteFile);
        }
    }

    internal static async Task RunPreviewAsync(Action<byte[]> render, CancellationToken token)
    {
        string ffmpeg = FindProgram("ffmpeg");
        using var source = Start(ffmpeg, "-hide_banner", "-loglevel", "error",
            "-nostdin", "-re", "-f", "lavfi", "-i", "testsrc2=size=432x960:rate=24",
            "-c:v", "libx264", "-preset", "ultrafast", "-tune", "zerolatency",
            "-pix_fmt", "yuv420p", "-f", "h264", "pipe:1");
        var errors = source.StandardError.ReadToEndAsync();
        try
        {
            await DecodeAsync(ffmpeg, source.StandardOutput.BaseStream, render, token);
            throw new IOException("The sample video ended.");
        }
        finally { Stop(source); await errors; }
    }

    private static async Task<TcpClient> OpenVideoAsync(int port, Process server, CancellationToken token)
    {
        using var startup = CancellationTokenSource.CreateLinkedTokenSource(token);
        startup.CancelAfter(TimeSpan.FromSeconds(12));
        var marker = new byte[1];
        try
        {
            while (!server.HasExited)
            {
                var client = new TcpClient(AddressFamily.InterNetwork);
                bool connected = false;
                try
                {
                    await client.ConnectAsync(IPAddress.Loopback, port, startup.Token);
                    connected = await client.GetStream().ReadAsync(marker.AsMemory(), startup.Token) == 1 &&
                        marker[0] == 0;
                    if (connected)
                        return client;
                }
                catch (SocketException) { }
                catch (IOException) { }
                finally { if (!connected) client.Dispose(); }
                await Task.Delay(130, startup.Token);
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new IOException("The phone did not start video in time. Reconnect with the screen unlocked.");
        }
        throw new IOException("The phone could not start its video server.");
    }

    private static async Task DecodeAsync(string ffmpeg, Stream source, Action<byte[]> render, CancellationToken token)
    {
        // Fill the aperture for near-matching portrait feeds with a small centered crop.
        // Preserve the whole image for landscape and wider aspect-ratio differences.
        string apertureAspect = $"({Width}/{Height})";
        string fitWidth = $"if(gt(a,{apertureAspect})*lte(a,1.08*{apertureAspect}),-2,{Width})";
        string fitHeight = $"if(between(a,0.92*{apertureAspect},{apertureAspect}),-2,{Height})";
        string screenFit = $"scale=w='{fitWidth}':h='{fitHeight}':force_original_aspect_ratio=decrease,"
            + $"pad='max(iw,{Width})':'max(ih,{Height})':(ow-iw)/2:(oh-ih)/2:color=black,"
            + $"crop={Width}:{Height}";
        using var decoder = Start(ffmpeg, "-hide_banner", "-loglevel", "error",
            "-nostdin", "-probesize", "2048", "-analyzeduration", "1", "-fpsprobesize", "0",
            "-threads", "1", "-flags", "low_delay", "-f", "h264", "-i", "pipe:0",
            "-an", "-vf", screenFit,
            "-filter_threads", "1", "-threads", "1", "-vsync", "0", "-pix_fmt", "bgra",
            "-f", "rawvideo", "pipe:1");
        using var stopDecoder = token.Register(() => Stop(decoder));
        var errors = decoder.StandardError.ReadToEndAsync();
        using var pumpCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var pump = PumpAsync();

        using var firstFrameTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        firstFrameTimeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var stopOnTimeout = firstFrameTimeout.Token.Register(() => Stop(decoder));
        bool receivedVideo = false;
        try
        {
            var stdout = decoder.StandardOutput.BaseStream;
            var frame = new byte[Stride * Height];
            while (true)
            {
                int offset = 0;
                while (offset < frame.Length)
                {
                    int read = await stdout.ReadAsync(frame.AsMemory(offset), token);
                    if (read == 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (firstFrameTimeout.IsCancellationRequested)
                            throw new IOException("No video arrived. Reconnect with the phone screen unlocked.");
                        if (decoder.HasExited && decoder.ExitCode != 0)
                            throw new IOException("FFmpeg was unable to decode the video.");
                        return;
                    }
                    offset += read;
                }
                if (!receivedVideo)
                {
                    receivedVideo = true;
                    firstFrameTimeout.CancelAfter(Timeout.InfiniteTimeSpan);
                }
                render(frame);
            }
        }
        finally
        {
            pumpCancellation.Cancel();
            Stop(decoder);
            try { await pump; }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            await errors;
        }

        async Task PumpAsync()
        {
            using var input = decoder.StandardInput.BaseStream;
            // Dispose the source to interrupt a pending synchronous Windows pipe read on exit.
            using var cancelRead = pumpCancellation.Token.Register(source.Dispose);
            try { await source.CopyToAsync(input, 8192, pumpCancellation.Token); }
            catch (ObjectDisposedException) when (pumpCancellation.IsCancellationRequested) { }
        }
    }

    private static string FindAdb()
    {
        var sdkRoot = Environment.GetEnvironmentVariable("ANDROID_HOME");
        if (!string.IsNullOrEmpty(sdkRoot))
        {
            var configuredAdb = Path.Combine(sdkRoot, "platform-tools", "adb.exe");
            if (File.Exists(configuredAdb))
                return configuredAdb;
        }
        var defaultAdb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Android", "Sdk", "platform-tools", "adb.exe");
        return File.Exists(defaultAdb) ? defaultAdb : FindProgram("adb");
    }

    private static string FindProgram(string name)
    {
        var search = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var folder in search.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = folder.Trim('"');
            if (!Path.IsPathFullyQualified(directory))
                continue;

            var path = Path.Combine(directory, name + ".exe");
            if (File.Exists(path))
                return Path.GetFullPath(path);
        }
        throw new InvalidOperationException($"{name} was not found on the Windows PATH.");
    }

    private static Process Start(string executable, params string[] arguments)
    {
        var options = new ProcessStartInfo(executable)
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string argument in arguments)
            options.ArgumentList.Add(argument);
        return Process.Start(options) ?? throw new IOException("Could not start a video tool.");
    }

    private static async Task<string> CommandAsync(string executable, CancellationToken token,
        params string[] arguments)
    {
        token.ThrowIfCancellationRequested();
        using var process = Start(executable, arguments);
        using var terminate = token.Register(() => Stop(process));
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(token);
        if (process.ExitCode != 0)
            throw new IOException("A device command failed. Check Wireless debugging, local pairing, and the connection address.");
        await errors;
        return await output;
    }

    private static async Task CleanupAsync(string adb, string endpoint, params string[] command)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await CommandAsync(adb, timeout.Token, new[] { "-s", endpoint }.Concat(command).ToArray()); }
        catch (Exception error) when (error is IOException or OperationCanceledException) { }
    }

    private static void Stop(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
