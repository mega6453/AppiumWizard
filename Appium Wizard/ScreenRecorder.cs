using NLog;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Appium_Wizard
{
    // Records a device screen to a video file.
    // Android records with scrcpy (H.264 encoded on the device), iOS captures the WDA MJPEG stream with ffmpeg.
    // Both write MKV while recording, which stays readable if the process dies, and are converted to MP4 at the end.
    public sealed class ScreenRecorder
    {
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(10);
        private static readonly ConcurrentDictionary<ScreenRecorder, byte> activeRecorders = new();
        private static readonly object consoleLock = new();

        private readonly Process process;
        private readonly string ffmpegPath;
        private readonly string conversionOptions;
        private readonly string workingFile;
        private readonly string finalFile;
        private readonly bool stopWithCtrlC;
        private readonly Queue<string> recentOutput = new();
        private volatile bool recordingReported;
        private int stopRequested;

        // Completes when recording has ended for any reason (Stop, device disconnected, tool crashed).
        // The result is the saved video file, or null if nothing usable was recorded.
        public Task<string?> Completion { get; private set; } = Task.FromResult<string?>(null);

        private ScreenRecorder(string exePath, string arguments, string ffmpegPath, string conversionOptions, string outputPathWithoutExtension, bool stopWithCtrlC)
        {
            this.ffmpegPath = ffmpegPath;
            this.conversionOptions = conversionOptions;
            this.stopWithCtrlC = stopWithCtrlC;
            workingFile = outputPathWithoutExtension + ".mkv";
            finalFile = outputPathWithoutExtension + ".mp4";
            process = new Process { StartInfo = CreateStartInfo(exePath, arguments) };
            process.OutputDataReceived += (sender, e) => OnOutput(e.Data);
            process.ErrorDataReceived += (sender, e) => OnOutput(e.Data);
        }

        public static Task<ScreenRecorder> StartAndroidAsync(string scrcpyPath, string ffmpegPath, string serial, string outputPathWithoutExtension)
        {
            string arguments = $"-s {serial} --no-window --no-playback --no-control --no-audio --record=\"{outputPathWithoutExtension}.mkv\"";
            return new ScreenRecorder(scrcpyPath, arguments, ffmpegPath, "-c copy", outputPathWithoutExtension, stopWithCtrlC: true).StartAsync();
        }

        public static Task<ScreenRecorder> StartMjpegAsync(string ffmpegPath, string streamUrl, string outputPathWithoutExtension)
        {
            // Copy the JPEG frames as they arrive. Encoding while capturing loses the wall clock timing, so encode afterwards.
            string arguments = $"-hide_banner -loglevel warning -nostats -y -use_wallclock_as_timestamps 1 -f mjpeg -i {streamUrl} " +
                $"-c copy -flush_packets 1 \"{outputPathWithoutExtension}.mkv\"";
            // H.264 plays in far more players than MJPEG. libopenh264 needs even dimensions.
            const string toH264 = "-an -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2:out_range=tv,format=yuv420p\" -c:v libopenh264 -b:v 4M";
            return new ScreenRecorder(ffmpegPath, arguments, ffmpegPath, toH264, outputPathWithoutExtension, stopWithCtrlC: false).StartAsync();
        }

        // Asks the recording tool to finish the file. Safe to call more than once.
        public Task<string?> StopAsync()
        {
            if (Interlocked.Exchange(ref stopRequested, 1) == 0)
            {
                Task.Run(StopProcess);
            }
            return Completion;
        }

        public static Task StopAllAsync()
        {
            return Task.WhenAll(activeRecorders.Keys.Select(recorder => recorder.StopAsync()).ToList());
        }

        private async Task<ScreenRecorder> StartAsync()
        {
            Logger.Info($"Starting screen recording: {process.StartInfo.FileName} {process.StartInfo.Arguments}");
            lock (consoleLock)
            {
                // Child processes inherit "ignore Ctrl+C" if this application was launched that way, which would break StopAsync.
                SetConsoleCtrlHandler(IntPtr.Zero, false);
                process.Start();
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            activeRecorders.TryAdd(this, 0);
            Completion = Task.Run(FinishAsync);

            var timer = Stopwatch.StartNew();
            while (!process.HasExited && timer.Elapsed < StartTimeout)
            {
                if (recordingReported || HasContent(workingFile))
                {
                    return this;
                }
                await Task.Delay(200);
            }

            string details = GetRecentOutput();
            await StopAsync();
            throw new InvalidOperationException("Screen recording did not start." + (details.Length > 0 ? "\n\n" + details : ""));
        }

        private void StopProcess()
        {
            try
            {
                if (process.HasExited)
                {
                    return;
                }
                if (stopWithCtrlC)
                {
                    SendCtrlC();
                }
                else
                {
                    process.StandardInput.WriteLine("q");
                    process.StandardInput.Flush();
                    process.WaitForExit((int)StopTimeout.TotalMilliseconds);
                }
                if (!process.HasExited)
                {
                    Logger.Warn("Recording process did not stop in time, killing it");
                    process.Kill();
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to stop the recording process");
                try { process.Kill(); } catch (Exception) { }
            }
        }

        private async Task<string?> FinishAsync()
        {
            try
            {
                await process.WaitForExitAsync();
                Logger.Info($"Recording process exited with code {process.ExitCode}. {GetRecentOutput()}");
                if (!HasContent(workingFile))
                {
                    File.Delete(workingFile);
                    return null;
                }
                return await ConvertToMp4Async() ? finalFile : workingFile;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to finish the screen recording");
                return HasContent(workingFile) ? workingFile : null;
            }
            finally
            {
                activeRecorders.TryRemove(this, out _);
            }
        }

        // Android is a plain stream copy. Either way the MP4 gets a duration and seek index.
        private async Task<bool> ConvertToMp4Async()
        {
            string arguments = $"-hide_banner -loglevel error -y -i \"{workingFile}\" {conversionOptions} -movflags +faststart \"{finalFile}\"";
            using var converter = new Process { StartInfo = CreateStartInfo(ffmpegPath, arguments) };
            converter.Start();
            Task<string> output = converter.StandardOutput.ReadToEndAsync();
            Task<string> error = converter.StandardError.ReadToEndAsync();
            await converter.WaitForExitAsync();
            await output;

            if (converter.ExitCode == 0 && HasContent(finalFile))
            {
                File.Delete(workingFile);
                return true;
            }
            Logger.Error($"Could not convert the recording to MP4, keeping the MKV file. {await error}");
            File.Delete(finalFile);
            return false;
        }

        private static ProcessStartInfo CreateStartInfo(string exePath, string arguments)
        {
            return new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
        }

        // Output must always be read, otherwise the pipe fills up and the recording process freezes.
        private void OnOutput(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }
            if (line.Contains("Recording started"))
            {
                recordingReported = true;
            }
            lock (recentOutput)
            {
                recentOutput.Enqueue(line);
                if (recentOutput.Count > 10)
                {
                    recentOutput.Dequeue();
                }
            }
        }

        private string GetRecentOutput()
        {
            lock (recentOutput)
            {
                return string.Join("\n", recentOutput);
            }
        }

        private static bool HasContent(string path)
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length > 0;
        }

        // scrcpy only finalizes the file properly on Ctrl+C. Borrow the hidden console of the process to send it.
        private void SendCtrlC()
        {
            lock (consoleLock)
            {
                if (!AttachConsole((uint)process.Id))
                {
                    Logger.Warn("Could not attach to the recording process console");
                    return;
                }
                try
                {
                    SetConsoleCtrlHandler(IntPtr.Zero, true); // Ignore the Ctrl+C in this application.
                    GenerateConsoleCtrlEvent(0, 0);
                    FreeConsole();
                    process.WaitForExit((int)StopTimeout.TotalMilliseconds);
                }
                finally
                {
                    SetConsoleCtrlHandler(IntPtr.Zero, false);
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeConsole();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleCtrlHandler(IntPtr handlerRoutine, bool add);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GenerateConsoleCtrlEvent(uint dwCtrlEvent, uint dwProcessGroupId);
    }
}
