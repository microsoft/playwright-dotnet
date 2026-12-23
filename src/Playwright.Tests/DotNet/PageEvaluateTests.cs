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

using System.Dynamic;
using System.Text.Json;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>page.evaluate()</c> that upstream does not have.</summary>
public class PageEvaluateTests : UpstreamPageTest
{
    // See https://github.com/microsoft/playwright-dotnet/pull/1156
    [DotNetTest]
    public async Task ShouldTreatEcma2020AsFunctions()
    {
        Assert.That(await Page.EvaluateAsync<string>(@"() => {
            const person = { name: 'dario' };
            return person?.name;
        }"), Is.EqualTo("dario"));
    }

    [DotNetTest]
    public async Task ShouldReadFloat16ArrayAsSinglePrecisionNumbers()
    {
        var result = await Page.EvaluateAsync<object>(@"() => new Float16Array(
            new Uint16Array([0x0000, 0x8000, 0x0001, 0x8001, 0x03ff, 0x0400, 0x3c00, 0x7bff, 0x7c00, 0xfc00, 0x7e00]).buffer)");
        Assert.That(result, Is.TypeOf<float[]>());
        var numbers = (float[])result;
        Assert.That(numbers, Is.EqualTo(new[]
        {
            0f, -0f, (float)Math.Pow(2, -24), (float)-Math.Pow(2, -24),
            (float)(1023 * Math.Pow(2, -24)), (float)Math.Pow(2, -14),
            1f, 65504f, float.PositiveInfinity, float.NegativeInfinity, float.NaN,
        }));
        Assert.That(BitConverter.SingleToInt32Bits(numbers[0]), Is.Zero);
        Assert.That(BitConverter.SingleToInt32Bits(numbers[1]), Is.EqualTo(int.MinValue));
    }

    [DotNetTest]
    public async Task ShouldRoundtripGuid()
    {
        {
            var guid = Guid.Parse("{08d15efd-bd4f-4244-b46e-2238964e0e36}");
            var result = await Page.EvaluateAsync<Guid>("guid => guid", guid);
            Assert.That(result, Is.EqualTo(guid));
        }
        {
            var guid = Guid.Parse("08d15efd-bd4f-4244-b46e-2238964e0e36");
            var result = await Page.EvaluateAsync<Guid>("guid => guid", guid);
            Assert.That(result, Is.EqualTo(guid));
        }
    }

    [DotNetTest]
    public async Task ShouldSerializeEnumProperty()
    {
        int result = await Page.EvaluateAsync<int>("a => a.TestEnum", new ClassWithEnumProperty());
        Assert.That(result, Is.EqualTo(1));
    }

    private class ClassWithEnumProperty
    {
        public TestEnum TestEnum { get; set; } = TestEnum.Test;
    }

    private enum TestEnum
    {
        Test = 1
    }

    [DotNetTest]
    public async Task ShouldAllowJsonElementWhenDeserializing()
    {
        JsonElement? result = null;

        result = await Page.EvaluateAsync<JsonElement?>("() => [{a:1,b:2},{a:1,b:2}]"); // list
        Assert.That(result.ToString(), Is.EqualTo("[{\"$id\":\"1\",\"a\":1,\"b\":2},{\"$id\":\"2\",\"a\":1,\"b\":2}]"));
        result = await Page.EvaluateAsync<JsonElement>("() => [{a:1,b:2},{a:1,b:2}]");
        Assert.That(result.ToString(), Is.EqualTo("[{\"$id\":\"1\",\"a\":1,\"b\":2},{\"$id\":\"2\",\"a\":1,\"b\":2}]"));

        result = await Page.EvaluateAsync<JsonElement?>("() => ({a:1,b:2})"); // object
        Assert.That(result.ToString(), Is.EqualTo("{\"$id\":\"1\",\"a\":1,\"b\":2}"));
        result = await Page.EvaluateAsync<JsonElement>("() => ({a:1,b:2})");
        Assert.That(result.ToString(), Is.EqualTo("{\"$id\":\"1\",\"a\":1,\"b\":2}"));

        result = await Page.EvaluateAsync<JsonElement?>("() => 42"); // number
        Assert.That(result.ToString(), Is.EqualTo("42"));
        result = await Page.EvaluateAsync<JsonElement>("() => 42");
        Assert.That(result.ToString(), Is.EqualTo("42"));

        result = await Page.EvaluateAsync<JsonElement?>("() => 'kek'"); // string
        Assert.That(result.ToString(), Is.EqualTo("kek"));
        result = await Page.EvaluateAsync<JsonElement>("() => 'kek'");
        Assert.That(result.ToString(), Is.EqualTo("kek"));

        result = await Page.EvaluateAsync<JsonElement?>("() => null"); // null
        Assert.That(result, Is.Null);
        result = await Page.EvaluateAsync<JsonElement>("() => null");
        Assert.That(result, Is.Not.Null);
        Assert.That(result.Value.ValueKind, Is.EqualTo(JsonValueKind.Null));

        result = await Page.EvaluateAsync<JsonElement?>("() => undefined"); // undefined
        Assert.That(result, Is.Null);
        result = await Page.EvaluateAsync<JsonElement>("() => undefined");
        Assert.That(result, Is.Not.Null);
        Assert.That(result.Value.ValueKind, Is.EqualTo(JsonValueKind.Null));
    }

    private class Shape
    {
        public int Width { get; set; } = default!;
        public int Height { get; set; } = default!;
    }

    [DotNetTest]
    public async Task ShouldParseTypeProperties()
    {
        var result = await Page.EvaluateAsync<Shape>("() => ({ width: 600, height: 400 })");
        Assert.That(result.Width, Is.EqualTo(600));
        Assert.That(result.Height, Is.EqualTo(400));
    }

    private record ShapeRecord(int Width, int Height);

    [DotNetTest]
    public async Task ShouldParseRecordProperties()
    {
        var exception = await ThrowsAsync<PlaywrightException>(() => Page.EvaluateAsync<ShapeRecord>("() => ({ width: 600, height: 400 })"));
        Assert.That(exception.InnerException, Is.InstanceOf<MissingMethodException>());
    }

    [DotNetTest]
    public async Task ShouldParseDictionary()
    {
        var strings = await Page.EvaluateAsync<Dictionary<string, string>>("() => ({ a: '1', b: '2' })");
        Assert.That(strings.Count, Is.EqualTo(2));
        Assert.That(strings["a"], Is.EqualTo("1"));
        Assert.That(strings["b"], Is.EqualTo("2"));

        var objects = await Page.EvaluateAsync<Dictionary<string, object>>("() => ({ a: '1', b: { c: '3' } })");
        Assert.That(objects.Count, Is.EqualTo(2));
        Assert.That(objects["a"], Is.EqualTo("1"));
        dynamic nestedObject = objects["b"];
        Assert.That(nestedObject.c, Is.EqualTo("3"));

        var nested = await Page.EvaluateAsync<Dictionary<string, Dictionary<string, string>>>("() => ({ outer: { inner: '1' } })");
        Assert.That(nested["outer"]["inner"], Is.EqualTo("1"));

        var numbers = await Page.EvaluateAsync<Dictionary<string, int>>("() => ({ a: 1, b: 2 })");
        Assert.That(numbers["a"], Is.EqualTo(1));
        Assert.That(numbers["b"], Is.EqualTo(2));

        var intKeys = await Page.EvaluateAsync<Dictionary<int, string>>("() => ({ 7: 'seven' })");
        Assert.That(intKeys[7], Is.EqualTo("seven"));

        var cases = await Page.EvaluateAsync<Dictionary<string, string>>("() => ({ A: 'upper', a: 'lower' })");
        Assert.That(cases.Count, Is.EqualTo(2));
        Assert.That(cases["A"], Is.EqualTo("upper"));
        Assert.That(cases["a"], Is.EqualTo("lower"));
    }

    [DotNetTest]
    public async Task ShouldThrowWhenEvaluatingDictionaryInterface()
    {
        var exception = await ThrowsAsync<PlaywrightException>(() => Page.EvaluateAsync<IDictionary<string, string>>("() => ({ a: '1' })"));
        Assert.That(exception.Message, Does.Contain("Return type mismatch"));
    }

    private class ShapeWithFields
    {
        public static int Count;
        public int Width = 0;
        public int Height = 0;
    }

    [DotNetTest]
    public async Task ShouldParsePublicFields()
    {
        ShapeWithFields.Count = 0;
        var result = await Page.EvaluateAsync<ShapeWithFields>("() => ({ width: 600, height: 400, count: 5, depth: 1 })");
        Assert.That(result.Width, Is.EqualTo(600));
        Assert.That(result.Height, Is.EqualTo(400));
        Assert.That(ShapeWithFields.Count, Is.EqualTo(0));
    }

    // See https://github.com/microsoft/playwright-dotnet/issues/3437
    [DotNetTest]
    public async Task ShouldTransferMessagesLargerThanTheReadBuffer()
    {
        // 3 MB of text that differs at every position, so that a chunk lost, repeated or put
        // out of order while the message is read from the driver would show. Its size is not
        // a multiple of the read buffer, and it goes both ways.
        var expected = string.Join("|", Enumerable.Range(0, 300_001).Select(i => i.ToString("D9", System.Globalization.CultureInfo.InvariantCulture)));
        var fromPage = await Page.EvaluateAsync<string>("() => Array.from({ length: 300001 }, (_, i) => String(i).padStart(9, '0')).join('|')");
        Assert.That(fromPage, Is.EqualTo(expected));
        var echoed = await Page.EvaluateAsync<string>("s => s", expected);
        Assert.That(echoed, Is.EqualTo(expected));
    }

    [DotNetTest]
    public async Task ShouldReturnAnArrayThatHoldsItself()
    {
        var typed = await Page.EvaluateAsync<object[]>("() => { const a = [1]; a.push(a); return a; }");
        Assert.That(typed[0], Is.EqualTo(1d));
        Assert.That(typed[1], Is.SameAs(typed));

        var json = await Page.EvaluateAsync("() => { const a = [1]; a.push(a); return a; }");
        Assert.That(json.ToString(), Is.EqualTo("{\"$id\":\"1\",\"$values\":[1,{\"$ref\":\"1\"}]}"));

        json = await Page.EvaluateAsync("() => { const a = [1]; return { a, b: [a, a] }; }");
        Assert.That(json.ToString(), Is.EqualTo("{\"$id\":\"1\",\"a\":[1],\"b\":[[1],[1]]}"));

        // An array that holds itself through an object is written as before.
        json = await Page.EvaluateAsync("() => { const a = []; a.push({ a }); return a; }");
        Assert.That(json.ToString(), Is.EqualTo("[{\"$id\":\"1\",\"a\":[{\"$ref\":\"1\"}]}]"));

        json = await Page.EvaluateAsync("() => { const a = [], b = [a]; a.push({ b }, b); return a; }");
        Assert.That(json.ToString(), Is.EqualTo("{\"$id\":\"1\",\"$values\":[{\"$id\":\"2\",\"b\":{\"$id\":\"3\",\"$values\":[{\"$ref\":\"1\"}]}},{\"$ref\":\"3\"}]}"));
    }

    [DotNetTest]
    public async Task ShouldSerializeADictionaryOfObjectsWithStringKeysAsAnObject()
    {
        string result = await Page.EvaluateAsync<string>("a => JSON.stringify(a)", new Dictionary<object, object> { ["a"] = 1, ["b"] = "c" });
        Assert.That(result, Is.EqualTo("{\"a\":1,\"b\":\"c\"}"));
        result = await Page.EvaluateAsync<string>("a => JSON.stringify(a)", new Dictionary<string, object>());
        Assert.That(result, Is.EqualTo("{}"));
    }

    [DotNetTest]
    public async Task ShouldKeepTheNameAndTheMessageOfAnErrorThatGoesBackToThePage()
    {
        var error = await Page.EvaluateAsync<Exception>("() => new TypeError('boom')");
        string result = await Page.EvaluateAsync<string>("e => e.name + '|' + e.message", error);
        Assert.That(result, Is.EqualTo("TypeError|boom"));
    }

    [DotNetTest]
    public async Task ShouldThrowForADateThatDateTimeCanNotHold()
    {
        var exception = await ThrowsAsync<PlaywrightException>(() => Page.EvaluateAsync<DateTime>("() => new Date(8.64e15)"));
        Assert.That(exception.Message, Does.Contain("+275760-09-13T00:00:00.000Z"));
        exception = await ThrowsAsync<PlaywrightException>(() => Page.EvaluateAsync("() => ({ date: new Date(-8.64e15) })"));
        Assert.That(exception.Message, Does.Contain("-271821-04-20T00:00:00.000Z"));
    }

    [DotNetTest]
    public async Task ShouldConvertABigIntToAnIntegerWithoutLosingDigits()
    {
        Assert.That(await Page.EvaluateAsync<long>("() => 9007199254740993n"), Is.EqualTo(9007199254740993L));
        Assert.That(await Page.EvaluateAsync<ulong>("() => 18446744073709551615n"), Is.EqualTo(ulong.MaxValue));
        Assert.That(await Page.EvaluateAsync<decimal>("() => 79228162514264337593543950335n"), Is.EqualTo(79228162514264337593543950335m));
        Assert.That(await Page.EvaluateAsync<int>("() => 42n"), Is.EqualTo(42));
        Assert.That(await Page.EvaluateAsync<double>("() => 42n"), Is.EqualTo(42d));
        var exception = await ThrowsAsync<PlaywrightException>(() => Page.EvaluateAsync<int>("() => 9007199254740993n"));
        Assert.That(exception.Message, Does.Contain("Return type mismatch"));
    }

    [DotNetTest]
    public async Task ShouldProperlySerializeNullFields()
    {
        dynamic result = await Page.EvaluateAsync<ExpandoObject>("() => ({ a: null})");
        Assert.That(result.a, Is.Null);
    }
}
