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

using System.Reflection;
using System.Text.Json;
using Microsoft.Playwright.Protocol;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Protocol.ValidatorPrimitives;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>
/// The generated protocol layer (Microsoft.Playwright.Protocol) without a driver: the
/// validators, which are the port of validatorPrimitives.ts, and what the generator
/// promises about the classes. Against a driver the client validates every message itself.
/// </summary>
public class ProtocolValidatorTests
{
    private static readonly ValidatorContext ToWire = new()
    {
        TChannelImpl = (names, arg, path, context) => new Dictionary<string, object?> { ["guid"] = ((Channel)arg!)._object },
        Binary = "toBase64",
        IsUnderTest = () => true,
    };

    private static readonly ValidatorContext FromWire = new()
    {
        TChannelImpl = (names, arg, path, context) => new FrameChannel { _object = ((JsonElement)arg!).GetProperty("guid").GetString() },
        Binary = "fromBase64",
        IsUnderTest = () => true,
    };

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Message(Validator validator, object? arg, ValidatorContext context)
        => Assert.Throws<ValidationException>(() => validator(arg, "path", context))!.Message;

    [DotNetTest]
    public void ShouldConvertAnObjectToTheWire()
    {
        var @params = new FrameSetInputFilesParams
        {
            Selector = "input",
            Strict = true,
            Payloads = [new() { Name = "a.txt", Buffer = [1, 2, 3] }],
        };
        object? wire = FindValidator("Frame", "setInputFiles", "Params")(@params, string.Empty, ToWire);
        // Properties that are not set are not sent, bytes are base64.
        Assert.That(JsonSerializer.Serialize(wire), Is.EqualTo("""{"selector":"input","strict":true,"payloads":[{"name":"a.txt","buffer":"AQID"}]}"""));

        var argument = new SerializedArgument { Value = new() { H = 0 }, Handles = [new JSHandleChannel { _object = "handle@1" }] };
        wire = Scheme["SerializedArgument"](argument, string.Empty, ToWire);
        Assert.That(JsonSerializer.Serialize(wire), Is.EqualTo("""{"value":{"h":0},"handles":[{"guid":"handle@1"}]}"""));
    }

    [DotNetTest]
    public void ShouldConvertAnObjectFromTheWire()
    {
        var json = Json("""{"mainFrame":{"guid":"frame@1"},"viewportSize":{"width":800,"height":600.0},"isClosed":false,"unknown":1}""");
        var initializer = (PageInitializer)FindValidator("Page", string.Empty, "Initializer")(json, string.Empty, FromWire)!;
        Assert.That(initializer.MainFrame._object, Is.EqualTo("frame@1"));
        Assert.That(initializer.ViewportSize!.Width, Is.EqualTo(800));
        Assert.That(initializer.ViewportSize.Height, Is.EqualTo(600));
        Assert.That(initializer.IsClosed, Is.False);
        Assert.That(initializer.Opener, Is.Null);

        var response = (APIResponse)Scheme["APIResponse"](Json("""{"fetchUid":"1","url":"u","status":200,"statusText":"OK","headers":[{"name":"n","value":"v"}],"responseEndTiming":1.5}"""), string.Empty, FromWire)!;
        Assert.That(response.Status, Is.EqualTo(200));
        Assert.That(response.Headers[0].Value, Is.EqualTo("v"));
        Assert.That(response.ResponseEndTiming, Is.EqualTo(1.5));

        var body = (ResponseBodyResult)FindValidator("Response", "body", "Result")(Json("""{"binary":"AQID"}"""), string.Empty, FromWire)!;
        Assert.That(body.Binary, Is.EqualTo(new byte[] { 1, 2, 3 }));
        // A method without "returns" has nothing to convert.
        Assert.That(FindValidator("Page", "close", "Result")(null, string.Empty, FromWire), Is.Null);
    }

    [DotNetTest]
    public void ShouldReportWhatDoesNotMatchTheScheme()
    {
        Assert.That(Message(TString, null, ToWire), Is.EqualTo("path: expected string, got undefined"));
        Assert.That(Message(TString, 1, ToWire), Is.EqualTo("path: expected string, got number"));
        Assert.That(Message(TString, Json("null"), FromWire), Is.EqualTo("path: expected string, got object"));
        Assert.That(Message(TBoolean, "true", ToWire), Is.EqualTo("path: expected boolean, got string"));
        Assert.That(Message(TInt, Json("\"1\""), FromWire), Is.EqualTo("path: expected integer, got string"));
        Assert.That(Message(TInt, 1.5, ToWire), Is.EqualTo("path: expected integer, got float 1.5"));
        Assert.That(Message(TInt, Json("1.5"), FromWire), Is.EqualTo("path: expected integer, got float 1.5"));
        Assert.That(Message(TInt, Json("4294967296"), FromWire), Is.EqualTo("path: expected 32-bit integer, got 4294967296"));
        Assert.That(Message(TFloat, true, ToWire), Is.EqualTo("path: expected float, got boolean"));
        Assert.That(Message(TFloat, double.NaN, ToWire), Is.EqualTo("path: expected float, got NaN"));
        Assert.That(Message(TFloat, float.NegativeInfinity, ToWire), Is.EqualTo("path: expected float, got -Infinity"));
        Assert.That(Message(TBinary, "AQID", ToWire), Is.EqualTo("path: expected Buffer, got string"));
        Assert.That(Message(TBinary, Json("1"), FromWire), Is.EqualTo("path: expected base64-encoded buffer, got number"));
        Assert.That(Message(TUndefined, "x", ToWire), Is.EqualTo("path: expected undefined, got string"));
        Assert.That(Message(TArray<string>(TString), "x", ToWire), Is.EqualTo("path: expected array, got string"));
        Assert.That(Message(TArray<string>(TString), Json("[\"a\", 1]"), FromWire), Is.EqualTo("path[1]: expected string, got number"));
        Assert.That(Message(TEnum(["a", "b"]), "c", ToWire), Is.EqualTo("path: expected one of (a|b)"));
        Assert.That(Message(Scheme["Point"], Json("null"), FromWire), Is.EqualTo("path: expected object, got null"));
        Assert.That(Message(Scheme["Point"], null, ToWire), Is.EqualTo("path: expected object, got undefined"));
        Assert.That(Message(Scheme["Point"], 1, ToWire), Is.EqualTo("path: expected object, got number"));
        Assert.That(Message(Scheme["Point"], Json("""{"x":1}"""), FromWire), Is.EqualTo("path.y: expected float, got undefined"));
        // An array is not an object, where upstream takes it: "typeof [] === 'object'".
        Assert.That(Message(Scheme["Point"], Json("[]"), FromWire), Is.EqualTo("path: expected object, got object"));
        // Only undefined is "not set", null is a value.
        Assert.That(Message(TOptional(TString), Json("null"), FromWire), Is.EqualTo("path: expected string, got object"));
        Assert.That(Message(TType("Nope"), 1, ToWire), Is.EqualTo("path: unknown type \"Nope\""));
        var exception = Assert.Throws<ValidationException>(() => FindValidator("Page", "nope", "Params"));
        Assert.That(exception.Message, Is.EqualTo("Unknown scheme for Params: Page.nope"));

        // A number is whatever C# number it comes as, an integer is an int once it is read.
        Assert.That(TFloat(1, string.Empty, ToWire), Is.EqualTo(1.0));
        Assert.That(TInt(2L, string.Empty, ToWire), Is.EqualTo(2L));
        Assert.That(TInt(3.0, string.Empty, ToWire), Is.EqualTo(3.0));
        Assert.That(TInt(Json("3.0"), string.Empty, FromWire), Is.InstanceOf<int>());
        Assert.That(TOptional(TString)(null, string.Empty, ToWire), Is.Null);
    }

    [DotNetTest]
    public void ShouldPassJsonAsItIs()
    {
        var value = new Dictionary<string, object> { ["expression"] = "1 + 2" };
        var wire = (Dictionary<string, object?>)FindValidator("CDPSession", "send", "Params")(new CDPSessionSendParams { Method = "Runtime.evaluate", Params = value }, string.Empty, ToWire)!;
        Assert.That(wire["params"], Is.SameAs(value));

        var result = (CDPSessionSendResult)FindValidator("CDPSession", "send", "Result")(Json("""{"result":{"value":3}}"""), string.Empty, FromWire)!;
        Assert.That(((JsonElement)result.Result!).GetRawText(), Is.EqualTo("""{"value":3}"""));
        result = (CDPSessionSendResult)FindValidator("CDPSession", "send", "Result")(Json("""{"result":null}"""), string.Empty, FromWire)!;
        Assert.That(((JsonElement)result.Result!).ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    [DotNetTest]
    public void ShouldTakeADictionaryForAnObject()
    {
        // What "(this._channel as any).updateSubscription({ event, enabled })" passes upstream.
        var @params = new Dictionary<string, object?> { ["event"] = "console", ["enabled"] = true, ["extra"] = 1, ["__testHookKeep"] = "kept" };
        object? wire = FindValidator("Page", "updateSubscription", "Params")(@params, string.Empty, ToWire);
        Assert.That(JsonSerializer.Serialize(wire), Is.EqualTo("""{"event":"console","enabled":true,"__testHookKeep":"kept"}"""));
        @params["event"] = "nope";
        var exception = Assert.Throws<ValidationException>(() => FindValidator("Page", "updateSubscription", "Params")(@params, string.Empty, ToWire));
        Assert.That(exception.Message, Does.StartWith("event: expected one of (console|consoleText|dialog|"));
    }

    [DotNetTest]
    public void ShouldShareTheTypesOfAMixin()
    {
        // The same code fills the context options of every params that has them.
        static void Fill(IContextOptionsMixin options)
        {
            options.Viewport = new() { Width = 800, Height = 600 };
            options.ColorScheme = "dark";
            options.ExtraHTTPHeaders = [new() { Name = "foo", Value = "bar" }];
        }
        var newContext = new BrowserNewContextParams();
        var launchPersistentContext = new BrowserTypeLaunchPersistentContextParams { UserDataDir = "dir" };
        Fill(newContext);
        Fill(launchPersistentContext);
        const string Options = "\"viewport\":{\"width\":800,\"height\":600},\"extraHTTPHeaders\":[{\"name\":\"foo\",\"value\":\"bar\"}],\"colorScheme\":\"dark\"";
        Assert.That(JsonSerializer.Serialize(FindValidator("Browser", "newContext", "Params")(newContext, string.Empty, ToWire)), Is.EqualTo("{" + Options + "}"));
        Assert.That(JsonSerializer.Serialize(FindValidator("BrowserType", "launchPersistentContext", "Params")(launchPersistentContext, string.Empty, ToWire)), Is.EqualTo("{\"userDataDir\":\"dir\"," + Options + "}"));
    }

    [DotNetTest]
    public async Task ShouldCallAndEmitThroughTheOwner()
    {
        var calls = new List<(string Method, object? Params, double Timeout)>();
        var channel = new ElementHandleChannel
        {
            _call = (method, @params, options) =>
            {
                calls.Add((method, @params, options.Timeout));
                // The API has an ElementHandleBoundingBoxResult too, and a type of an enclosing namespace wins over a using.
                return Task.FromResult<object?>(method == "boundingBox" ? new channels.ElementHandleBoundingBoxResult { Value = new() { X = 1, Y = 2, Width = 3, Height = 4 } } : null);
            },
        };

        var @params = new ElementHandleBoundingBoxParams();
        var result = await channel.BoundingBoxAsync(@params, new() { Signal = null, Timeout = 5 });
        Assert.That(result.Value!.Width, Is.EqualTo(3));
        // A method of JSHandleChannel, which ElementHandleChannel extends, and one without a result.
        await channel.DisposeAsync(new(), new() { Signal = null, Timeout = 0 });
        Assert.That(calls.Select(call => call.Method), Is.EqualTo(new[] { "boundingBox", "dispose" }));
        Assert.That(calls[0].Params, Is.SameAs(@params));
        Assert.That(calls[0].Timeout, Is.EqualTo(5));

        var previews = new List<string>();
        channel.PreviewUpdated += e => previews.Add(e.Preview);
        channel.Emit("previewUpdated", new JSHandlePreviewUpdatedEvent { Preview = "JSHandle@div" });
        channel.Emit("unknown", null);
        Assert.That(previews, Is.EqualTo(new[] { "JSHandle@div" }));

        // An event without parameters comes without params.
        var page = new PageChannel();
        int closed = 0;
        page.Close += e => closed += e == null ? 0 : 1;
        page.Emit("close", null);
        Assert.That(closed, Is.EqualTo(1));

        var exception = await Utils.ThrowsAsync<InvalidOperationException>(() => page.CloseAsync(new(), new() { Signal = null, Timeout = 0 }));
        Assert.That(exception!.Message, Is.EqualTo("Cannot call \"close\": the channel has no owner"));
    }

    [DotNetTest]
    public void ShouldHaveASchemeAndMetainfoForEveryMethodAndEvent()
    {
        var channels = typeof(Channel).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Channel))).ToList();
        Assert.That(channels.Count, Is.GreaterThan(30));
        int methods = 0;
        int events = 0;
        foreach (var channel in channels)
        {
            string type = channel.Name.Substring(0, channel.Name.Length - "Channel".Length);
            Assert.That(MaybeFindValidator(type, string.Empty, "Initializer"), Is.Not.Null, type);
            Assert.That(Channel.Create(type).GetType(), Is.EqualTo(channel));
            // A derived channel answers to the methods and the events of its base under its own name.
            foreach (var method in channel.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(method => method.GetParameters().FirstOrDefault()?.Name == "params"))
            {
                string name = char.ToLowerInvariant(method.Name[0]) + method.Name.Substring(1, method.Name.Length - 1 - "Async".Length);
                Assert.That(ProtocolMetainfo.GetMetainfo(type, name), Is.Not.Null, $"{type}.{name}");
                Assert.That(MaybeFindValidator(type, name, "Params"), Is.Not.Null, $"{type}.{name}");
                Assert.That(MaybeFindValidator(type, name, "Result"), Is.Not.Null, $"{type}.{name}");
                methods++;
            }
            foreach (var @event in channel.GetEvents(BindingFlags.Public | BindingFlags.Instance))
            {
                string name = char.ToLowerInvariant(@event.Name[0]) + @event.Name.Substring(1);
                Assert.That(MaybeFindValidator(type, name, "Event"), Is.Not.Null, $"{type}.{name}");
                events++;
            }
        }
        Assert.That(methods, Is.EqualTo(ProtocolMetainfo.MethodMetainfo.Count));
        Assert.That(events, Is.GreaterThan(60));

        Assert.That(ProtocolMetainfo.GetMetainfo("Disposable", "dispose")!.Internal, Is.True);
        Assert.That(ProtocolMetainfo.GetMetainfo("Frame", "click")!.Title, Is.EqualTo("Click"));
        Assert.That(ProtocolMetainfo.GetMetainfo("ElementHandle", "click")!.SlowMo, Is.True);
        Assert.That(ProtocolMetainfo.GetMetainfo("Frame", "nope"), Is.Null);
    }

    [DotNetTest]
    public void ShouldReadAndWriteEveryPropertyByItsWireName()
    {
        // The indexer of a protocol object is how a validator reads and writes it, so every
        // property has to be there under its name on the wire.
        var types = typeof(Channel).Assembly.GetTypes().Where(type => typeof(IProtocolObject).IsAssignableFrom(type) && type.IsClass).ToList();
        Assert.That(types.Count, Is.GreaterThan(600));
        int properties = 0;
        foreach (var type in types)
        {
            var constructor = type.GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(FromWire)]);
            var instance = (IProtocolObject)(constructor != null ? constructor.Invoke([default(FromWire)]) : Activator.CreateInstance(type)!);
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                string name = char.ToLowerInvariant(property.Name[0]) + property.Name.Substring(1);
                object value = Sample(property.PropertyType);
                instance[name] = value;
                Assert.That(property.GetValue(instance), Is.EqualTo(value), $"{type.Name}.{property.Name} is not written as \"{name}\"");
                Assert.That(instance[name], Is.EqualTo(value), $"{type.Name}.{property.Name} is not read as \"{name}\"");
                properties++;
            }
            Assert.That(instance["noSuchProperty"], Is.Null);
        }
        Assert.That(properties, Is.GreaterThan(1500));

        static object Sample(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type == typeof(string) || type == typeof(object))
            {
                return "sample";
            }
            if (type == typeof(byte[]))
            {
                return new byte[] { 1 };
            }
            if (type == typeof(int))
            {
                return 7;
            }
            if (type == typeof(double))
            {
                return 7.5;
            }
            if (type == typeof(bool))
            {
                return true;
            }
            var constructor = type.GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, [typeof(FromWire)]);
            return constructor != null ? constructor.Invoke([default(FromWire)]) : Activator.CreateInstance(type)!;
        }
    }
}
