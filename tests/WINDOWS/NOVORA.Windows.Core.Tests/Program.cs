using NOVORA.Tests.Common;
using NOVORA.Windows.Core.Tests;

var runner = new VerificationRunner("WINDOWS Core");
ControlAndPolicyChecks.Register(runner);
FileProtocolAndStorageChecks.Register(runner);
ExInEngineChecks.Register(runner);
LinkEngineChecks.Register(runner);
VisionAndStreamingChecks.Register(runner);

return await runner.RunAsync(args);
