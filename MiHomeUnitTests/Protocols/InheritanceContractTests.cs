using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway;
using Xunit;

namespace MiHomeUnitTests.Protocols;

public sealed class InheritanceContractTests
{
    private const BindingFlags Declared =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [Fact]
    public void Only_MiotGenericDevice_Is_Open_For_Inheritance()
    {
        var failures = new List<string>();
        foreach (var type in typeof(MiotGenericDevice).Assembly.GetExportedTypes().Where(type => type.IsClass))
        {
            if (type == typeof(MiotGenericDevice)) continue;
            if (type.IsSealed) continue;
            var inheritable = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(constructor => constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly)
                .Select(constructor => $"{type.FullName}.{constructor}")
                .ToArray();
            if (inheritable.Length > 0) failures.AddRange(inheritable);
        }

        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(typeof(GatewaySubDeviceBase))]
    [InlineData(typeof(ProtocolMappedDeviceBase))]
    [InlineData(typeof(LumiBatteryDeviceBase))]
    [InlineData(typeof(MotionSensorBase))]
    [InlineData(typeof(WindowDoorSensorBase))]
    [InlineData(typeof(AqaraOppleWirelessSwitch))]
    [InlineData(typeof(MqttGatewayBase))]
    [InlineData(typeof(MultimodeGateway2Base))]
    [InlineData(typeof(MiioDevice))]
    public void Closed_base_classes_expose_no_protected_members(Type type)
    {
        var exposed = type.GetMembers(Declared)
            .Where(member => member switch
            {
                MethodBase method => method.IsFamily || method.IsFamilyOrAssembly,
                FieldInfo field => field.IsFamily || field.IsFamilyOrAssembly,
                PropertyInfo property => property.GetAccessors(nonPublic: true).Any(accessor => accessor.IsFamily || accessor.IsFamilyOrAssembly),
                EventInfo @event => (@event.AddMethod?.IsFamily ?? false) || (@event.RemoveMethod?.IsFamily ?? false),
                _ => false,
            })
            .Select(member => $"{type.FullName}.{member.Name}")
            .ToArray();

        Assert.Empty(exposed);
    }

    [Fact]
    public void Custom_devices_see_only_the_documented_MIoT_extension_point()
    {
        var protectedMembers = typeof(MiotGenericDevice).GetMembers(Declared)
            .Where(member => member switch
            {
                MethodBase method => method.IsFamily || method.IsFamilyOrAssembly,
                _ => false,
            })
            .ToList();

        var actual = protectedMembers
            .Select(member => member is ConstructorInfo ? ".ctor" : member.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            new[] { ".ctor", "CallActionAsync", "GetPropertyAsync", "GetPropertyAsync", "SetPropertyAsync", "get_Logger" }
                .OrderBy(name => name, StringComparer.Ordinal),
            actual);

        var constructor = typeof(MiotGenericDevice).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)
            .Single(candidate => candidate.IsFamily || candidate.IsFamilyOrAssembly);
        Assert.Equal(new[] { typeof(MiioDeviceOptions) }, constructor.GetParameters().Select(parameter => parameter.ParameterType));
    }
}
