using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MiHomeLib.MiioDevices;
using MiHomeLib.MiioDevices.Internal;
using Moq;
using Xunit;

namespace MiHomeUnitTests.Devices.Miio;

public sealed class MiioDeviceRequestTests
{
    [Fact]
    public async Task Requests_Use_Incrementing_Ids_And_Expected_Parameter_Shapes()
    {
        var transport = new Mock<IMiioTransport>();
        transport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync("{\"result\":[\"ok\"]}");
        using var device = new ProbeMiioDevice(transport.Object);

        await device.SendRequestAsync("get_prop", new object[] { "power" }, MiioRetryPolicy.DoNotRepeat, CancellationToken.None);
        await device.SendRequestAsync("set_prop", new Dictionary<string, object> { ["someValue"] = 1 },
            MiioRetryPolicy.DoNotRepeat, CancellationToken.None);
        await device.SendSidPropAsync("set_lumi", "device-sid", "mode", 2);

        var requests = transport.Invocations.Select(invocation => JsonDocument.Parse(invocation.Arguments[0]!.ToString()!)).ToList();

        Assert.Equal(1, requests[0].RootElement.GetProperty("id").GetInt32());
        Assert.Equal("get_prop", requests[0].RootElement.GetProperty("method").GetString());
        Assert.Equal("power", requests[0].RootElement.GetProperty("params")[0].GetString());

        Assert.Equal(2, requests[1].RootElement.GetProperty("id").GetInt32());
        Assert.Equal(1, requests[1].RootElement.GetProperty("params").GetProperty("someValue").GetInt32());

        Assert.Equal(3, requests[2].RootElement.GetProperty("id").GetInt32());
        Assert.Equal("device-sid", requests[2].RootElement.GetProperty("params").GetProperty("sid").GetString());
        Assert.Equal(2, requests[2].RootElement.GetProperty("params").GetProperty("mode").GetInt32());

        foreach (var request in requests) request.Dispose();
    }

    [Fact]
    public async Task Legacy_Transport_Fallback_Serializes_Requests_And_Honors_Cancellation()
    {
        var transport = new Mock<IMiioTransport>();
        transport.Setup(value => value.SendMessageAsync(It.IsAny<string>())).ReturnsAsync("{\"result\":[\"ok\"]}");
        using var device = new ProbeMiioDevice(transport.Object);
        var parameters = new Dictionary<string, object> { ["did"] = "device-1", ["value"] = 1 };

        var response = await device.SendRequestAsync("set_properties", parameters,
            MiioRetryPolicy.DoNotRepeat, CancellationToken.None);

        Assert.Equal("{\"result\":[\"ok\"]}", response);
        var request = JsonDocument.Parse(transport.Invocations.Single().Arguments[0]!.ToString()!);
        Assert.Equal(1, request.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("set_properties", request.RootElement.GetProperty("method").GetString());
        Assert.Equal("device-1", request.RootElement.GetProperty("params").GetProperty("did").GetString());

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => device.SendRequestAsync(
            "set_properties", parameters, MiioRetryPolicy.DoNotRepeat, cancellation.Token));
        transport.Verify(value => value.SendMessageAsync(It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Request_Aware_Transport_Receives_The_Correct_Cancellation_Overload()
    {
        var transport = new Mock<IMiioTransport>();
        var requests = transport.As<IMiioRequests>();
        var parameters = new Dictionary<string, object> { ["did"] = "device-1" };
        requests.Setup(value => value.RequestAsync("get_prop", parameters, MiioRetryPolicy.SafeToRepeat))
            .ReturnsAsync("uncancelable");
        using var device = new ProbeMiioDevice(transport.Object);

        Assert.Equal("uncancelable", await device.SendRequestAsync(
            "get_prop", parameters, MiioRetryPolicy.SafeToRepeat, CancellationToken.None));

        using var cancellation = new CancellationTokenSource();
        requests.Setup(value => value.RequestAsync(
                "get_prop", parameters, MiioRetryPolicy.SafeToRepeat, cancellation.Token))
            .ReturnsAsync("cancelable");
        Assert.Equal("cancelable", await device.SendRequestAsync(
            "get_prop", parameters, MiioRetryPolicy.SafeToRepeat, cancellation.Token));

        requests.Verify(value => value.RequestAsync("get_prop", parameters, MiioRetryPolicy.SafeToRepeat), Times.Once);
        requests.Verify(value => value.RequestAsync(
            "get_prop", parameters, MiioRetryPolicy.SafeToRepeat, cancellation.Token), Times.Once);
        transport.Verify(value => value.SendMessageAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void Miio_Response_Validators_Reject_NonOk_And_NonInteger_Results()
    {
        using var device = new ProbeMiioDevice(new Mock<IMiioTransport>().Object);

        device.ValidateMessage("{\"result\":[\"ok\"]}");
        Assert.Equal(12, device.ReadInteger("{\"result\":[12]}"));
        Assert.Throws<InvalidOperationException>(() => device.ValidateMessage("{\"result\":[\"error\"]}"));
        Assert.Throws<InvalidOperationException>(() => device.ReadInteger("{\"result\":[\"not-a-number\"]}"));
    }

    private sealed class ProbeMiioDevice(IMiioTransport transport) : MiioDevice(transport)
    {
        public Task<string> SendSidPropAsync(string method, string sid, string property, int value) =>
            RequestSidPropAsync(method, sid, property, value);
        public Task<string> SendRequestAsync(
            string method, object parameters, MiioRetryPolicy retryPolicy, CancellationToken cancellationToken) =>
            RequestObjectAsync(method, parameters, retryPolicy, cancellationToken);
        public void ValidateMessage(string response) => CheckMessage(response, "test operation");
        public int ReadInteger(string response) => GetInteger(response, "test operation");
    }
}
