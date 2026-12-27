using System.Text.Json;
using NOVORA.ExInEngine;
using NOVORA.Integration;
using NOVORA.Tests.Common;

namespace NOVORA.Windows.Core.Tests;

internal static class ExInEngineChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("ExInEngine", "HID protocol builds valid register and fast-path report JSON payloads", () =>
        {
            byte[] descriptor = [0x05, 0x01, 0x09, 0x05, 0xA1, 0x01, 0xC0];
            string registerJson = ExInHidProtocol.Register(1, "NOVORA Gamepad", 0x045E, 0x028E, descriptor);
            using (JsonDocument doc = JsonDocument.Parse(registerJson))
            {
                Assert.Equal("register", doc.RootElement.GetProperty("command").GetString());
                Assert.Equal(1, doc.RootElement.GetProperty("id").GetInt32());
                Assert.Equal("usb", doc.RootElement.GetProperty("bus").GetString());
                Assert.Equal(descriptor.Length, doc.RootElement.GetProperty("descriptor").GetArrayLength());
            }

            byte[] report = [0x01, 0x7F, 0x80, 0xFF];
            string reportJson = ExInHidProtocol.Report(1, report);
            Assert.Equal("{\"id\":1,\"command\":\"report\",\"report\":[1,127,128,255]}", reportJson);

            Assert.Throws<ArgumentOutOfRangeException>(() => ExInHidProtocol.Register(1, "Bad", 1, 1, []));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInHidProtocol.Report(1, []));
        });

        runner.Add("ExInEngine", "Game trigger sensitivity validates bounds and scales LT/RT linearly with clamping", () =>
        {
            ExInGameTriggerSensitivity.ValidateVE(0.25);
            ExInGameTriggerSensitivity.ValidateVE(1.00);
            ExInGameTriggerSensitivity.ValidateVE(2.00);
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameTriggerSensitivity.ValidateVE(0.10));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameTriggerSensitivity.ValidateVE(2.50));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameTriggerSensitivity.ValidateVE(double.NaN));

            var state = new ExInState(100, -100, 0, 0, LeftTrigger: 16384, RightTrigger: 25000, Buttons: ExInButtons.South);
            ExInState identity = ExInGameTriggerSensitivity.ScaleVE(state, 1.0);
            Assert.Equal(state, identity);

            ExInState hairTrigger = ExInGameTriggerSensitivity.ScaleVE(state, 2.0);
            Assert.Equal(short.MaxValue, hairTrigger.LeftTrigger);
            Assert.Equal(short.MaxValue, hairTrigger.RightTrigger);
            Assert.Equal(state.LeftX, hairTrigger.LeftX);
            Assert.Equal(state.Buttons, hairTrigger.Buttons);

            ExInState softTrigger = ExInGameTriggerSensitivity.ScaleVE(state, 0.5);
            Assert.Equal((short)8192, softTrigger.LeftTrigger);
            Assert.Equal((short)12500, softTrigger.RightTrigger);
        });

        runner.Add("ExInEngine", "HID descriptors and reports serialize neutral and active gamepad states", () =>
        {
            Assert.True(ExInDescriptor.GetVE().Length > 20);
            Assert.True(ExInMouseDescriptor.GetVE().Length > 20);

            byte[] neutral = ExInReport.BuildVE(default);
            byte[] pressed = ExInReport.BuildVE(new ExInState(short.MaxValue, short.MinValue, 0, 0, short.MaxValue, 0, ExInButtons.South | ExInButtons.Start));
            Assert.Equal(neutral.Length, pressed.Length);
            Assert.False(neutral.SequenceEqual(pressed), "Active gamepad report must differ from neutral report.");

            byte[] mouseMove = ExInMouseReport.BuildVE(new ExInPointerReport(12, -8, 1, 0, 1, ExInUiAction.None));
            Assert.Equal(ExInMouseReport.ReportSizeVE, mouseMove.Length);
        });

        runner.Add("ExInEngine", "Pointer sensitivity validates UI bounds and rejects non-finite or out-of-range values", () =>
        {
            Assert.Equal(0.05, ExInPointerSensitivity.MinimumVE);
            Assert.Equal(0.40, ExInPointerSensitivity.MaximumVE);
            Assert.Equal(0.20, ExInPointerSensitivity.DefaultVE);

            ExInPointerSensitivity.ValidateVE(ExInPointerSensitivity.MinimumVE);
            ExInPointerSensitivity.ValidateVE(ExInPointerSensitivity.DefaultVE);
            ExInPointerSensitivity.ValidateVE(ExInPointerSensitivity.MaximumVE);

            Assert.Throws<ArgumentOutOfRangeException>(() => ExInPointerSensitivity.ValidateVE(0.049));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInPointerSensitivity.ValidateVE(0.401));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInPointerSensitivity.ValidateVE(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInPointerSensitivity.ValidateVE(double.PositiveInfinity));
        });

        runner.Add("ExInEngine", "Game stick sensitivity validates bounds and scales stick axes with clamping", () =>
        {
            ExInGameStickSensitivity.ValidateVE(0.25);
            ExInGameStickSensitivity.ValidateVE(1.00);
            ExInGameStickSensitivity.ValidateVE(1.50);
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameStickSensitivity.ValidateVE(0.24));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameStickSensitivity.ValidateVE(1.51));
            Assert.Throws<ArgumentOutOfRangeException>(() => ExInGameStickSensitivity.ValidateVE(double.NaN));

            var state = new ExInState(25000, -25000, 10000, -10000, LeftTrigger: 12345, RightTrigger: 23456, Buttons: ExInButtons.North);
            Assert.Equal(state, ExInGameStickSensitivity.ScaleVE(state, 1.0));

            ExInState boosted = ExInGameStickSensitivity.ScaleVE(state, 1.5);
            Assert.Equal(short.MaxValue, boosted.LeftX);
            Assert.Equal(short.MinValue, boosted.LeftY);
            Assert.Equal((short)15000, boosted.RightX);
            Assert.Equal((short)-15000, boosted.RightY);
            Assert.Equal(state.LeftTrigger, boosted.LeftTrigger);
            Assert.Equal(state.RightTrigger, boosted.RightTrigger);
            Assert.Equal(state.Buttons, boosted.Buttons);

            ExInState damped = ExInGameStickSensitivity.ScaleVE(state, 0.5);
            Assert.Equal((short)12500, damped.LeftX);
            Assert.Equal((short)-12500, damped.LeftY);
            Assert.Equal((short)5000, damped.RightX);
            Assert.Equal((short)-5000, damped.RightY);
        });

        runner.Add("ExInEngine", "Pointer translator handles deadzones, button edges, axes, and touchpad gestures", () =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new ExInPointerTranslator(-0.01));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ExInPointerTranslator(0.50));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ExInPointerTranslator(double.NaN));

            var translator = new ExInPointerTranslator(deadzone: 0.25);
            Assert.Equal(ExInPointerSensitivity.DefaultVE, translator.SensitivityVE);
            translator.SetSensitivityVE(0.30);
            Assert.Equal(0.30, translator.SensitivityVE);
            Assert.Throws<ArgumentOutOfRangeException>(() => translator.SetSensitivityVE(0.50));

            // Inside 25% deadzone -> zero motion when uncalibrated, non-zero when inputAlreadyCalibrated
            var smallStick = new ExInState(7000, -7000, 0, 0, 0, 0, ExInButtons.None);
            ExInPointerReport deadzoned = translator.FromXboxVE(smallStick, inputAlreadyCalibrated: false);
            Assert.Equal((sbyte)0, deadzoned.X);
            Assert.Equal((sbyte)0, deadzoned.Y);

            ExInPointerReport calibrated = translator.FromXboxVE(smallStick, inputAlreadyCalibrated: true);
            Assert.True(calibrated.X > 0, "Calibrated small stick movement must not be zeroed by translator deadzone.");
            Assert.True(calibrated.Y < 0, "Calibrated negative Y movement must remain negative.");

            // Edge-triggered UI actions and wheel mapping
            var upAndClick = new ExInState(short.MaxValue, 0, 12000, 12000, 0, 0, ExInButtons.DPadUp | ExInButtons.South);
            ExInPointerReport firstPress = translator.FromXboxVE(upAndClick);
            Assert.Equal(ExInUiAction.Up, firstPress.Action);
            Assert.Equal((byte)1, firstPress.Buttons);
            Assert.True(firstPress.X > 0);
            Assert.True(firstPress.Wheel <= 0);
            Assert.True(firstPress.HorizontalWheel >= 0);

            ExInPointerReport held = translator.FromXboxVE(upAndClick);
            Assert.Equal(ExInUiAction.None, held.Action, "Held button must not re-trigger UI action.");
            Assert.Equal((byte)1, held.Buttons);

            translator.PrimeButtonsVE(ExInButtons.East);
            ExInPointerReport primed = translator.FromXboxVE(new ExInState(0, 0, 0, 0, 0, 0, ExInButtons.East));
            Assert.Equal(ExInUiAction.None, primed.Action, "Primed buttons must suppress initial edge.");

            ExInPointerReport axesOnly = translator.FromAxesVE(new ExInState(20000, 0, 0, 0, 0, 0, ExInButtons.DPadDown | ExInButtons.South));
            Assert.Equal(ExInUiAction.None, axesOnly.Action);
            Assert.Equal((byte)1, axesOnly.Buttons);
            Assert.True(axesOnly.X > 0);

            // Touchpad single-finger move and two-finger scroll
            ExInPointerReport down1 = translator.TouchDownVE(0, 1, 0.50f, 0.50f, physicalClick: false);
            Assert.Equal((sbyte)0, down1.X);
            ExInPointerReport move1 = translator.TouchMotionVE(0, 1, 0.55f, 0.45f, physicalClick: true);
            Assert.True(move1.X > 0);
            Assert.True(move1.Y < 0);
            Assert.Equal((byte)1, move1.Buttons);

            translator.TouchDownVE(0, 2, 0.50f, 0.50f, physicalClick: false);
            ExInPointerReport scroll = translator.TouchMotionVE(0, 2, 0.50f, 0.70f, physicalClick: false);
            Assert.Equal((sbyte)0, scroll.X);
            Assert.Equal((sbyte)0, scroll.Y);
            Assert.True(scroll.Wheel < 0, "Two-finger downward drag must produce inverted vertical wheel scroll.");

            translator.TouchUpVE(0, 2, physicalClick: false);
            translator.TouchUpVE(0, 1, physicalClick: false);

            Assert.Throws<InvalidOperationException>(() => translator.TouchUpVE(0, 1, physicalClick: false));
            Assert.Throws<ArgumentOutOfRangeException>(() => translator.TouchDownVE(0, 1, 1.5f, 0.5f, physicalClick: false));
        });

        runner.Add("ExInEngine", "Calibration profile validates travel bounds and normalizes asymmetric sticks and triggers", () =>
        {
            var center = new ExInState(1000, -1000, 0, 0, LeftTrigger: 500, RightTrigger: 0, Buttons: ExInButtons.None);
            var min = new ExInState(-30000, -30000, -30000, -30000, LeftTrigger: 500, RightTrigger: 0, Buttons: ExInButtons.None);
            var max = new ExInState(31000, 31000, 31000, 31000, LeftTrigger: 30500, RightTrigger: 32000, Buttons: ExInButtons.None);
            ExInCalibrationProfile profile = ExInCalibrationProfile.CreateVE("xbox-pad-1", center, min, max);

            Assert.True(profile.IsValidVE("xbox-pad-1"));
            Assert.False(profile.IsValidVE("other-pad"));
            Assert.False((profile with { SchemaVersion = 99 }).IsValidVE("xbox-pad-1"));
            Assert.False((profile with { Deadzone = new ExInAxisDeadzone(0.50, 0.05, 0.05, 0.05) }).IsValidVE("xbox-pad-1"));
            Assert.False((profile with { Maximum = max with { LeftX = 5000 } }).IsValidVE("xbox-pad-1"));

            // Center and deadzone values map to 0; buttons preserved
            ExInState atCenter = profile.CorrectVE(new ExInState(1000, -1000, 500, -500, LeftTrigger: 500, RightTrigger: 0, Buttons: ExInButtons.West));
            Assert.Equal((short)0, atCenter.LeftX);
            Assert.Equal((short)0, atCenter.LeftY);
            Assert.Equal((short)0, atCenter.RightX);
            Assert.Equal((short)0, atCenter.RightY);
            Assert.Equal((short)0, atCenter.LeftTrigger);
            Assert.Equal((short)0, atCenter.RightTrigger);
            Assert.Equal(ExInButtons.West, atCenter.Buttons);

            // Full extremes saturate cleanly
            ExInState extremes = profile.CorrectVE(new ExInState(31000, -30000, -30000, 31000, LeftTrigger: 30500, RightTrigger: 32000, Buttons: ExInButtons.None));
            Assert.Equal(short.MaxValue, extremes.LeftX);
            Assert.Equal(short.MinValue, extremes.LeftY);
            Assert.Equal(short.MinValue, extremes.RightX);
            Assert.Equal(short.MaxValue, extremes.RightY);
            Assert.Equal(short.MaxValue, extremes.LeftTrigger);
            Assert.Equal(short.MaxValue, extremes.RightTrigger);

            // Damaged minimum >= maximum must not throw or divide by zero
            var damaged = ExInCalibrationProfile.CreateVE(
                "damaged",
                default,
                new ExInState(1000, 1000, 1000, 1000, LeftTrigger: 5000, RightTrigger: 5000, Buttons: ExInButtons.None),
                new ExInState(1000, 500, 1000, 500, LeftTrigger: 1000, RightTrigger: 1000, Buttons: ExInButtons.None));
            Assert.False(damaged.IsValidVE("damaged"));
            ExInState safe = damaged.CorrectVE(new ExInState(1234, -567, 0, 0, LeftTrigger: 2000, RightTrigger: 3000, Buttons: ExInButtons.None));
            Assert.Equal((short)1234, safe.LeftX);
            Assert.Equal((short)0, safe.LeftTrigger);
            Assert.Equal((short)0, safe.RightTrigger);
        });
    }
}
