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
using static Microsoft.Playwright.Protocol.ValidatorPrimitives;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Tests;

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

    [Test]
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
        Assert.AreEqual("""{"selector":"input","strict":true,"payloads":[{"name":"a.txt","buffer":"AQID"}]}""", JsonSerializer.Serialize(wire));

        var argument = new SerializedArgument { Value = new() { H = 0 }, Handles = [new JSHandleChannel { _object = "handle@1" }] };
        wire = Scheme["SerializedArgument"](argument, string.Empty, ToWire);
        Assert.AreEqual("""{"value":{"h":0},"handles":[{"guid":"handle@1"}]}""", JsonSerializer.Serialize(wire));
    }

    [Test]
    public void ShouldConvertAnObjectFromTheWire()
    {
        var json = Json("""{"mainFrame":{"guid":"frame@1"},"viewportSize":{"width":800,"height":600.0},"isClosed":false,"unknown":1}""");
        var initializer = (PageInitializer)FindValidator("Page", string.Empty, "Initializer")(json, string.Empty, FromWire)!;
        Assert.AreEqual("frame@1", initializer.MainFrame._object);
        Assert.AreEqual(800, initializer.ViewportSize!.Width);
        Assert.AreEqual(600, initializer.ViewportSize.Height);
        Assert.IsFalse(initializer.IsClosed);
        Assert.IsNull(initializer.Opener);

        var response = (APIResponse)Scheme["APIResponse"](Json("""{"fetchUid":"1","url":"u","status":200,"statusText":"OK","headers":[{"name":"n","value":"v"}],"responseEndTiming":1.5}"""), string.Empty, FromWire)!;
        Assert.AreEqual(200, response.Status);
        Assert.AreEqual("v", response.Headers[0].Value);
        Assert.AreEqual(1.5, response.ResponseEndTiming);

        var body = (ResponseBodyResult)FindValidator("Response", "body", "Result")(Json("""{"binary":"AQID"}"""), string.Empty, FromWire)!;
        Assert.AreEqual(new byte[] { 1, 2, 3 }, body.Binary);
        // A method without "returns" has nothing to convert.
        Assert.IsNull(FindValidator("Page", "close", "Result")(null, string.Empty, FromWire));
    }

    [Test]
    public void ShouldReportWhatDoesNotMatchTheScheme()
    {
        Assert.AreEqual("path: expected string, got undefined", Message(TString, null, ToWire));
        Assert.AreEqual("path: expected string, got number", Message(TString, 1, ToWire));
        Assert.AreEqual("path: expected string, got object", Message(TString, Json("null"), FromWire));
        Assert.AreEqual("path: expected boolean, got string", Message(TBoolean, "true", ToWire));
        Assert.AreEqual("path: expected integer, got string", Message(TInt, Json("\"1\""), FromWire));
        Assert.AreEqual("path: expected integer, got float 1.5", Message(TInt, 1.5, ToWire));
        Assert.AreEqual("path: expected integer, got float 1.5", Message(TInt, Json("1.5"), FromWire));
        Assert.AreEqual("path: expected 32-bit integer, got 4294967296", Message(TInt, Json("4294967296"), FromWire));
        Assert.AreEqual("path: expected float, got boolean", Message(TFloat, true, ToWire));
        Assert.AreEqual("path: expected float, got NaN", Message(TFloat, double.NaN, ToWire));
        Assert.AreEqual("path: expected float, got -Infinity", Message(TFloat, float.NegativeInfinity, ToWire));
        Assert.AreEqual("path: expected Buffer, got string", Message(TBinary, "AQID", ToWire));
        Assert.AreEqual("path: expected base64-encoded buffer, got number", Message(TBinary, Json("1"), FromWire));
        Assert.AreEqual("path: expected undefined, got string", Message(TUndefined, "x", ToWire));
        Assert.AreEqual("path: expected array, got string", Message(TArray<string>(TString), "x", ToWire));
        Assert.AreEqual("path[1]: expected string, got number", Message(TArray<string>(TString), Json("[\"a\", 1]"), FromWire));
        Assert.AreEqual("path: expected one of (a|b)", Message(TEnum(["a", "b"]), "c", ToWire));
        Assert.AreEqual("path: expected object, got null", Message(Scheme["Point"], Json("null"), FromWire));
        Assert.AreEqual("path: expected object, got undefined", Message(Scheme["Point"], null, ToWire));
        Assert.AreEqual("path: expected object, got number", Message(Scheme["Point"], 1, ToWire));
        Assert.AreEqual("path.y: expected float, got undefined", Message(Scheme["Point"], Json("""{"x":1}"""), FromWire));
        // An array is not an object, where upstream takes it: "typeof [] === 'object'".
        Assert.AreEqual("path: expected object, got object", Message(Scheme["Point"], Json("[]"), FromWire));
        // Only undefined is "not set", null is a value.
        Assert.AreEqual("path: expected string, got object", Message(TOptional(TString), Json("null"), FromWire));
        Assert.AreEqual("path: unknown type \"Nope\"", Message(TType("Nope"), 1, ToWire));
        var exception = Assert.Throws<ValidationException>(() => FindValidator("Page", "nope", "Params"));
        Assert.AreEqual("Unknown scheme for Params: Page.nope", exception.Message);

        // A number is whatever C# number it comes as, an integer is an int once it is read.
        Assert.AreEqual(1.0, TFloat(1, string.Empty, ToWire));
        Assert.AreEqual(2L, TInt(2L, string.Empty, ToWire));
        Assert.AreEqual(3.0, TInt(3.0, string.Empty, ToWire));
        Assert.IsInstanceOf<int>(TInt(Json("3.0"), string.Empty, FromWire));
        Assert.IsNull(TOptional(TString)(null, string.Empty, ToWire));
    }

    [Test]
    public void ShouldPassJsonAsItIs()
    {
        var value = new Dictionary<string, object> { ["expression"] = "1 + 2" };
        var wire = (Dictionary<string, object?>)FindValidator("CDPSession", "send", "Params")(new CDPSessionSendParams { Method = "Runtime.evaluate", Params = value }, string.Empty, ToWire)!;
        Assert.AreSame(value, wire["params"]);

        var result = (CDPSessionSendResult)FindValidator("CDPSession", "send", "Result")(Json("""{"result":{"value":3}}"""), string.Empty, FromWire)!;
        Assert.AreEqual("""{"value":3}""", ((JsonElement)result.Result!).GetRawText());
        result = (CDPSessionSendResult)FindValidator("CDPSession", "send", "Result")(Json("""{"result":null}"""), string.Empty, FromWire)!;
        Assert.AreEqual(JsonValueKind.Null, ((JsonElement)result.Result!).ValueKind);
    }

    [Test]
    public void ShouldTakeADictionaryForAnObject()
    {
        // What "(this._channel as any).updateSubscription({ event, enabled })" passes upstream.
        var @params = new Dictionary<string, object?> { ["event"] = "console", ["enabled"] = true, ["extra"] = 1, ["__testHookKeep"] = "kept" };
        object? wire = FindValidator("Page", "updateSubscription", "Params")(@params, string.Empty, ToWire);
        Assert.AreEqual("""{"event":"console","enabled":true,"__testHookKeep":"kept"}""", JsonSerializer.Serialize(wire));
        @params["event"] = "nope";
        var exception = Assert.Throws<ValidationException>(() => FindValidator("Page", "updateSubscription", "Params")(@params, string.Empty, ToWire));
        StringAssert.StartsWith("event: expected one of (console|dialog|", exception.Message);
    }

    [Test]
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
        Assert.AreEqual("{" + Options + "}", JsonSerializer.Serialize(FindValidator("Browser", "newContext", "Params")(newContext, string.Empty, ToWire)));
        Assert.AreEqual("{" + Options + ",\"userDataDir\":\"dir\"}", JsonSerializer.Serialize(FindValidator("BrowserType", "launchPersistentContext", "Params")(launchPersistentContext, string.Empty, ToWire)));
    }

    [Test]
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
        Assert.AreEqual(3, result.Value!.Width);
        // A method of JSHandleChannel, which ElementHandleChannel extends, and one without a result.
        await channel.DisposeAsync(new(), new() { Signal = null, Timeout = 0 });
        Assert.AreEqual(new[] { "boundingBox", "dispose" }, calls.Select(call => call.Method));
        Assert.AreSame(@params, calls[0].Params);
        Assert.AreEqual(5, calls[0].Timeout);

        var previews = new List<string>();
        channel.PreviewUpdated += e => previews.Add(e.Preview);
        channel.Emit("previewUpdated", new JSHandlePreviewUpdatedEvent { Preview = "JSHandle@div" });
        channel.Emit("unknown", null);
        Assert.AreEqual(new[] { "JSHandle@div" }, previews);

        // An event without parameters comes without params.
        var page = new PageChannel();
        int closed = 0;
        page.Close += e => closed += e == null ? 0 : 1;
        page.Emit("close", null);
        Assert.AreEqual(1, closed);

        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => page.CloseAsync(new(), new() { Signal = null, Timeout = 0 }));
        Assert.AreEqual("Cannot call \"close\": the channel has no owner", exception!.Message);
    }

    [Test]
    public void ShouldHaveASchemeAndMetainfoForEveryMethodAndEvent()
    {
        var channels = typeof(Channel).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(Channel))).ToList();
        Assert.Greater(channels.Count, 30);
        int methods = 0;
        int events = 0;
        foreach (var channel in channels)
        {
            string type = channel.Name.Substring(0, channel.Name.Length - "Channel".Length);
            Assert.NotNull(MaybeFindValidator(type, string.Empty, "Initializer"), type);
            Assert.AreEqual(channel, Channel.Create(type).GetType());
            // A derived channel answers to the methods and the events of its base under its own name.
            foreach (var method in channel.GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(method => method.GetParameters().FirstOrDefault()?.Name == "params"))
            {
                string name = char.ToLowerInvariant(method.Name[0]) + method.Name.Substring(1, method.Name.Length - 1 - "Async".Length);
                Assert.NotNull(ProtocolMetainfo.GetMetainfo(type, name), $"{type}.{name}");
                Assert.NotNull(MaybeFindValidator(type, name, "Params"), $"{type}.{name}");
                Assert.NotNull(MaybeFindValidator(type, name, "Result"), $"{type}.{name}");
                methods++;
            }
            foreach (var @event in channel.GetEvents(BindingFlags.Public | BindingFlags.Instance))
            {
                string name = char.ToLowerInvariant(@event.Name[0]) + @event.Name.Substring(1);
                Assert.NotNull(MaybeFindValidator(type, name, "Event"), $"{type}.{name}");
                events++;
            }
        }
        Assert.AreEqual(ProtocolMetainfo.MethodMetainfo.Count, methods);
        Assert.Greater(events, 60);

        Assert.IsTrue(ProtocolMetainfo.GetMetainfo("Disposable", "dispose")!.Internal);
        Assert.AreEqual("Click", ProtocolMetainfo.GetMetainfo("Frame", "click")!.Title);
        Assert.IsTrue(ProtocolMetainfo.GetMetainfo("ElementHandle", "click")!.SlowMo);
        Assert.IsNull(ProtocolMetainfo.GetMetainfo("Frame", "nope"));
    }

    [Test]
    public void ShouldReadAndWriteEveryPropertyByItsWireName()
    {
        // The indexer of a protocol object is how a validator reads and writes it, so every
        // property has to be there under its name on the wire.
        var types = typeof(Channel).Assembly.GetTypes().Where(type => typeof(IProtocolObject).IsAssignableFrom(type) && type.IsClass).ToList();
        Assert.Greater(types.Count, 600);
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
                Assert.AreEqual(value, property.GetValue(instance), $"{type.Name}.{property.Name} is not written as \"{name}\"");
                Assert.AreEqual(value, instance[name], $"{type.Name}.{property.Name} is not read as \"{name}\"");
                properties++;
            }
            Assert.IsNull(instance["noSuchProperty"]);
        }
        Assert.Greater(properties, 1500);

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
