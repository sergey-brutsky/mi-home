using System;
using System.Threading.Tasks;
using FluentAssertions;
using MiHomeLib.MiioDevices;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Helpers;

public class LegacyMiioResponseTests
{
    [Theory]
    [InlineData("{\"result\":[]}")]
    [InlineData("{\"result\":[\"on\"]}")]
    [InlineData("{\"result\":[\"on\",null]}")]
    [InlineData("{\"result\":[\"on\",45,100]}")]
    [InlineData("{\"result\":{}}")]
    [InlineData("{\"error\":{\"code\":-1}}")]
    [InlineData("not-json")]
    public async Task Invalid_Property_Responses_Identify_Requested_Properties(string response)
    {
        var transport = new Mock<IMiioTransport>();
        transport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response);
        using var device = new Probe(transport.Object);
        Func<Task> read = () => device.ReadAsync("power", "humidity");

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*power*humidity*");
        // 4.0 has no synchronous twin: the single read goes through SendMessageAsync once
        transport.Verify(value => value.SendMessageAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Valid_Property_Responses_Retain_Order_And_Value_Representation()
    {
        var transport = new Mock<IMiioTransport>();
        const string response = "{\"result\":[\"on\",45,true]}";
        transport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response);
        using var device = new Probe(transport.Object);
        (await device.ReadAsync("power", "humidity", "enabled")).Should().Equal("on", "45", "True");
        (await device.ReadAsync()).Should().HaveCount(3);
    }

    private sealed class Probe(IMiioTransport transport) : MiioDevice(transport)
    {
        public Task<string[]> ReadAsync(params string[] properties) => GetPropsAsync(properties);
    }
}
