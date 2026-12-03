using System;
using System.Linq;
using System.Reflection;
using MiHomeLib.MiioDevices;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class SyncApiAbsentTests
{
    [Fact]
    public void Public_Methods_Have_No_Synchronous_Async_Pairs()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var failures = typeof(MiioDevice).Assembly.GetExportedTypes().SelectMany(type =>
        {
            var methods = type.GetMethods(flags);
            return methods.Where(method => !method.IsSpecialName && method.Name is not ("Dispose" or "ToString")
                && methods.Any(candidate => candidate.Name == method.Name + "Async" && candidate.IsStatic == method.IsStatic))
                .Select(method => $"{type.FullName}.{method}");
        });

        Assert.Empty(failures);
    }
}
