using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using MiHomeLib.MiioDevices;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class SyncApiObsoleteTests
{
    [Fact]
    public void Public_Synchronous_Methods_With_An_Async_Pair_Are_Obsolete()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        var failures = typeof(MiioDevice).Assembly.GetExportedTypes().SelectMany(type =>
        {
            var methods = type.GetMethods(flags);
            return methods.Where(method => !method.IsSpecialName && method.Name is not ("Dispose" or "ToString")
                && methods.Any(candidate => candidate.Name == method.Name + "Async" && candidate.IsStatic == method.IsStatic
                    && ParameterTypes(candidate).SequenceEqual(ParameterTypes(method)))
                && method.GetCustomAttribute<ObsoleteAttribute>()?.DiagnosticId != "MIHOME0001")
                .Select(method => $"{type.FullName}.{method}");
        });

        Assert.Empty(failures);
    }

    private static Type[] ParameterTypes(MethodInfo method) => method.GetParameters()
        .Select(parameter => parameter.ParameterType)
        .Where(type => type != typeof(CancellationToken)).ToArray();
}
