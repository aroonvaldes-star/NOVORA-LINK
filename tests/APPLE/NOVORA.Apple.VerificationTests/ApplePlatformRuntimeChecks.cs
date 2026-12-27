using NOVORA.Linux;
using NOVORA.Linux.VisionEngine;
using NOVORA.Streaming;
using NOVORA.Tests.Common;

namespace NOVORA.Apple.VerificationTests;

internal static class ApplePlatformRuntimeChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("ApplePlatform", "PlatformRuntime binds to NOVORA-LINK.macOS assembly and avares URI", () =>
        {
            Assert.Equal("NOVORA-LINK.macOS", PlatformRuntime.AssemblyName);
            Assert.Equal(
                "avares://novora-link.macos/WindowsVisualStyles.axaml",
                PlatformRuntime.AvaresUri("WindowsVisualStyles.axaml").ToString());
            Assert.Equal(
                "avares://novora-link.macos/Assets/novora.ico",
                PlatformRuntime.AvaresUri("/Assets/novora.ico").ToString());
        });

        runner.Add("ApplePlatform", "PlatformRuntime paths, recording folder, and private Unix modes match host contract", () =>
        {
            if (OperatingSystem.IsMacOS())
            {
                Assert.True(PlatformRuntime.IsMacOS);
                Assert.Equal("macOS", PlatformRuntime.PlatformName);
                Assert.Equal("Movies", PlatformRuntime.DefaultRecordingFolderName);

                string? prevConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                string? prevData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                string? prevState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
                try
                {
                    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", null);
                    Environment.SetEnvironmentVariable("XDG_DATA_HOME", null);
                    Environment.SetEnvironmentVariable("XDG_STATE_HOME", null);

                    Assert.Contains(Path.Combine("Library", "Application Support", "NOVORA-LINK"), PlatformRuntime.GetConfigDirectory());
                    Assert.Contains(Path.Combine("Library", "Application Support", "NOVORA-LINK", "Data"), PlatformRuntime.GetDataDirectory());
                    Assert.Contains(Path.Combine("Library", "Logs", "NOVORA-LINK"), PlatformRuntime.GetStateDirectory());
                    Assert.Contains(
                        Path.Combine("Library", "Application Support", "NOVORA-LINK", "streaming.json"),
                        NLStreamSettingsStore.GetDefaultPath());
                }
                finally
                {
                    Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", prevConfig);
                    Environment.SetEnvironmentVariable("XDG_DATA_HOME", prevData);
                    Environment.SetEnvironmentVariable("XDG_STATE_HOME", prevState);
                }
            }
            else
            {
                Assert.False(PlatformRuntime.IsMacOS);
                Assert.Equal("Linux", PlatformRuntime.PlatformName);
                Assert.Contains(
                    Path.Combine("novora-link-linux", "streaming.json"),
                    NLStreamSettingsStore.GetDefaultPath());
            }

            Assert.Equal("novora_phone_mic", LinuxVirtualMicrophone.SourceName);
            Assert.Equal("NOVORA_Microfono_Telefono", LinuxVirtualMicrophone.DeviceDescription);
            if (!OperatingSystem.IsLinux())
            {
                using LinuxVirtualMicrophone? virtualMic = LinuxVirtualMicrophone.TryCreate();
                Assert.Null(virtualMic, "LinuxVirtualMicrophone.TryCreate() must return null on macOS and non-Linux hosts.");
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "novora-apple-perm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                PlatformRuntime.ApplyPrivateDirectoryPermissions(tempDir);
                if (!OperatingSystem.IsWindows())
                {
                    Assert.Equal(
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                        File.GetUnixFileMode(tempDir));
                }

                string file = Path.Combine(tempDir, "key.dat");
                File.WriteAllText(file, "ok");
                PlatformRuntime.ApplyPrivateFilePermissions(file);
                if (!OperatingSystem.IsWindows())
                {
                    Assert.Equal(
                        UnixFileMode.UserRead | UnixFileMode.UserWrite,
                        File.GetUnixFileMode(file));
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });
    }
}
