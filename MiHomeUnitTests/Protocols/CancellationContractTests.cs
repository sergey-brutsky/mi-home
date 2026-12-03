using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class CancellationContractTests
{
    [Fact]
    public void Public_Async_Methods_Have_An_Optional_CancellationToken_As_The_Last_Parameter()
    {
        // DeclaredOnly checks every public method once, on the type that declares it.
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var failures = new List<string>();

        foreach (var type in typeof(MiotGenericDevice).Assembly.GetExportedTypes())
        {
            foreach (var method in type.GetMethods(flags))
            {
                if (method.IsSpecialName) continue;
                if (method.Name == nameof(IAsyncDisposable.DisposeAsync)) continue;
                if (!ReturnsAwaitable(method.ReturnType)) continue;

                var parameters = method.GetParameters();
                var last = parameters.LastOrDefault();
                if (last is null || last.ParameterType != typeof(CancellationToken) || !last.HasDefaultValue)
                    failures.Add($"{type.FullName}.{method.Name}({string.Join(", ", parameters.Select(p => p.ParameterType.Name))})");
            }
        }

        Assert.True(failures.Count == 0,
            "Every public method returning Task, Task<T> or ValueTask must take " +
            "CancellationToken cancellationToken = default as its last parameter:" +
            Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void DiscoverDevicesAsync_Has_A_Single_Declaration()
    {
        var declarations = typeof(MqttGatewayBase)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(method => method.Name == nameof(MqttGatewayBase.DiscoverDevicesAsync))
            .ToArray();

        var method = Assert.Single(declarations);
        var parameters = method.GetParameters();
        Assert.Single(parameters);
        Assert.Equal(typeof(CancellationToken), parameters[0].ParameterType);
        Assert.True(parameters[0].HasDefaultValue);
    }

    private static bool ReturnsAwaitable(Type type) =>
        typeof(Task).IsAssignableFrom(type) ||
        type == typeof(ValueTask) ||
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>);
}
