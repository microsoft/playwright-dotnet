/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and / or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 */

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Protocol;
using Microsoft.Playwright.Transport;
using static Microsoft.Playwright.Protocol.ValidatorPrimitives;

namespace Microsoft.Playwright.Tests;

/// <summary>
/// Checks the generated channels (Microsoft.Playwright.Protocol) against a driver. It starts
/// a driver the way <see cref="Playwright.CreateAsync"/> does and listens to both directions
/// of the wire: every message is validated with the scheme of its type, turned into its
/// protocol object and back, and compared with what was on the wire. <see cref="Failures"/>
/// lists what the generated layer could not validate or did not keep.
/// </summary>
internal sealed class ProtocolHarness : IDisposable
{
    private readonly ConcurrentDictionary<string, Bound> _byGuid = new();
    private readonly ConcurrentDictionary<Channel, Bound> _byChannel = new();
    private readonly ConcurrentDictionary<string, (string Type, string Method)> _calls = new();
    private readonly ValidatorContext _toWire;
    private readonly ValidatorContext _fromWire;

    // A message is as deep as the value that an evaluate takes or returns.
    private static readonly JsonSerializerOptions JsonOptions = new() { MaxDepth = 1000 };
    private int _validated;

    private ProtocolHarness()
    {
        Bind(string.Empty, "Root");
        _toWire = new() { TChannelImpl = ChannelToWire, Binary = "toBase64", IsUnderTest = () => false };
        _fromWire = new() { TChannelImpl = ChannelFromWire, Binary = "fromBase64", IsUnderTest = () => false };
    }

    public IPlaywright Playwright { get; private set; } = null!;

    public ConcurrentQueue<string> Failures { get; } = new();

    /// <summary>
    /// The messages that were validated, by what they are: "Page.close params", "Frame.navigated event".
    /// </summary>
    public ConcurrentDictionary<string, int> Validated { get; } = new();

    public int ValidatedCount => Volatile.Read(ref _validated);

    public static async Task<ProtocolHarness> CreateAsync()
    {
        var transport = new StdIOTransport();
        var connection = new Connection();
        var harness = new ProtocolHarness();
        connection.OnMessage = message =>
        {
            var rawMessage = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
            harness.Sent(rawMessage);
            return transport.SendAsync(rawMessage);
        };
        EventHandler<byte[]> onMessageReceived = (_, rawMessage) =>
        {
            var message = JsonSerializer.Deserialize<JsonElement>(rawMessage, JsonOptions);
            harness.Received(message);
            connection.PostMessage(message);
        };
        EventHandler<Exception> onTransportClosed = (_, reason) => connection.Close(reason);
        transport.MessageReceived += onMessageReceived;
        transport.TransportClosed += onTransportClosed;
        connection.Closed += (_, reason) =>
        {
            transport.MessageReceived -= onMessageReceived;
            transport.TransportClosed -= onTransportClosed;
            connection.OnMessage = null;
            transport.Close(reason);
            transport.Dispose();
        };
        harness.Playwright = await connection.InitializePlaywrightAsync();
        return harness;
    }

    /// <summary>
    /// For a connection that somebody else made: the caller passes what it sends to <see cref="Sent"/>
    /// and what it receives to <see cref="Received"/>.
    /// </summary>
    public static ProtocolHarness Attach() => new();

    /// <summary>
    /// The channel of an object of the API.
    /// </summary>
    public T Channel<T>(object apiObject)
        where T : Channel
        => (T)((ChannelOwner)apiObject)._channel;

    /// <summary>
    /// The initializer of an object of the API.
    /// </summary>
    public T Initializer<T>(object apiObject)
        => (T)apiObject.GetType().GetField("_initializer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(apiObject)!;

    public void Dispose() => Playwright?.Dispose();

    public void Sent(byte[] rawMessage)
    {
        using var document = JsonDocument.Parse(rawMessage);
        var message = document.RootElement;
        string method = message.GetProperty("method").GetString()!;
        if (method.StartsWith("__", StringComparison.Ordinal))
        {
            return;
        }
        string guid = message.GetProperty("guid").GetString()!;
        if (!_byGuid.TryGetValue(guid, out var bound))
        {
            Failures.Enqueue($"{method} is sent to {guid}, which the driver did not create");
            return;
        }
        _calls[message.GetProperty("id").GetString()!] = (bound.Type, method);
        Validate($"{bound.Type}.{method} params", () => FindValidator(bound.Type, method, "Params"), message.GetProperty("params").Clone());
    }

    public void Received(JsonElement message)
    {
        static JsonElement? Property(JsonElement element, string name)
            => element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

        if (Property(message, "id")?.GetString() is { } id)
        {
            if (!_calls.TryRemove(id, out var call))
            {
                return;
            }
            if (Property(message, "error") != null && Property(message, "result") == null)
            {
                var detailsValidator = MaybeFindValidator(call.Type, call.Method, "ErrorDetails");
                if (detailsValidator != null && Property(message, "errorDetails") is { } errorDetails)
                {
                    Validate($"{call.Type}.{call.Method} error details", () => detailsValidator, errorDetails);
                }
                return;
            }
            Validate($"{call.Type}.{call.Method} result", () => FindValidator(call.Type, call.Method, "Result"), Property(message, "result"));
            return;
        }

        string method = message.GetProperty("method").GetString()!;
        var @params = Property(message, "params");
        if (method == "__create__")
        {
            string type = @params!.Value.GetProperty("type").GetString()!;
            Bind(@params.Value.GetProperty("guid").GetString()!, type);
            Validate($"{type} initializer", () => FindValidator(type, string.Empty, "Initializer"), @params.Value.GetProperty("initializer"));
            return;
        }
        if (method == "__adopt__" || method == "__dispose__")
        {
            return;
        }
        string guid = message.GetProperty("guid").GetString()!;
        if (!_byGuid.TryGetValue(guid, out var bound))
        {
            Failures.Enqueue($"{method} is an event of {guid}, which the driver did not create");
            return;
        }
        Validate($"{bound.Type}.{method} event", () => FindValidator(bound.Type, method, "Event"), @params);
    }

    private static string Normalize(JsonElement? json)
    {
        var builder = new StringBuilder();
        Write(json);
        return builder.ToString();

        void Write(JsonElement? value)
        {
            if (value is not { } element)
            {
                builder.Append("undefined");
                return;
            }
            switch (element.ValueKind)
            {
                case JsonValueKind.Object:
                    builder.Append('{');
                    foreach (var property in element.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                    {
                        builder.Append(property.Name).Append(':');
                        Write(property.Value);
                        builder.Append(',');
                    }
                    builder.Append('}');
                    break;
                case JsonValueKind.Array:
                    builder.Append('[');
                    foreach (var item in element.EnumerateArray())
                    {
                        Write(item);
                        builder.Append(',');
                    }
                    builder.Append(']');
                    break;
                case JsonValueKind.Number:
                    builder.Append(element.GetDouble().ToString("R", CultureInfo.InvariantCulture));
                    break;
                case JsonValueKind.String:
                    // Not the raw text: the same string can be escaped in more than one way.
                    builder.Append(JsonSerializer.Serialize(element.GetString()));
                    break;
                default:
                    builder.Append(element.GetRawText());
                    break;
            }
        }
    }

    private static string Clip(string text, int from, int to) => text.Substring(from, Math.Min(text.Length, to) - from);

    private static string Names(string[]? names) => names == null ? "*" : string.Join(",", names);

    private Bound Bind(string guid, string type)
    {
        // The channels of the harness stand for the objects in a message that it validates.
        // The channels that send and raise events are the ones of the client.
        var channel = Protocol.Channel.Create(type);
        var bound = new Bound(guid, type, channel);
        _byGuid[guid] = bound;
        _byChannel[channel] = bound;
        return bound;
    }

    /// <summary>
    /// Validates what was on the wire, and checks that the protocol object keeps all of it.
    /// </summary>
    private void Validate(string what, Func<Validator> findValidator, JsonElement? json)
    {
        Interlocked.Increment(ref _validated);
        Validated.AddOrUpdate(what, 1, (_, count) => count + 1);
        try
        {
            var validator = findValidator();
            object? validated = validator(json, string.Empty, _fromWire);
            object? wire = validator(validated, string.Empty, _toWire);
            string expected = Normalize(json);
            string actual = Normalize(wire == null ? null : JsonSerializer.SerializeToElement(wire));
            if (expected != actual)
            {
                // The first difference, with what leads to it.
                int at = 0;
                while (at < expected.Length && at < actual.Length && expected[at] == actual[at])
                {
                    at++;
                }
                int from = Math.Max(0, at - 80);
                Failures.Enqueue($"{what}: ...{Clip(expected, from, at + 40)} came back as ...{Clip(actual, from, at + 40)}");
            }
        }
        catch (Exception e)
        {
            Failures.Enqueue($"{what}: {e.GetType().Name}: {e.Message} in {Clip(Normalize(json), 0, 300)}");
        }
    }

    // ChannelOwner.tChannelImplToWire upstream.
    private object? ChannelToWire(string[]? names, object? arg, string path, ValidatorContext context)
    {
        if (arg is Channel channel && _byChannel.TryGetValue(channel, out var bound) && (names == null || names.Contains(bound.Type)))
        {
            return new Dictionary<string, object?> { ["guid"] = bound.Guid };
        }
        throw new ValidationException($"{path}: expected channel {Names(names)}");
    }

    // Connection._tChannelImplFromWire upstream.
    private object? ChannelFromWire(string[]? names, object? arg, string path, ValidatorContext context)
    {
        if (arg is JsonElement { ValueKind: JsonValueKind.Object } element && element.TryGetProperty("guid", out var guid) && guid.ValueKind == JsonValueKind.String)
        {
            if (!_byGuid.TryGetValue(guid.GetString()!, out var bound))
            {
                throw new PlaywrightException($"Object with guid {guid.GetString()} was not bound in the connection");
            }
            if (names != null && !names.Contains(bound.Type))
            {
                throw new ValidationException($"{path}: expected channel {Names(names)}");
            }
            return bound.Channel;
        }
        throw new ValidationException($"{path}: expected channel {Names(names)}");
    }

    private sealed class Bound(string guid, string type, Channel channel)
    {
        public string Guid { get; } = guid;

        public string Type { get; } = type;

        public Channel Channel { get; } = channel;
    }
}
