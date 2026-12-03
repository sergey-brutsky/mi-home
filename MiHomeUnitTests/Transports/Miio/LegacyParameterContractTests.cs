using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.MiioDevices;
using MiHomeUnitTests.Infrastructure;
using Xunit;

namespace MiHomeUnitTests.Transports.Miio;

public class LegacyParameterContractTests : MiioDeviceTestBase
{
    private enum Example { Valid = 1 }
    private sealed class Probe(IMiioTransport transport) : MiotGenericDevice("test", transport)
    {
        public Task SetAsync(object value) => SetMiotPropertyAsync(2, 3, value);
        public Task ActionAsync(object[] args) => CallMiotActionAsync(2, 1, CancellationToken.None, args);
    }

    [Fact]
    public async Task External_Subclasses_Send_Structured_Parameter_Values()
    {
        // 4.0 serializes MIoT parameters through MiioParameters.ToNode: primitives, strings, enums,
        // JsonNode, arrays and dictionaries of those are supported; arbitrary objects are not.
        SetupMiioInfo();
        SetupSetProperties();
        // 4.0 defers the miIO.info request: the constructor no longer performs it.
        using var probe = new Probe(_miioTransport.Object);
        await probe.GetInfoAsync();
        await probe.SetAsync(new Dictionary<string, object> { ["customValue"] = 7 });
        VerifyMethodWithId("set_properties", 2, new { did = "set-2-3", siid = 2, piid = 3, value = new { customValue = 7 } });
    }

    [Fact]
    public async Task External_Subclasses_Cannot_Send_Arbitrary_Objects()
    {
        SetupMiioInfo();
        SetupSetProperties();
        using var probe = new Probe(_miioTransport.Object);
        await probe.GetInfoAsync();
        Func<Task> set = () => probe.SetAsync(new { CustomValue = 7 });
        await set.Should().ThrowAsync<NotSupportedException>();
    }

    [Fact]
    public async Task External_Subclass_Property_Still_Rejects_An_Undefined_Enum()
    {
        SetupMiioInfo();
        using var probe = new Probe(_miioTransport.Object);
        await probe.GetInfoAsync();
        Func<Task> set = () => probe.SetAsync((Example)999);
        await set.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task External_Subclass_Action_Preserves_Structured_And_Null_Arguments(bool nullArguments)
    {
        SetupMiioInfo();
        SetupCallAction();
        using var probe = new Probe(_miioTransport.Object);
        await probe.GetInfoAsync();
        object[] args = nullArguments ? null : [new Dictionary<string, object> { ["customValue"] = 7 }];
        await probe.ActionAsync(args);
        var expected = new { id = 2, method = "action", @params = new { did = "call-2-1", siid = 2, aiid = 1, @in = args } };
        _miioTransport.Verify(x => x.SendMessageAsync(System.Text.Json.JsonSerializer.Serialize(expected,
            new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase })), Moq.Times.Once);
    }
}
