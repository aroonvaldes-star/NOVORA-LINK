using System.IO;
using System.Text.Json;
using NOVORA.Control;
using NOVORA.ExInEngine;
using NOVORA.Integration;
using NOVORA.LinkEngine.Recovery;
using NOVORA.Localization;
using NOVORA.Service;
using NOVORA.Tests.Common;
using NOVORA.VisionEngine.Video;

namespace NOVORA.Windows.Desktop.Tests;

internal static class WindowsDesktopIntegrationChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("WindowsDesktop", "Release version parser enforces official vs experimental precedence", () =>
        {
            Assert.False(string.IsNullOrWhiteSpace(NLServiceReleaseVersion.Installed));

            Assert.True(NLServiceReleaseVersion.TryParse("v1.4.0", out Version v140, out bool exp140));
            Assert.False(exp140);
            Assert.Equal("1.4", NLServiceReleaseVersion.PublicLabel(v140));

            Assert.True(NLServiceReleaseVersion.TryParse("1.4 Release", out Version v14Release, out bool exp14Release));
            Assert.False(exp14Release);
            Assert.Equal(new Version(1, 4, 0, 0), v14Release);
            Assert.Equal("1.4", NLServiceReleaseVersion.PublicLabel(v14Release));

            Assert.True(NLServiceReleaseVersion.TryParse("1.4.99-preview", out _, out bool expPreview));
            Assert.True(expPreview);

            Assert.True(NLServiceReleaseVersion.ShouldOffer("1.4.99-preview", "1.4.0"),
                "Official 1.4.0 must supersede experimental 1.4.x.");
            Assert.True(NLServiceReleaseVersion.ShouldOffer("1.4.99-preview", "1.4 Release"),
                "Official '1.4 Release' must supersede experimental 1.4.x.");
            Assert.False(NLServiceReleaseVersion.ShouldOffer("1.4 Release", "1.4.0"),
                "Same effective version must not be re-offered.");
            Assert.False(NLServiceReleaseVersion.ShouldOffer("1.4.0", "1.4.99-preview"),
                "Experimental builds must never be offered over official releases.");
            Assert.True(NLServiceReleaseVersion.ShouldOffer("1.4.0", "1.5.0"));
            Assert.False(NLServiceReleaseVersion.ShouldOffer("1.4.0", "1.4.0"));
        });

        runner.Add("WindowsDesktop", "Settings model preserves defaults and migrates legacy NvidiaProfile", () =>
        {
            string legacyJson = """{"NvidiaProfile":"Competitive","AudioEnabled":true,"Bitrate":"8M","TargetFps":60,"MaxSize":1280}""";
            NLServiceNovoraSettings? loaded = JsonSerializer.Deserialize<NLServiceNovoraSettings>(
                legacyJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            Assert.NotNull(loaded);
            Assert.Equal("Competitive", loaded!.VisionProfile);
            Assert.True(loaded.ExInEnabled);
            Assert.True(loaded.IntegrationFileTransferEnabled);
            Assert.Equal("__default__", loaded.SelectedAudioOutput);
            Assert.Equal(20, loaded.ExInUiMouseSensitivity);
            Assert.Equal(100, loaded.ExInGameTriggerSensitivity);
            Assert.Equal("es", loaded.Language);
        });

        runner.Add("WindowsDesktop", "Localization normalizes codes, switches languages, and translates pairs", () =>
        {
            Assert.Equal("en", NLLocalization.Normalize("en"));
            Assert.Equal("en", NLLocalization.Normalize(" EN "));
            Assert.Equal("es", NLLocalization.Normalize("es"));
            Assert.Equal("es", NLLocalization.Normalize("fr"));
            Assert.Equal("es", NLLocalization.Normalize(null));

            string previous = NLLocalization.CurrentLanguage;
            int changes = 0;
            void OnChanged(object? sender, EventArgs args) => changes++;
            NLLocalization.LanguageChanged += OnChanged;
            try
            {
                NLLocalization.SetLanguage("es");
                changes = 0;
                Assert.Equal("es", NLLocalization.CurrentLanguage);
                Assert.False(NLLocalization.IsEnglish);
                Assert.Equal("Conectar", NLLocalization.T("Conectar", "Connect"));

                NLLocalization.SetLanguage("en");
                Assert.Equal(1, changes);
                Assert.Equal("en", NLLocalization.CurrentLanguage);
                Assert.True(NLLocalization.IsEnglish);
                Assert.Equal("Connect", NLLocalization.T("Conectar", "Connect"));

                NLLocalization.SetLanguage(" EN ");
                Assert.Equal(1, changes, "Setting the same normalized language must not raise LanguageChanged.");
            }
            finally
            {
                NLLocalization.LanguageChanged -= OnChanged;
                NLLocalization.SetLanguage(previous);
            }
        });

        runner.Add("WindowsDesktop", "DPAPI trust store persists identity, authenticates devices, and rejects corruption", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "novora-win-trust-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string fingerprint;
                string deviceId;
                string token;

                using (var store = new NLControlTrustStore(dir))
                {
                    fingerprint = store.Fingerprint;
                    Assert.Equal(64, fingerprint.Length);
                    Assert.True(fingerprint.All(Uri.IsHexDigit));

                    (deviceId, token) = store.Enroll("Pixel Test");
                    Assert.True(store.Contains(deviceId));
                    Assert.True(store.Authenticate(deviceId, token));
                    Assert.False(store.Authenticate(deviceId, new string('0', 64)));

                    store.SetListening("192.168.1.44", enabled: true);
                    Assert.Equal("192.168.1.44", store.LastHost);
                    Assert.True(store.ListenEnabled);
                }

                // Reopen from DPAPI-protected disk store
                using (var reopened = new NLControlTrustStore(dir))
                {
                    Assert.Equal(fingerprint, reopened.Fingerprint, "Identity must persist across restarts.");
                    Assert.True(reopened.Authenticate(deviceId, token));
                    Assert.Equal("192.168.1.44", reopened.LastHost);
                    Assert.True(reopened.ListenEnabled);

                    reopened.Revoke(deviceId);
                    Assert.False(reopened.Authenticate(deviceId, token));
                }

                // Corrupting NLControlTrust.dat must throw instead of silently rotating identity
                File.WriteAllBytes(Path.Combine(dir, NLControlTrustStore.FileName), [0xDE, 0xAD, 0xBE, 0xEF]);
                Assert.Throws<Exception>(() =>
                {
                    using var _ = new NLControlTrustStore(dir);
                });
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        });

        runner.Add("WindowsDesktop", "Desktop assembly exposes aligned Control, ExIn, Link, and Vision contracts", () =>
        {
            Assert.True(NLControlAudioSource.IsValid(NLControlAudioSource.Output));
            Assert.True(NLControlAudioSource.IsValid(NLControlAudioSource.Microphone));
            Assert.False(NLControlAudioSource.IsValid("Unknown"));

            NLAccelerationChoice choice = NLAccelerationProfile.Select("windows", "Intel Iris Xe", "Balanced", NLAccelerationMode.Automatic);
            Assert.Equal("d3d11va", choice.Backend);

            var caps = new VEAccelerationCapabilities(D3D11VA: true, NVDEC: false, IntelQSV: true, NvidiaGpu: false, IntelGpu: true, AmdGpu: false);
            Assert.True(caps.SupportsVE(VEAccelerationBackend.Intel));
            Assert.False(caps.SupportsVE(VEAccelerationBackend.NvidiaNvdec));

            Assert.Equal(TimeSpan.FromSeconds(4), LERecoveryPolicy.DefaultLE.GetReconnectDelayLE(3));
            Assert.True(ExInHidProtocol.Report(1, [0x01, 0x02]).Contains("\"command\":\"report\""));
            ExInGameTriggerSensitivity.ValidateVE(1.5);
        });
    }
}
