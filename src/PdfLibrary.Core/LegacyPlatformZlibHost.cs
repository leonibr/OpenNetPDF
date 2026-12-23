using System.Runtime.InteropServices;

namespace PdfLibrary;

// Eligibility only for the unconverted later-train platform-codec paths.
internal static class LegacyPlatformZlibHost
{
    // The native resource contract covers the selected Microsoft Release runtime.
    // RID identifies the ABI; it cannot authenticate custom/system-zlib builds.
    internal static bool IsSupported => Supports(Environment.Version,
        RuntimeInformation.ProcessArchitecture, OperatingSystem.IsWindows(),
        OperatingSystem.IsLinux(), RuntimeInformation.RuntimeIdentifier);

    internal static bool Supports(Version version, Architecture architecture,
        bool isWindows, bool isLinux, string runtimeIdentifier)
        => architecture == Architecture.X64
            && version.Major == 10 && version.Minor == 0 && version.Build == 12 && version.Revision == -1
            && (isWindows || isLinux && string.Equals(runtimeIdentifier, "linux-x64", StringComparison.Ordinal));
}
