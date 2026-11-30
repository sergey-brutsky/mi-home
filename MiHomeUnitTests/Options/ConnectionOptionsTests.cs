using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using MiHomeLib;
using MiHomeLib.MiioDevices;
using MiHomeLib.MqttGateway;
using MiHomeLib.XiaomiGateway2;
using Xunit;

namespace MiHomeUnitTests.Options;

public sealed class ConnectionOptionsTests
{
    private const string Ip = "127.0.0.1";
    private const string Token = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void Validate_Miio_Device_Settings_Before_Opening_A_Transport()
    {
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new XiaomiAirHumidifierV1((MiioDeviceOptions)null)).ParamName);
        Assert.Equal("Ip", Assert.Throws<ArgumentException>(() => new XiaomiAirHumidifierV1(new MiioDeviceOptions { Token = Token })).ParamName);
        Assert.Equal("Token", Assert.Throws<ArgumentException>(() => new XiaomiAirHumidifierV1(new MiioDeviceOptions { Ip = Ip, Token = "bad" })).ParamName);
        Assert.Equal("ResponseTimeout", Assert.Throws<ArgumentOutOfRangeException>(() => new XiaomiAirHumidifierV1(
            new MiioDeviceOptions { Ip = Ip, Token = Token, ResponseTimeout = TimeSpan.Zero })).ParamName);

        using var transport = ConnectionOptions.CreateMiio(new MiioDeviceOptions { Ip = Ip, Token = Token, ResponseTimeout = TimeSpan.FromSeconds(4) });
        Assert.Equal(TimeSpan.FromSeconds(4), transport.ResponseTimeout);
    }

    [Fact]
    public void Validate_Gateway2_Settings_Before_Opening_A_Transport()
    {
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new XiaomiGateway2(null)).ParamName);
        Assert.Equal("Ip", Assert.Throws<ArgumentException>(() => new XiaomiGateway2(new Gateway2Options { Token = Token })).ParamName);
        Assert.Equal("Token", Assert.Throws<ArgumentException>(() => new XiaomiGateway2(new Gateway2Options { Ip = Ip, Token = "bad" })).ParamName);
        Assert.Equal("DiscoveryTimeout", Assert.Throws<ArgumentOutOfRangeException>(() => new XiaomiGateway2(
            new Gateway2Options { Ip = Ip, Token = Token, DiscoveryTimeout = TimeSpan.Zero })).ParamName);
        Assert.Equal("MiioResponseTimeout", Assert.Throws<ArgumentOutOfRangeException>(() => new XiaomiGateway2(
            new Gateway2Options { Ip = Ip, Token = Token, MiioResponseTimeout = TimeSpan.Zero })).ParamName);
    }

    [Fact]
    public void Validate_Mqtt_Gateway_Settings_Before_Opening_A_Transport()
    {
        Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new MultimodeGateway(null)).ParamName);
        Assert.Equal("Ip", Assert.Throws<ArgumentException>(() => new MultimodeGateway(new MqttGatewayOptions { Token = Token })).ParamName);
        Assert.Equal("Token", Assert.Throws<ArgumentException>(() => new MultimodeGateway(new MqttGatewayOptions { Ip = Ip, Token = "bad" })).ParamName);
        var withoutDid = new MqttGatewayOptions { Ip = Ip, Token = Token };
        Assert.Equal("Did", Assert.Throws<ArgumentException>(() => new MultimodeGateway2China(withoutDid)).ParamName);
        Assert.Equal("Did", Assert.Throws<ArgumentException>(() => new MultimodeGateway2Global(withoutDid)).ParamName);
        Assert.Equal("Did", Assert.Throws<ArgumentException>(() => new AqaraHubE1China(withoutDid)).ParamName);
        Assert.Equal("MqttPort", Assert.Throws<ArgumentOutOfRangeException>(() => new MultimodeGateway(
            new MqttGatewayOptions { Ip = Ip, Token = Token, MqttPort = 65536 })).ParamName);
        Assert.Equal("MiioResponseTimeout", Assert.Throws<ArgumentOutOfRangeException>(() => new MultimodeGateway(
            new MqttGatewayOptions { Ip = Ip, Token = Token, MiioResponseTimeout = TimeSpan.Zero })).ParamName);
        Assert.Equal("ReconnectDelays", Assert.Throws<ArgumentException>(() => new MultimodeGateway(
            new MqttGatewayOptions { Ip = Ip, Token = Token, ReconnectDelays = [] })).ParamName);
        Assert.Equal("ReconnectDelays", Assert.Throws<ArgumentException>(() => new MultimodeGateway(
            new MqttGatewayOptions { Ip = Ip, Token = Token, ReconnectDelays = [TimeSpan.Zero] })).ParamName);
    }

    [Fact]
    public void Short_And_Options_Constructors_Resolve_Without_Diagnostics()
    {
        const string source = """
            using MiHomeLib;
            using MiHomeLib.MqttGateway;
            using MiHomeLib.XiaomiGateway2;
            public sealed class Example
            {
                public void Create(string ip, string token, string did)
                {
                    using var gateway2 = new XiaomiGateway2(ip, token);
                    using var multimode = new MultimodeGateway(ip, token);
                    using var china = new MultimodeGateway2China(ip, token, did);
                    using var global = new MultimodeGateway2Global(ip, token, did);
                    using var e1 = new AqaraHubE1China(ip, token, did);
                    using var configured = new MultimodeGateway(new MqttGatewayOptions { Ip = ip, Token = token });
                }
            }
            """;
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")).Split(Path.PathSeparator)
            .Append(typeof(MiioDevice).Assembly.Location).Distinct().Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("GatewayConstructorExample", [CSharpSyntaxTree.ParseText(source)], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity >= DiagnosticSeverity.Error || d.Id is "CS0618" or "MIHOME0001"));
    }
}
