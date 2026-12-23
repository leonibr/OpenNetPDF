using System.Runtime.InteropServices;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class LegacyPlatformZlibHostTests
{
    [Theory]
    [InlineData("10.0.12", Architecture.X64, true, false, "win-x64", true)]
    [InlineData("10.0.12", Architecture.X64, true, false, "", true)]
    [InlineData("10.0.12", Architecture.X64, true, false, "unknown", true)]
    [InlineData("10.0.12", Architecture.X64, true, false, "linux-musl-x64", true)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-x64", true)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-musl-x64", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-arm64", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "ubuntu.24.04-x64", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-X64", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "Linux-x64", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-x64-extra", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "linux-x64 ", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "", false)]
    [InlineData("10.0.12", Architecture.X64, false, true, "unknown", false)]
    [InlineData("10.0.12", Architecture.X64, false, false, "osx-x64", false)]
    [InlineData("10.0.12", Architecture.X64, false, false, "linux-x64", false)]
    [InlineData("10.0.12", Architecture.X86, false, true, "linux-x64", false)]
    [InlineData("10.0.12", Architecture.Arm, false, true, "linux-x64", false)]
    [InlineData("10.0.12", Architecture.Arm64, false, true, "linux-x64", false)]
    [InlineData("10.0.12", Architecture.Wasm, false, true, "linux-x64", false)]
    [InlineData("10.0.12", (Architecture)999, false, true, "linux-x64", false)]
    [InlineData("10.0.12", Architecture.X86, true, false, "win-x64", false)]
    [InlineData("10.0.12", Architecture.Arm64, true, false, "win-x64", false)]
    [InlineData("9.0.12", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.1.12", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0.11", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0.13", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("11.0.12", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0.12.0", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0.12.1", Architecture.X64, false, true, "linux-x64", false)]
    [InlineData("10.0.13", Architecture.X64, true, false, "win-x64", false)]
    [InlineData("10.0.12.0", Architecture.X64, true, false, "win-x64", false)]
    public void UnconvertedPlatformCodecRetainsItsSelectedRuntimeAndHostIdentities(string version,
        Architecture architecture, bool isWindows, bool isLinux, string rid, bool expected)
        => Assert.Equal(expected, LegacyPlatformZlibHost.Supports(new Version(version), architecture, isWindows, isLinux, rid));
}
