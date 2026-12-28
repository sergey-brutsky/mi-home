using System;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Gateways.Gateway2;

public sealed class Gateway2CommandArgumentTests : Gateway2TestBase
{
    private const string Key = "0123456789abcdef";

    [Fact]
    public async Task SetDeveloperKey_After_Dispose_Throws_ObjectDisposedException()
    {
        _gateway.Dispose();

        Func<Task> change = () => _gateway.SetDeveloperKeyAsync(Key);

        await change.Should().ThrowExactlyAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task SetDeveloperKey_Waiting_For_The_Lock_During_Dispose_Throws_ObjectDisposedException()
    {
        var response = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _miioTransport.Setup(transport => transport.SendMessageAsync(It.Is<string>(message => message.Contains("set_lumi_dpf_aes_key"))))
            .Returns(response.Task);
        var first = _gateway.SetDeveloperKeyAsync(Key);
        var second = _gateway.SetDeveloperKeyAsync(Key);
        try
        {
            second.IsCompleted.Should().BeFalse();
            _gateway.Dispose();

            Func<Task> wait = () => second.WaitAsync(TimeSpan.FromSeconds(2));
            await wait.Should().ThrowExactlyAsync<ObjectDisposedException>();
        }
        finally
        {
            response.TrySetResult("{\"result\":[\"ok\"]}");
            try { await first.WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception exception) when (exception is ObjectDisposedException or OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task SetDeveloperKey_Canceled_By_The_Caller_Throws_OperationCanceledException()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Func<Task> change = () => _gateway.SetDeveloperKeyAsync(Key, cancellation.Token);

        await change.Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("   ", typeof(ArgumentException))]
    public async Task AddRadioChannel_With_Missing_Url_Throws_Before_Request(string url, Type expected)
    {
        var requests = _miioTransport.Invocations.Count;

        var exception = await Record.ExceptionAsync(() => _gateway.AddRadioChannelAsync(1030, url));

        exception.Should().BeOfType(expected);
        ((ArgumentException)exception).ParamName.Should().Be("channelUrl");
        _miioTransport.Invocations.Count.Should().Be(requests);
    }

    [Theory]
    [InlineData("wait", "seconds")]
    [InlineData("off", "seconds")]
    [InlineData("blinking", "seconds")]
    [InlineData("volume", "volume")]
    public async Task Negative_Arming_Setting_Throws_Before_Request(string setting, string parameter)
    {
        var requests = _miioTransport.Invocations.Count;
        Func<Task> write = setting switch
        {
            "wait" => () => _gateway.SetArmingWaitTimeAsync(-1),
            "off" => () => _gateway.SetArmingOffTimeAsync(-1),
            "blinking" => () => _gateway.SetArmingBlinkingTimeAsync(-1),
            _ => () => _gateway.SetArmingVolumeAsync(-1),
        };

        var exception = (await write.Should().ThrowExactlyAsync<ArgumentOutOfRangeException>()).Which;

        exception.ParamName.Should().Be(parameter);
        exception.ActualValue.Should().Be(-1);
        _miioTransport.Invocations.Count.Should().Be(requests);
    }
}
