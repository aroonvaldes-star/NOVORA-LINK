using NOVORA.Control;
using NOVORA.ExInEngine;
using NOVORA.Integration;
using NOVORA.Linux.Control;
using NOVORA.Linux.ExIn;
using NOVORA.Localization;
using NOVORA.Streaming;
using NOVORA.Tests.Common;

namespace NOVORA.Linux.VerificationTests;

internal static class LinuxExInAndParityChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("ExInEngine", "LinuxExInSettings persists and clamps pointer, UI mouse, stick, trigger sensitivities, InputMode, and recovers from corrupt JSON via .bak", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-exin-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string path = Path.Combine(tempDir, "exin.json");
                var highOutOfRange = new LinuxExInSettings(
                    Enabled: true,
                    PointerSensitivity: 999,
                    UiMouseSensitivity: 120,
                    GameStickSensitivity: 5,
                    GameTriggerSensitivity: 350,
                    InputMode: "ui",
                    VibrationEnabled: false,
                    VibrationIntensity: 180,
                    PaddleP1: "South",
                    PaddleP2: "East",
                    PaddleP3: "InvalidButton",
                    PaddleP4: "   ");
                highOutOfRange.Save(path);

                LinuxExInSettings clampedHigh = LinuxExInSettings.Load(path);
                Assert.Equal(40, clampedHigh.PointerSensitivity);
                Assert.Equal(40, clampedHigh.UiMouseSensitivity);
                Assert.Equal(25, clampedHigh.GameStickSensitivity);
                Assert.Equal(200, clampedHigh.GameTriggerSensitivity);
                Assert.Equal("Ui", clampedHigh.InputMode);
                Assert.False(clampedHigh.VibrationEnabled);
                Assert.Equal(100, clampedHigh.VibrationIntensity);
                Assert.Equal("South", clampedHigh.PaddleP1);
                Assert.Equal("East", clampedHigh.PaddleP2);
                Assert.Equal("None", clampedHigh.PaddleP3);
                Assert.Equal("None", clampedHigh.PaddleP4);
                ExInPaddleMappings parsedPaddles = clampedHigh.ToPaddleMappings();
                Assert.Equal(ExInButtons.South, parsedPaddles.P1);
                Assert.Equal(ExInButtons.East, parsedPaddles.P2);
                Assert.Equal(ExInButtons.None, parsedPaddles.P3);
                Assert.Equal(ExInButtons.None, parsedPaddles.P4);

                var lowOutOfRange = new LinuxExInSettings(
                    Enabled: true,
                    PointerSensitivity: 1,
                    UiMouseSensitivity: 2,
                    GameStickSensitivity: 200,
                    GameTriggerSensitivity: 10,
                    InputMode: "invalid-mode",
                    VibrationEnabled: true,
                    VibrationIntensity: -25)
                    .WithPaddleMappings(new ExInPaddleMappings(ExInButtons.LeftShoulder, ExInButtons.RightShoulder, ExInButtons.North, ExInButtons.West));
                lowOutOfRange.Save(path);

                LinuxExInSettings clampedLow = LinuxExInSettings.Load(path);
                Assert.Equal(5, clampedLow.PointerSensitivity);
                Assert.Equal(5, clampedLow.UiMouseSensitivity);
                Assert.Equal(150, clampedLow.GameStickSensitivity);
                Assert.Equal(25, clampedLow.GameTriggerSensitivity);
                Assert.Equal("Game", clampedLow.InputMode);
                Assert.True(clampedLow.VibrationEnabled);
                Assert.Equal(0, clampedLow.VibrationIntensity);
                Assert.Equal("LeftShoulder", clampedLow.PaddleP1);
                Assert.Equal("RightShoulder", clampedLow.PaddleP2);
                Assert.Equal("North", clampedLow.PaddleP3);
                Assert.Equal("West", clampedLow.PaddleP4);
                Assert.True(File.Exists(path + ".bak"), "Second save must preserve prior valid settings in .bak.");
                Assert.Equal(0, Directory.GetFiles(tempDir, "*.tmp-*").Length);

                // Corrupt main file: Load must preserve .corrupt and recover valid .bak (InputMode = "Ui", PointerSensitivity = 40)
                File.WriteAllText(path, "{corrupt-json");
                LinuxExInSettings recovered = LinuxExInSettings.Load(path);
                Assert.Equal("Ui", recovered.InputMode);
                Assert.Equal(40, recovered.PointerSensitivity);
                Assert.True(File.Exists(path + ".corrupt"), "Corrupt exin.json must be backed up to .corrupt.");

                // Saving after corruption must not clobber valid .bak with corrupt bytes
                new LinuxExInSettings(Enabled: true, PointerSensitivity: 28, InputMode: "Ui").Save(path);
                Assert.Equal("Ui", LinuxExInSettings.Load(path).InputMode);
                Assert.Equal(28, LinuxExInSettings.Load(path).PointerSensitivity);

                // Legacy JSON without InputMode or with zero sensitivities
                File.WriteAllText(path, """{"Enabled":true,"PointerSensitivity":20,"UiMouseSensitivity":0,"GameStickSensitivity":85,"GameTriggerSensitivity":0}""");
                LinuxExInSettings migrated = LinuxExInSettings.Load(path);
                Assert.Equal(20, migrated.UiMouseSensitivity, "Legacy zero UiMouseSensitivity must default to 20.");
                Assert.Equal(100, migrated.GameTriggerSensitivity, "Legacy missing/zero GameTriggerSensitivity must default to 100.");
                Assert.Equal("Game", migrated.InputMode, "Legacy missing InputMode must default to Game.");
                Assert.True(migrated.VibrationEnabled, "Legacy missing VibrationEnabled must default to true.");
                Assert.Equal(100, migrated.VibrationIntensity, "Legacy missing VibrationIntensity must default to 100.");
                Assert.Equal("None", migrated.PaddleP1);
                Assert.Equal("None", migrated.PaddleP4);

                // Corrupt both main and .bak -> fall back safely to Default
                File.WriteAllText(path, "{bad");
                File.WriteAllText(path + ".bak", "{also-bad");
                LinuxExInSettings fallback = LinuxExInSettings.Load(path);
                Assert.Equal(LinuxExInSettings.Default, fallback);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("ExInEngine", "ExInProfileStore.DeleteCalibrationVE deletes calibration .json while preserving .paddles.json", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-exin-profiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new ExInProfileStore(tempDir);
                const string profileKey = "xbox-elite-1";
                var center = new ExInState(0, 0, 0, 0, 0, 0, ExInButtons.None);
                var min = new ExInState(-30000, -30000, -30000, -30000, 0, 0, ExInButtons.None);
                var max = new ExInState(30000, 30000, 30000, 30000, 30000, 30000, ExInButtons.None);
                ExInCalibrationProfile profile = ExInCalibrationProfile.CreateVE(profileKey, center, min, max);
                var paddles = new ExInPaddleMappings(ExInButtons.South, ExInButtons.East, ExInButtons.West, ExInButtons.North);

                Assert.True(store.TryLoadPaddleMappingsVE(profileKey) is null);
                Assert.True(store.SaveVE(profile));
                Assert.True(store.SavePaddleMappingsVE(profileKey, paddles));
                Assert.True(File.Exists(Path.Combine(tempDir, profileKey + ".json")));
                Assert.True(File.Exists(Path.Combine(tempDir, profileKey + ".paddles.json")));

                store.DeleteCalibrationVE(profileKey);

                Assert.False(File.Exists(Path.Combine(tempDir, profileKey + ".json")));
                Assert.True(File.Exists(Path.Combine(tempDir, profileKey + ".paddles.json")));
                Assert.Equal(paddles, store.TryLoadPaddleMappingsVE(profileKey));
                Assert.Equal(paddles, store.LoadPaddleMappingsVE(profileKey));
                Assert.True(store.LoadVE(profileKey) is null);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Parity", "LinuxTrustStore persists LastHost and ListenEnabled with backward-compatible defaults", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-trust-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                using (var store = new LinuxTrustStore(tempDir))
                {
                    Assert.True(store.LastHost is null);
                    Assert.False(store.ListenEnabled);
                    store.SetListening("192.168.1.42", true);
                    Assert.Equal("192.168.1.42", store.LastHost);
                    Assert.True(store.ListenEnabled);
                }

                using (var reopened = new LinuxTrustStore(tempDir))
                {
                    Assert.Equal("192.168.1.42", reopened.LastHost);
                    Assert.True(reopened.ListenEnabled);
                }

                // Legacy control-trust.json omitting LastHost and ListenEnabled must load with safe defaults
                string trustPath = Path.Combine(tempDir, "control-trust.json");
                using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(trustPath)))
                {
                    string legacyJson = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        Version = doc.RootElement.GetProperty("Version").GetInt32(),
                        Pfx = doc.RootElement.GetProperty("Pfx").GetString(),
                        Entries = Array.Empty<object>()
                    });
                    File.WriteAllText(trustPath, legacyJson);
                }

                using (var legacyLoaded = new LinuxTrustStore(tempDir))
                {
                    Assert.True(legacyLoaded.LastHost is null);
                    Assert.False(legacyLoaded.ListenEnabled);
                }
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Parity", "Linux shares Windows ExIn HID, trigger sensitivity, acceleration, file storage, relay, localization, and streaming contracts", () =>
        {
            string report = ExInHidProtocol.Report(2, [0x00, 0x80, 0xFF]);
            Assert.Equal("{\"id\":2,\"command\":\"report\",\"report\":[0,128,255]}", report);

            var state = new ExInState(0, 0, 0, 0, LeftTrigger: 10000, RightTrigger: 20000, Buttons: ExInButtons.None);
            ExInState scaled = ExInGameTriggerSensitivity.ScaleVE(state, 1.5);
            Assert.Equal((short)15000, scaled.LeftTrigger);
            Assert.Equal((short)30000, scaled.RightTrigger);

            Assert.Equal("cuda", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Nvidia, "linux"));
            Assert.Equal("qsv", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Intel, "linux"));
            Assert.Equal("vaapi", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Amd, "linux"));

            Assert.Equal("Imagenes", NLControlFileStorage.Category("shot.webp"));
            Assert.Equal("auto", new NLStreamSettings().Encoder);

            // Linked NLControlWebSocketStream.IsRelayHost validation
            Assert.True(NLControlWebSocketStream.IsRelayHost(NLControlWebSocketStream.DefaultRelayBaseUrl));
            Assert.True(NLControlWebSocketStream.IsRelayHost("WSS://relay.example.com/ws"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("ws://relay.example.com/ws"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("https://relay.example.com"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("192.168.1.10"));
            Assert.False(NLControlWebSocketStream.IsRelayHost(null));
            Assert.False(NLControlWebSocketStream.IsRelayHost("   "));

            // Linked NLLocalization bilingual support
            Assert.Equal("en", NLLocalization.Normalize("en"));
            Assert.Equal("en", NLLocalization.Normalize(" EN "));
            Assert.Equal("es", NLLocalization.Normalize("es"));
            Assert.Equal("es", NLLocalization.Normalize(null));
            Assert.Equal("es", NLLocalization.Normalize("fr"));

            string previousLanguage = NLLocalization.CurrentLanguage;
            int changeCount = 0;
            EventHandler onLanguageChanged = (_, _) => changeCount++;
            NLLocalization.LanguageChanged += onLanguageChanged;
            try
            {
                NLLocalization.SetLanguage("es");
                changeCount = 0;

                NLLocalization.SetLanguage("en");
                Assert.Equal("en", NLLocalization.CurrentLanguage);
                Assert.True(NLLocalization.IsEnglish);
                Assert.Equal("Connected", NLLocalization.T("Conectado", "Connected"));
                Assert.Equal(1, changeCount);

                NLLocalization.SetLanguage("EN");
                Assert.Equal(1, changeCount);

                NLLocalization.SetLanguage("es");
                Assert.Equal("es", NLLocalization.CurrentLanguage);
                Assert.False(NLLocalization.IsEnglish);
                Assert.Equal("Conectado", NLLocalization.T("Conectado", "Connected"));
                Assert.Equal(2, changeCount);
            }
            finally
            {
                NLLocalization.LanguageChanged -= onLanguageChanged;
                NLLocalization.SetLanguage(previousLanguage);
            }

            // Linked NLStreamSettingsStore atomic persistence without storing secrets
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-stream-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string streamPath = Path.Combine(tempDir, "streaming.json");
                var store = new NLStreamSettingsStore(streamPath);
                Assert.False(store.Exists);

                store.Save(new NLStreamSettings
                {
                    Mode = NLStreamMode.ObsWebSocket,
                    VideoSource = NLStreamVideoSource.VisionEngine,
                    RtmpUrl = "rtmp://live.example/app",
                    RtmpKey = "secret-rtmp-key-do-not-persist",
                    BitrateKbps = 6000,
                    Fps = 60,
                    ObsHost = "127.0.0.1",
                    ObsPort = 4455,
                    ObsPassword = "secret-obs-password-do-not-persist",
                    ObsScene = "Gameplay",
                    Encoder = "libx264",
                    AudioEnabled = true,
                    AudioBitrateKbps = 192
                });

                Assert.True(store.Exists);
                Assert.Equal(0, Directory.GetFiles(tempDir, "*.tmp").Length);

                string rawJson = File.ReadAllText(streamPath);
                Assert.False(rawJson.Contains("secret-rtmp-key-do-not-persist", StringComparison.Ordinal));
                Assert.False(rawJson.Contains("secret-obs-password-do-not-persist", StringComparison.Ordinal));
                Assert.Contains("enc:v1:", rawJson);

                if (!OperatingSystem.IsWindows())
                {
                    Assert.Equal(
                        UnixFileMode.UserRead | UnixFileMode.UserWrite,
                        File.GetUnixFileMode(streamPath));
                }

                NLStreamSettings loaded = store.Load();
                Assert.Equal(NLStreamMode.ObsWebSocket, loaded.Mode);
                Assert.Equal(NLStreamVideoSource.VisionEngine, loaded.VideoSource);
                Assert.Equal("rtmp://live.example/app", loaded.RtmpUrl);
                Assert.Equal(6000, loaded.BitrateKbps);
                Assert.Equal(60, loaded.Fps);
                Assert.Equal("Gameplay", loaded.ObsScene);
                Assert.Equal("libx264", loaded.Encoder);
                Assert.True(loaded.AudioEnabled);
                Assert.Equal(192, loaded.AudioBitrateKbps);
                Assert.Equal("secret-rtmp-key-do-not-persist", loaded.RtmpKey);
                Assert.Equal("secret-obs-password-do-not-persist", loaded.ObsPassword);

                NLStreamSettingsCatalog catalog = store.SaveProfile("YouTube 60fps", loaded);
                Assert.Equal("YouTube 60fps", catalog.ActiveProfileName);
                Assert.True(catalog.Profiles.Any(p => p.Name == "YouTube 60fps"));
                NLStreamSettingsCatalog reloadedCatalog = store.LoadCatalog();
                Assert.Equal("secret-rtmp-key-do-not-persist", reloadedCatalog.Profiles.Single(p => p.Name == "YouTube 60fps").Settings.RtmpKey);
                NLStreamSettingsCatalog afterDelete = store.DeleteProfile("YouTube 60fps");
                Assert.False(afterDelete.Profiles.Any(p => p.Name == "YouTube 60fps"));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });
    }
}
