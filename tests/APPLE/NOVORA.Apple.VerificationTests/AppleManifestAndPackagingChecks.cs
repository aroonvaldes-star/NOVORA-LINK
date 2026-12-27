using System.Text;
using System.Xml.Linq;
using NOVORA.Tests.Common;

namespace NOVORA.Apple.VerificationTests;

internal static class AppleManifestAndPackagingChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("AppleManifest", "Info.plist matches NOVORA.Apple.csproj version, bundle identity, and TCC keys", () =>
        {
            string repoRoot = FindRepoRoot();
            string appleDir = Path.Combine(repoRoot, "src", "APPLE");
            string csprojPath = Path.Combine(appleDir, "NOVORA.Apple.csproj");
            string plistPath = Path.Combine(appleDir, "Info.plist");

            Assert.True(File.Exists(csprojPath), $"Missing {csprojPath}");
            Assert.True(File.Exists(plistPath), $"Missing {plistPath}");

            XDocument csproj = XDocument.Load(csprojPath);
            string? csprojVersion = csproj.Descendants("Version").FirstOrDefault()?.Value.Trim();
            string? assemblyName = csproj.Descendants("AssemblyName").FirstOrDefault()?.Value.Trim();
            string? rids = csproj.Descendants("RuntimeIdentifiers").FirstOrDefault()?.Value.Trim();

            Assert.False(string.IsNullOrWhiteSpace(csprojVersion), "NOVORA.Apple.csproj must declare <Version>.");
            Assert.Equal("NOVORA-LINK.macOS", assemblyName);
            Assert.Contains("osx-arm64", rids);
            Assert.Contains("osx-x64", rids);

            Dictionary<string, string> plist = ParsePlistDict(plistPath);
            Assert.Equal("com.novora.link", plist["CFBundleIdentifier"]);
            Assert.Equal("NOVORA-LINK.macOS", plist["CFBundleExecutable"]);
            Assert.Equal("novora.icns", plist["CFBundleIconFile"]);
            Assert.Equal(csprojVersion!, plist["CFBundleVersion"]);
            Assert.Equal(csprojVersion!, plist["CFBundleShortVersionString"]);
            Assert.Equal("true", plist["NSHighResolutionCapable"]);
            Assert.False(string.IsNullOrWhiteSpace(plist["LSMinimumSystemVersion"]));
            Assert.False(string.IsNullOrWhiteSpace(plist["NSLocalNetworkUsageDescription"]));
        });

        runner.Add("AppleManifest", "macOS app icon (.icns) and packaging scripts exist with valid header", () =>
        {
            string repoRoot = FindRepoRoot();
            string icnsPath = Path.Combine(repoRoot, "src", "APPLE", "novora.icns");
            Assert.True(File.Exists(icnsPath), $"Missing macOS icon at {icnsPath}");

            byte[] header = new byte[4];
            using (FileStream stream = File.OpenRead(icnsPath))
            {
                int read = stream.Read(header, 0, header.Length);
                Assert.Equal(4, read);
            }
            Assert.Equal("icns", Encoding.ASCII.GetString(header), "novora.icns must begin with Apple ICNS magic bytes.");

            string macPackager = Path.Combine(repoRoot, "scripts", "packaging", "build-macos.sh");
            Assert.True(File.Exists(macPackager), $"Missing macOS packaging script at {macPackager}");
        });
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            if (File.Exists(Path.Combine(dir, "NOVORA.sln")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("Could not locate NOVORA repository root (NOVORA.sln).");
    }

    private static Dictionary<string, string> ParsePlistDict(string path)
    {
        XDocument doc = XDocument.Load(path);
        XElement dict = doc.Root?.Element("dict")
            ?? throw new InvalidDataException("Info.plist does not contain a root <dict>.");
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        XElement[] elements = dict.Elements().ToArray();
        for (int i = 0; i + 1 < elements.Length; i += 2)
        {
            if (elements[i].Name.LocalName != "key")
                continue;
            string key = elements[i].Value.Trim();
            XElement val = elements[i + 1];
            result[key] = val.Name.LocalName switch
            {
                "true" => "true",
                "false" => "false",
                _ => val.Value.Trim()
            };
        }
        return result;
    }
}
