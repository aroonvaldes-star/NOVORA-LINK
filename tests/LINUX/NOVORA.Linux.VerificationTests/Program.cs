using NOVORA.Tests.Common;
using NOVORA.Linux.VerificationTests;

var runner = new VerificationRunner("LINUX");
LinuxPlatformAndControlChecks.Register(runner);
LinuxVisionChecks.Register(runner);
LinuxFilesAndLinkChecks.Register(runner);
LinuxExInAndParityChecks.Register(runner);
LinuxNativeSmokeChecks.Register(runner);

return await runner.RunAsync(args);
