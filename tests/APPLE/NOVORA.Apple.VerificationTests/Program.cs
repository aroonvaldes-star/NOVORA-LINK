using NOVORA.Apple.VerificationTests;
using NOVORA.Tests.Common;

var runner = new VerificationRunner("APPLE (macOS)");
AppleManifestAndPackagingChecks.Register(runner);
ApplePlatformRuntimeChecks.Register(runner);
AppleVisionVideoToolboxChecks.Register(runner);
AppleProtocolAndEngineChecks.Register(runner);
AppleNativeSmokeChecks.Register(runner);

return await runner.RunAsync(args);
