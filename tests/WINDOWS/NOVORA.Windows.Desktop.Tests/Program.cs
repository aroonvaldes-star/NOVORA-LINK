using NOVORA.Tests.Common;
using NOVORA.Windows.Desktop.Tests;

var runner = new VerificationRunner("WINDOWS Desktop");
WindowsDesktopIntegrationChecks.Register(runner);

return await runner.RunAsync(args);
