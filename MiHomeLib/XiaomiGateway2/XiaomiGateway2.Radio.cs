using MiHomeLib.Helpers;
using MiHomeLib.MiioDevices.Internal;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeLib.XiaomiGateway2;

public partial class XiaomiGateway2
{
    /// <summary>
    /// Get list or radio channels from gateway in format {id: &lt;int&gt;, url: &lt;url&gt;}
    /// </summary>
    /// <returns>List of RadioChannel</returns>
    public async Task<List<RadioChannel>> GetRadioChannelsAsync(CancellationToken cancellationToken = default)
    {
        var response = await RequestObjectAsync("get_channels", new RadioStart(0), cancellationToken: cancellationToken).ConfigureAwait(false);
        using var document = MiioResponseReader.Parse(response, "Unable to get radio channels");
        var result = document.RootElement.GetProperty("result");
        if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("chs", out var channels) ||
            channels.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Unable to get radio channels: missing channel list.");

        List<RadioChannel>? list;
        try { list = channels.Deserialize(MiHomeJsonContext.Default.ListRadioChannel); }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Unable to get radio channels: invalid channel list.", exception);
        }
        return list ?? throw new InvalidOperationException("Unable to get radio channels: invalid channel list.");
    }

    /// <summary>
    /// Add custom radio channel to the gateway
    /// </summary>
    public async Task AddRadioChannelAsync(int channelId, string channelUrl, CancellationToken cancellationToken = default)
    {
        if (channelId < 1024) throw new ArgumentOutOfRangeException(nameof(channelId), channelId, "Radio channel id must be >= 1024");
        if (channelUrl is null) throw new ArgumentNullException(nameof(channelUrl));
        if (string.IsNullOrWhiteSpace(channelUrl)) throw new ArgumentException("Radio channel url must not be empty", nameof(channelUrl));

        if ((await GetRadioChannelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Any(x => x.Id == channelId))
            throw new ArgumentException($"Radio channel with id {channelId} already exists, choose another id", nameof(channelId));

        var result = await RequestObjectAsync("add_channels", new RadioChannels(new List<RadioChannel> { new(channelId, channelUrl, 0) }), cancellationToken: cancellationToken).ConfigureAwait(false);

        CheckMessage(result, "Unable to add radio channel");
    }

    /// <summary>
    /// Remove custom radio channel from gateway stations list
    /// </summary>
    public async Task RemoveRadioChannelAsync(int channelId, CancellationToken cancellationToken = default)
    {
        var radioChannels = await GetRadioChannelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!radioChannels.Any(x => x.Id == channelId))
            throw new ArgumentException($"Radio channel with id {channelId} doesn't exist", nameof(channelId));

        radioChannels.RemoveAll(x => x.Id != channelId);

        var result = await RequestObjectAsync("remove_channels", new RadioChannels(radioChannels), cancellationToken: cancellationToken).ConfigureAwait(false);

        CheckMessage(result, $"Unable to remove radio channel with id {channelId}");
    }

    /// <summary>
    /// Clear all custom radio channels from the gateway
    /// </summary>
    public async Task RemoveAllRadioChannelsAsync(CancellationToken cancellationToken = default)
    {
        var radioChannels = await GetRadioChannelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        var result = await RequestObjectAsync("remove_channels", new RadioChannels(radioChannels), cancellationToken: cancellationToken).ConfigureAwait(false);
        CheckMessage(result, "Unable to remove all radio channels");
    }

    /// <summary>
    /// Start playing custom channel
    /// </summary>
    public async Task PlayRadioAsync(int channelId, int volume, CancellationToken cancellationToken = default)
    {
        if (volume < 0 || volume > 100)
            throw new ArgumentOutOfRangeException(nameof(volume), volume, "Volume must be within range 0-100");

        if (!(await GetRadioChannelsAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Any(x => x.Id == channelId))
            throw new ArgumentException($"Radio channel with id {channelId} doesn't exist", nameof(channelId));

        var result = await RequestArrayAsync("play_specify_fm", cancellationToken, channelId, volume).ConfigureAwait(false);
        CheckMessage(result, $"Unable to play channelId: {channelId} with volume {volume}");
    }

    /// <summary>
    /// Stop playing radio
    /// </summary>
    public async Task StopRadioAsync(CancellationToken cancellationToken = default)
    {
        var result = await RequestArrayAsync("play_fm", cancellationToken, "off").ConfigureAwait(false);
        CheckMessage(result, $"Unable to stop playing radio");
    }

    /// <summary>Radio channel of the gateway.</summary>
    /// <param name="Id">Channel identifier.</param>
    /// <param name="Url">Stream address.</param>
    /// <param name="Type">Channel type reported by the gateway.</param>
    public sealed record RadioChannel(int Id, string Url, int Type)
    {
        /// <inheritdoc/>
        public override string ToString() => $"Radio channel -> Id: {Id}, Url: {Url}";
    }
}
