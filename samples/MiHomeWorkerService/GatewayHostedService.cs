using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiHomeLib;
using MiHomeLib.Devices;
using MiHomeLib.MqttGateway;
using MiHomeLib.XiaomiGateway2;

namespace MiHomeWorkerService;

public sealed class GatewayHostedService : BackgroundService
{
    private readonly MiHomeOptions _options;
    private readonly GatewayRegistry _registry;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<GatewayHostedService> _logger;

    public GatewayHostedService(IOptions<MiHomeOptions> options, GatewayRegistry registry,
        ILoggerFactory loggerFactory, ILogger<GatewayHostedService> logger)
    {
        _options = options.Value;
        _registry = registry;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var startups = _options.Gateways.Select(gateway =>
            InitializeGatewayAsync(gateway, stoppingToken));
        await Task.WhenAll(startups).ConfigureAwait(false);
        await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
        await Task.WhenAll(_registry.GetAllGateways()
            .Select(gateway => gateway.DisposeAsync().AsTask())).ConfigureAwait(false);
    }

    private async Task InitializeGatewayAsync(GatewayRegistration registration, CancellationToken stoppingToken)
    {
        IAsyncDisposable gateway = null;
        try
        {
            stoppingToken.ThrowIfCancellationRequested();
            gateway = CreateGateway(registration);
            SubscribeToEvents(registration.Name, gateway);
            await DiscoverDevicesAsync(gateway, stoppingToken).ConfigureAwait(false);
            stoppingToken.ThrowIfCancellationRequested();
            _registry.Add(registration.Name, gateway);
            gateway = null;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            if (gateway is not null) await gateway.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Failed to initialize gateway '{GatewayName}'.", registration.Name);
            if (gateway is not null)
            {
                try { await gateway.DisposeAsync().ConfigureAwait(false); }
                catch (Exception disposalException)
                {
                    _logger.LogError(disposalException, "Failed to dispose gateway '{GatewayName}' after initialization failed.", registration.Name);
                }
            }
        }
    }

    private IAsyncDisposable CreateGateway(GatewayRegistration registration) =>
        registration.Kind switch
        {
            GatewayKind.XiaomiGateway2 =>
                new XiaomiGateway2(WithLogger(registration.Gateway2)),
            GatewayKind.MultimodeGateway =>
                new MultimodeGateway(WithLogger(registration.Mqtt)),
            GatewayKind.MultimodeGateway2China =>
                new MultimodeGateway2China(WithLogger(registration.Mqtt)),
            GatewayKind.MultimodeGateway2Global =>
                new MultimodeGateway2Global(WithLogger(registration.Mqtt)),
            GatewayKind.AqaraHubE1China =>
                new AqaraHubE1China(WithLogger(registration.Mqtt)),
            _ => throw new ArgumentOutOfRangeException(nameof(registration.Kind), registration.Kind, "Unsupported gateway kind."),
        };

    private Gateway2Options WithLogger(Gateway2Options options) => new()
    {
        Ip = options.Ip,
        Token = options.Token,
        GatewaySid = options.GatewaySid,
        DiscoveryTimeout = options.DiscoveryTimeout,
        MiioResponseTimeout = options.MiioResponseTimeout,
        LoggerFactory = _loggerFactory
    };

    private MqttGatewayOptions WithLogger(MqttGatewayOptions options) => new()
    {
        Ip = options.Ip,
        Token = options.Token,
        Did = options.Did,
        MqttPort = options.MqttPort,
        MiioResponseTimeout = options.MiioResponseTimeout,
        ReconnectDelays = options.ReconnectDelays,
        LoggerFactory = _loggerFactory
    };

    private void SubscribeToEvents(string name, IAsyncDisposable gateway)
    {
        if (gateway is XiaomiGateway2 gateway2)
        {
            gateway2.OnDeviceDiscoveredAsync += LogDiscoveredDeviceAsync;
            gateway2.OnDeviceEventAsync += deviceEvent => _registry.ForwardDeviceEventAsync(name, deviceEvent);
        }
        else if (gateway is MqttGatewayBase mqttGateway)
        {
            mqttGateway.OnDeviceDiscoveredAsync += LogDiscoveredDeviceAsync;
            mqttGateway.OnDeviceEventAsync += deviceEvent => _registry.ForwardDeviceEventAsync(name, deviceEvent);
        }
        else
        {
            throw new InvalidOperationException($"Unsupported gateway implementation '{gateway.GetType().FullName}'.");
        }
    }

    private Task LogDiscoveredDeviceAsync(GatewaySubDeviceBase device)
    {
        _logger.LogInformation("Discovered {Device}", device.ToString());
        return Task.CompletedTask;
    }

    private static Task DiscoverDevicesAsync(IAsyncDisposable gateway, CancellationToken cancellationToken) =>
        gateway switch
        {
            XiaomiGateway2 gateway2 => gateway2.DiscoverDevicesAsync(cancellationToken),
            MqttGatewayBase mqttGateway => mqttGateway.DiscoverDevicesAsync(cancellationToken),
            _ => throw new InvalidOperationException($"Unsupported gateway implementation '{gateway.GetType().FullName}'."),
        };
}
