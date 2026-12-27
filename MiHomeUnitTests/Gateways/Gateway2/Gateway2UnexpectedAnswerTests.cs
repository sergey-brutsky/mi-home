using System;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2UnexpectedAnswerTests : Gateway2TestBase
{
    private void Answer(string response) =>
        _miioTransport.Setup(x => x.SendMessageAsync(It.IsAny<string>())).ReturnsAsync(response);

    [Theory]
    [InlineData("{\"id\":1,\"error\":{\"code\":-1,\"message\":\"x\"}}")]
    [InlineData("{\"id\":1}")]
    [InlineData("{\"id\":1,\"result\":[]}")]
    [InlineData("{\"id\":1,\"result\":null}")]
    [InlineData("{\"id\":1,\"result\":[null]}")]
    public async Task IsArmingOn_Unexpected_Answer_Throws_InvalidOperationException(string response)
    {
        Answer(response);

        Func<Task> read = () => _gateway.IsArmingOnAsync();

        await read.Should().ThrowExactlyAsync<InvalidOperationException>();
    }

    [Theory]
    [InlineData("{\"id\":1,\"error\":{\"code\":-1,\"message\":\"x\"}}")]
    [InlineData("{\"id\":1}")]
    [InlineData("{\"id\":1,\"result\":[]}")]
    [InlineData("{\"id\":1,\"result\":null}")]
    [InlineData("{\"id\":1,\"result\":[null]}")]
    [InlineData("{\"id\":1,\"result\":[\"\"]}")]
    [InlineData("not json")]
    public async Task GetDeveloperKey_Unexpected_Answer_Throws_InvalidOperationException(string response)
    {
        Answer(response);

        Func<Task> read = () => _gateway.GetDeveloperKeyAsync();

        (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("*development mode*");
    }

    [Theory]
    [InlineData("{\"id\":1,\"result\":{}}")]
    [InlineData("{\"id\":1,\"result\":{\"chs\":5}}")]
    [InlineData("{\"id\":1,\"result\":[]}")]
    [InlineData("{\"id\":1,\"result\":{\"chs\":[{\"id\":\"x\"}]}}")]
    public async Task GetRadioChannels_Unexpected_Answer_Throws_InvalidOperationException(string response)
    {
        Answer(response);

        Func<Task> read = () => _gateway.GetRadioChannelsAsync();

        (await read.Should().ThrowExactlyAsync<InvalidOperationException>()).WithMessage("Unable to get radio channels*");
    }
}
