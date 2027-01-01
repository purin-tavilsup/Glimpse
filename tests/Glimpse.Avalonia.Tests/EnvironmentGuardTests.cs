using Glimpse.Avalonia;
using Xunit;

namespace Glimpse.Avalonia.Tests;

public class EnvironmentGuardTests
{
    [Fact]
    public void EnsureCompatible_WithMatchingVersions_ShouldNotThrow()
    {
        EnvironmentGuard.EnsureCompatible(new Version(11, 3, 0), new Version(EnvironmentGuard.RequiredRuntimeMajor, 0, 0));
    }

    [Theory]
    [InlineData(11, 2)]  // wrong Avalonia minor
    [InlineData(12, 0)]  // wrong Avalonia major
    public void EnsureCompatible_WithWrongAvalonia_ShouldThrow(int aMaj, int aMin)
    {
        Assert.Throws<GlimpseEnvironmentException>(() =>
            EnvironmentGuard.EnsureCompatible(new Version(aMaj, aMin, 0), new Version(EnvironmentGuard.RequiredRuntimeMajor, 0)));
    }

    [Fact]
    public void EnsureCompatible_WithWrongRuntimeMajor_ShouldThrow()
    {
        Assert.Throws<GlimpseEnvironmentException>(() =>
            EnvironmentGuard.EnsureCompatible(new Version(11, 3, 0), new Version(EnvironmentGuard.RequiredRuntimeMajor - 1, 0)));
    }
}
