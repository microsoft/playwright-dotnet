/*
 * Copyright (c) Microsoft Corporation.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 * http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Tasks;
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

// Port of packages/playwright-core/src/client/fetch.ts.
// .NET: FetchOptions is APIRequestContextOptions and NewContextOptions is
// APIRequestNewContextOptions, the options classes of the API.

internal class APIRequest : IAPIRequest
{
    private readonly Playwright _playwright;
    internal readonly HashSet<APIRequestContext> _contexts = new();

    internal APIRequest(Playwright playwright)
    {
        _playwright = playwright;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIRequestContext> NewContextAsync(APIRequestNewContextOptions? options = default) => _playwright.RunOnDispatcherAsync<IAPIRequestContext>(async () =>
    {
        options = new APIRequestNewContextOptions(options ?? new());
        await _playwright._instrumentation.RunBeforeCreateRequestContextAsync(options).ConfigureAwait(false);
        await _playwright._connection.Dispatcher.SwitchTo();
        // .NET: a storage state is a JSON string, StorageState, or a file, StorageStatePath.
        string? storageStateJson = !string.IsNullOrEmpty(options.StorageState) ? options.StorageState : null;
        if (storageStateJson == null && !string.IsNullOrEmpty(options.StorageStatePath))
        {
            string storageStatePath = options.StorageStatePath!;
            storageStateJson = await Task.Run(() => File.ReadAllText(storageStatePath)).ConfigureAwait(false);
            await _playwright._connection.Dispatcher.SwitchTo();
        }
        var storageState = storageStateJson != null ? Fetch.ParseStorageState(storageStateJson) : null;
        // .NET: the certificates are read from files, so they are read before the params are
        // made, and the method switches back to the dispatcher thread.
        var clientCertificates = await BrowserContext.ToClientCertificatesProtocolAsync(options.ClientCertificates).ConfigureAwait(false);
        await _playwright._connection.Dispatcher.SwitchTo();
        var context = APIRequestContext.From((await _playwright._channel.NewRequestAsync(
            new()
            {
                BaseURL = options.BaseURL,
                UserAgent = options.UserAgent,
                IgnoreHTTPSErrors = options.IgnoreHTTPSErrors,
                FailOnStatusCode = options.FailOnStatusCode,
                MaxRedirects = options.MaxRedirects,
                Proxy = options.Proxy != null ? new channels.PlaywrightNewRequestParamsProxy { Server = options.Proxy.Server, Bypass = options.Proxy.Bypass, Username = options.Proxy.Username, Password = options.Proxy.Password } : null,
                ExtraHTTPHeaders = options.ExtraHTTPHeaders != null ? Headers.HeadersObjectToArray(options.ExtraHTTPHeaders) : null,
                StorageState = storageState,
                TracesDir = _playwright._defaultLaunchOptions?.TracesDir, // We do not expose tracesDir in the API, so do not allow options to accidentally override it.
                ClientCertificates = clientCertificates,
                HttpCredentials = BrowserContext.ToHttpCredentialsProtocol(options.HttpCredentials, options.HttpCredentialsList),
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false)).Request);
        _contexts.Add(context);
        context._request = this;
        context._timeoutSettings.SetDefaultTimeout(options.Timeout ?? _playwright._defaultContextTimeout);
        context._tracing._tracesDir = _playwright._defaultLaunchOptions?.TracesDir;
        await context._instrumentation.RunAfterCreateRequestContextAsync(context).ConfigureAwait(false);
        return context;
    });
}

internal class APIRequestContext : ChannelOwner<channels.APIRequestContextChannel, channels.APIRequestContextInitializer>, IAPIRequestContext
{
    internal APIRequest? _request;
    internal readonly Tracing _tracing;
    private string? _closeReason;
    internal TimeoutSettings _timeoutSettings;

    internal static APIRequestContext From(channels.APIRequestContextChannel channel)
    {
        return (APIRequestContext)channel._object!;
    }

    internal APIRequestContext(ChannelOwner parent, string type, string guid, channels.APIRequestContextInitializer initializer) : base(parent, type, guid, initializer)
    {
        _tracing = Impl.Tracing.From(initializer.Tracing);
        _timeoutSettings = new TimeoutSettings();
    }

    // .NET: the "tracing" field of upstream. The property has the type of the interface.
    public ITracing Tracing => _tracing;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await DisposeAsync(null).ConfigureAwait(false);
    }

    // .NET: dispose(options) of upstream. IAPIRequestContext has the DisposeAsync() of
    // IAsyncDisposable only, and BrowserContext passes the reason.
    internal Task DisposeAsync(string? reason) => RunOnDispatcherAsync(async () =>
    {
        _closeReason = reason;
        await _instrumentation.RunBeforeCloseRequestContextAsync(this).ConfigureAwait(false);
        await _connection.Dispatcher.SwitchTo();
        await _tracing.ExportAllHarsAsync().ConfigureAwait(false);
        try
        {
            await _channel.DisposeAsync(new() { Reason = reason }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            if (Errors.IsTargetClosedError(e))
            {
                return;
            }
            throw;
        }
        _tracing.ResetStackCounter();
        _request?._contexts.Remove(this);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync()
        => CookiesAsync(Array.Empty<string>());

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(string urls)
        => CookiesAsync(string.IsNullOrEmpty(urls) ? Array.Empty<string>() : new[] { urls });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<IReadOnlyList<BrowserContextCookiesResult>> CookiesAsync(IEnumerable<string> urls)
    {
        var result = await _channel.CookiesAsync(new() { Urls = (urls ?? Array.Empty<string>()).ToList() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Cookies.Select(cookie => new BrowserContextCookiesResult
        {
            Name = cookie.Name,
            Value = cookie.Value,
            Domain = cookie.Domain,
            Path = cookie.Path,
            Expires = (float)cookie.Expires,
            HttpOnly = cookie.HttpOnly,
            Secure = cookie.Secure,
            SameSite = cookie.SameSite.ToEnum<SameSiteAttribute>(),
            PartitionKey = cookie.PartitionKey,
        }).ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task AddCookiesAsync(IEnumerable<Cookie> cookies)
    {
        await _channel.AddCookiesAsync(
            new()
            {
                Cookies = cookies.Select(cookie => new channels.SetNetworkCookie
                {
                    Name = cookie.Name,
                    Value = cookie.Value,
                    Url = cookie.Url,
                    Domain = cookie.Domain,
                    Path = cookie.Path,
                    Expires = cookie.Expires.ToDouble(),
                    HttpOnly = cookie.HttpOnly,
                    Secure = cookie.Secure,
                    SameSite = cookie.SameSite.ToValueString(),
                    PartitionKey = cookie.PartitionKey,
                }).ToList(),
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task ClearCookiesAsync(APIRequestContextClearCookiesOptions? options = default)
    {
        // .NET: toClearCookiesParams() of network.ts makes the params of BrowserContext, which
        // are another class here, so the same properties are written out.
        await _channel.ClearCookiesAsync(
            new()
            {
                Name = options?.Name ?? options?.NameString,
                NameRegexSource = options?.NameRegex?.GetSourceAndFlags().Source,
                NameRegexFlags = options?.NameRegex?.GetSourceAndFlags().Flags,
                Domain = options?.Domain ?? options?.DomainString,
                DomainRegexSource = options?.DomainRegex?.GetSourceAndFlags().Source,
                DomainRegexFlags = options?.DomainRegex?.GetSourceAndFlags().Flags,
                Path = options?.Path ?? options?.PathString,
                PathRegexSource = options?.PathRegex?.GetSourceAndFlags().Source,
                PathRegexFlags = options?.PathRegex?.GetSourceAndFlags().Flags,
            },
            TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> DeleteAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "DELETE" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> HeadAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "HEAD" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> GetAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "GET" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> PatchAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "PATCH" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> PostAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "POST" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> PutAsync(string url, APIRequestContextOptions? options = default)
        => FetchAsync(url, new APIRequestContextOptions(options ?? new()) { Method = "PUT" });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> FetchAsync(string urlOrRequest, APIRequestContextOptions? options = default) => WrapApiCallAsync(async () =>
    {
        return await InnerFetchAsync(urlOrRequest, null, options).ConfigureAwait(false);
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<IAPIResponse> FetchAsync(IRequest urlOrRequest, APIRequestContextOptions? options = default) => WrapApiCallAsync(async () =>
    {
        return await InnerFetchAsync(null, urlOrRequest, options).ConfigureAwait(false);
    });

    // .NET: "url" and "request" of the options of upstream are parameters, the options class
    // of the API does not have them.
    internal async Task<IAPIResponse> InnerFetchAsync(string? url, IRequest? request, APIRequestContextOptions? options)
    {
        options ??= new();
        if (!string.IsNullOrEmpty(_closeReason))
        {
            throw new TargetClosedException(_closeReason);
        }
        if (request == null && url == null)
        {
            throw new PlaywrightException("First argument must be either URL string or Request");
        }
        // .NET: the union of "data" is a member per alternative, Data and DataString for a
        // string, DataByte for a Buffer and DataObject for a Serializable.
        string? dataString = options.Data ?? options.DataString;
        bool hasData = dataString != null || options.DataByte != null || options.DataObject != null;
        if ((hasData ? 1 : 0) + (options.Form == null ? 0 : 1) + (options.Multipart == null ? 0 : 1) > 1)
        {
            throw new PlaywrightException("Only one of 'Data', 'Form' or 'Multipart' can be specified");
        }
        if (!(options.MaxRedirects == null || options.MaxRedirects >= 0))
        {
            throw new PlaywrightException("'MaxRedirects' must be greater than or equal to '0'");
        }
        if (!(options.MaxRetries == null || options.MaxRetries >= 0))
        {
            throw new PlaywrightException("'MaxRetries' must be greater than or equal to '0'");
        }
        url ??= request!.Url;
        string? method = !string.IsNullOrEmpty(options.Method) ? options.Method : request?.Method;
        string? encodedParams = null;
        // .NET: a string is ParamsString. There is no URLSearchParams, a list of pairs is Params.
        if (options.ParamsString != null)
        {
            encodedParams = options.ParamsString;
        }
        // Cannot call allHeaders() here as the request may be paused inside route handler.
        var headersObj = options.Headers ?? request?.Headers;
        var headers = headersObj != null ? Headers.HeadersObjectToArray(headersObj) : null;
        string? jsonData = null;
        List<channels.NameValue>? formData = null;
        List<channels.FormField>? multipartData = null;
        byte[]? postDataBuffer = null;
        if (hasData)
        {
            if (dataString != null)
            {
                if (Fetch.IsJsonContentType(headers))
                {
                    jsonData = Fetch.IsJsonParsable(dataString) ? dataString : Fetch.JsonStringify(dataString);
                }
                else
                {
                    postDataBuffer = Encoding.UTF8.GetBytes(dataString);
                }
            }
            else if (options.DataByte != null)
            {
                postDataBuffer = options.DataByte;
            }
            else
            {
                // .NET: DataObject is any object, so there is no "Unexpected 'data' type".
                jsonData = Fetch.JsonStringify(options.DataObject);
            }
        }
        else if (options.Form != null)
        {
            // .NET: the form is always a FormData, an object with the fields has no counterpart.
            formData = new();
            foreach (var (name, value, _) in ((FormData)options.Form).Entries())
            {
                if (value == null)
                {
                    // .NET: the message of the .NET client, 'Expected string for options.form["name"], found File...' upstream.
                    throw new PlaywrightException("Form requests don't support file payloads, use Multipart=formData instead.");
                }
                formData.Add(new() { Name = name, Value = value });
            }
        }
        else if (options.Multipart != null)
        {
            multipartData = new();
            // .NET: the same here, and a file of a FormData is a FilePayload.
            var form = (FormData)options.Multipart;
            foreach (var (name, value, file) in form.Entries())
            {
                if (value != null)
                {
                    multipartData.Add(new() { Name = name, Value = value });
                }
                else
                {
                    multipartData.Add(new() { Name = name, File = Fetch.FilePayloadToJson(file!) });
                }
            }
        }
        if (postDataBuffer == null && jsonData == null && formData == null && multipartData == null)
        {
            postDataBuffer = request?.PostDataBuffer;
        }
        // .NET: no "__testHookLookup", it is for the tests of upstream.
        var result = await _channel.FetchAsync(
            new()
            {
                Url = url,
                Params = Fetch.ObjectToArray(options.Params),
                EncodedParams = encodedParams,
                Method = method,
                Headers = headers,
                PostData = postDataBuffer,
                JsonData = jsonData,
                FormData = formData,
                MultipartData = multipartData,
                FailOnStatusCode = options.FailOnStatusCode,
                IgnoreHTTPSErrors = options.IgnoreHTTPSErrors,
                MaxRedirects = options.MaxRedirects,
                MaxRetries = options.MaxRetries,
            },
            _timeoutSettings.Timeout(options.Timeout)).ConfigureAwait(false);
        return new APIResponse(this, result.Response);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> StorageStateAsync(APIRequestContextStorageStateOptions? options = default)
    {
        var state = await _channel.StorageStateAsync(new() { IndexedDB = options?.IndexedDB, Opfs = options?.Opfs }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        // .NET: a storage state is a JSON string. The method returns the text that it writes to the file.
        string json = Fetch.StringifyStorageState(state, ValidatorToWireContext());
        string? path = options?.Path;
        if (!string.IsNullOrEmpty(path))
        {
            await FileUtils.MkdirIfNeededAsync(path!).ConfigureAwait(false);
            await Task.Run(() => File.WriteAllText(path, json)).ConfigureAwait(false);
        }
        return json;
    }

    // .NET: upstream takes the FormData of Node.js, here the context makes one.
    public IFormData CreateFormData()
    {
        return new FormData();
    }
}

internal class APIResponse : IAPIResponse
{
    private readonly channels.APIResponse _initializer;
    private readonly RawHeaders _headers;
    internal readonly APIRequestContext _request;
    internal readonly string _apiName = "APIResponse";

    internal APIResponse(APIRequestContext context, channels.APIResponse initializer)
    {
        _request = context;
        _initializer = initializer;
        _headers = new RawHeaders(_initializer.Headers);
    }

    // .NET: "this[inspect.custom]" of upstream.
    public override string ToString()
    {
        return Inspect();
    }

    internal async Task<TResult> WrapApiCallAsync<TResult>(Func<Task<TResult>> func, ApiCallOptions? options = null)
    {
        return await _request.WrapApiCallAsync(func, options).ConfigureAwait(false);
    }

    public bool Ok => _initializer.Status >= 200 && _initializer.Status <= 299;

    public string Url => _initializer.Url;

    public int Status => _initializer.Status;

    public string StatusText => _initializer.StatusText;

    public Dictionary<string, string> Headers => _headers.Headers();

    public IReadOnlyList<Header> HeadersArray => _headers.HeadersArray().Select(header => new Header { Name = header.Name, Value = header.Value }).ToList();

    public Task<ResponseSecurityDetailsResult?> SecurityDetailsAsync()
    {
        var securityDetails = _initializer.SecurityDetails;
        return Task.FromResult<ResponseSecurityDetailsResult?>(securityDetails != null
            ? new ResponseSecurityDetailsResult
            {
                Issuer = securityDetails.Issuer,
                Protocol = securityDetails.Protocol,
                SubjectName = securityDetails.SubjectName,
                ValidFrom = (float?)securityDetails.ValidFrom,
                ValidTo = (float?)securityDetails.ValidTo,
            }
            : null);
    }

    public Task<ResponseServerAddrResult?> ServerAddrAsync()
    {
        var serverAddr = _initializer.ServerAddr;
        return Task.FromResult<ResponseServerAddrResult?>(serverAddr != null ? new ResponseServerAddrResult { IpAddress = serverAddr.IpAddress, Port = serverAddr.Port } : null);
    }

    public RequestTimingResult Timing => new()
    {
        StartTime = (float)(_initializer.Timing?.StartTime ?? -1),
        DomainLookupStart = (float)(_initializer.Timing?.DomainLookupStart ?? -1),
        DomainLookupEnd = (float)(_initializer.Timing?.DomainLookupEnd ?? -1),
        ConnectStart = (float)(_initializer.Timing?.ConnectStart ?? -1),
        SecureConnectionStart = (float)(_initializer.Timing?.SecureConnectionStart ?? -1),
        ConnectEnd = (float)(_initializer.Timing?.ConnectEnd ?? -1),
        RequestStart = (float)(_initializer.Timing?.RequestStart ?? -1),
        ResponseStart = (float)(_initializer.Timing?.ResponseStart ?? -1),
        ResponseEnd = (float)(_initializer.ResponseEndTiming ?? -1),
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    public Task<byte[]> BodyAsync()
        => WrapApiCallAsync(
            async () =>
            {
                try
                {
                    var result = await _request._channel.FetchResponseBodyAsync(new() { FetchUid = FetchUid() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
                    if (result.Binary == null)
                    {
                        throw new PlaywrightException("Response has been disposed");
                    }
                    return result.Binary;
                }
                catch (Exception e)
                {
                    if (Errors.IsTargetClosedError(e))
                    {
                        throw new PlaywrightException("Response has been disposed");
                    }
                    throw;
                }
            },
            new() { Internal = true });

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<string> TextAsync()
    {
        byte[] content = await BodyAsync().ConfigureAwait(false);
        return Encoding.UTF8.GetString(content);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<JsonElement?> JsonAsync()
    {
        return await JsonAsync<JsonElement?>().ConfigureAwait(false);
    }

    // .NET: "JSON.parse()" into the type that the caller asked for.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public async Task<T?> JsonAsync<T>(JsonSerializerOptions? options = null)
    {
        string content = await TextAsync().ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(content, options);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public async ValueTask DisposeAsync()
    {
        await _request._channel.DisposeAPIResponseAsync(new() { FetchUid = FetchUid() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
    }

    private string Inspect()
    {
        var headers = HeadersArray.Select(header => $"  {header.Name}: {header.Value}");
        return $"APIResponse: {Status.ToJsString()} {StatusText}\n{string.Join("\n", headers)}";
    }

    internal string FetchUid()
    {
        return _initializer.FetchUid;
    }

    internal async Task<List<string>> FetchLogAsync()
    {
        var result = await _request._channel.FetchLogAsync(new() { FetchUid = FetchUid() }, TimeoutSettings.NoTimeout).ConfigureAwait(false);
        return result.Log;
    }
}

// .NET: without toFormField(), isFilePayload() and readStreamToJson(). They are for an
// object with the fields of a form, and for a ReadStream as a field. The .NET API has
// IFormData for the fields, and a file of it is a FilePayload.
internal static class Fetch
{
    // .NET: "JSON.stringify()" does not escape what System.Text.Json escapes by default, and
    // a property of a .NET object, "FirstName", is "firstName" in JSON.
    private static readonly JsonSerializerOptions _jsonStringifyOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    internal static bool IsJsonParsable(string value)
    {
        try
        {
            JsonDocument.Parse(value, new JsonDocumentOptions { MaxDepth = 1000 }).Dispose();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static channels.FormFieldFile FilePayloadToJson(FilePayload payload)
    {
        return new()
        {
            Name = payload.Name,
            MimeType = payload.MimeType,
            Buffer = payload.Buffer,
        };
    }

    internal static bool IsJsonContentType(List<channels.NameValue>? headers)
    {
        if (headers == null)
        {
            return false;
        }
        foreach (var header in headers)
        {
            if (header.Name.ToLowerInvariant() == "content-type")
            {
                return header.Value.Split(';')[0].Trim().ToLowerInvariant() == "application/json";
            }
        }
        return false;
    }

    internal static List<channels.NameValue>? ObjectToArray(IEnumerable<KeyValuePair<string, object>>? map)
    {
        if (map == null)
        {
            return null;
        }
        var result = new List<channels.NameValue>();
        foreach (var entry in map)
        {
            if (entry.Value != null)
            {
                result.Add(new() { Name = entry.Key, Value = ValueToString(entry.Value) });
            }
        }
        return result;
    }

    // .NET: "String(value)" of a string, a number or a boolean.
    private static string ValueToString(object value)
    {
        return value switch
        {
            string s => s,
            bool b => b.ToJsString(),
            double d => d.ToJsString(),
            float f => f.ToJsString(),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };
    }

    // .NET: "JSON.stringify(value)".
    internal static string JsonStringify(object? value)
    {
        return JsonSerializer.Serialize(value, _jsonStringifyOptions);
    }

    // .NET: "JSON.parse()" of a storage state. The API has it as a JSON string and the params
    // have a protocol object, which the validator of the params makes from JSON, as it does
    // for a message of the driver. The validator also checks it, as upstream does on the way
    // to the wire: "storageState.cookies[0].name: expected string, got undefined".
    internal static channels.PlaywrightNewRequestParamsStorageState? ParseStorageState(string json)
    {
        var @params = JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement> { ["storageState"] = JsonSerializer.Deserialize<JsonElement>(json) });
        var validatorContext = new channels.ValidatorContext
        {
            TChannelImpl = (names, arg, path, context) => throw new channels.ValidationException($"{path}: unexpected channel"),
            Binary = "fromBase64",
            IsUnderTest = DebugUtils.IsUnderTest,
        };
        var validator = channels.ValidatorPrimitives.FindValidator("Playwright", "newRequest", "Params");
        return ((channels.PlaywrightNewRequestParams)validator(@params, string.Empty, validatorContext)!).StorageState;
    }

    // .NET: "JSON.stringify(state)" of a storage state. The validator makes what the JSON
    // serializer writes from the protocol object, with the names of the protocol. The text has
    // no indentation and the escapes of System.Text.Json, as before, and as the one of
    // BrowserContext.StorageStateAsync().
    internal static string StringifyStorageState(channels.APIRequestContextStorageStateResult state, channels.ValidatorContext validatorContext)
    {
        var validator = channels.ValidatorPrimitives.FindValidator("APIRequestContext", "storageState", "Result");
        return JsonSerializer.Serialize(validator(state, string.Empty, validatorContext));
    }
}

// .NET: the FormData of Node.js upstream. IAPIRequestContext.CreateFormData() makes it, and
// it is the value of the Form and Multipart options. As in FormData, a value that is not a
// file is kept as a string, and set() replaces the first field with the name and removes
// the other ones.
internal class FormData : IFormData
{
    private readonly List<(string Name, string? Value, FilePayload? File)> _entries = new();

    public IFormData Append(string name, string value)
    {
        _entries.Add((name, value, null));
        return this;
    }

    public IFormData Append(string name, bool value)
    {
        return Append(name, value.ToJsString());
    }

    public IFormData Append(string name, int value)
    {
        return Append(name, value.ToJsString());
    }

    public IFormData Append(string name, FilePayload value)
    {
        _entries.Add((name, null, value));
        return this;
    }

    public IFormData Set(string name, string value)
    {
        return SetEntry((name, value, null));
    }

    public IFormData Set(string name, bool value)
    {
        return Set(name, value.ToJsString());
    }

    public IFormData Set(string name, int value)
    {
        return Set(name, value.ToJsString());
    }

    public IFormData Set(string name, FilePayload value)
    {
        return SetEntry((name, null, value));
    }

    internal List<(string Name, string? Value, FilePayload? File)> Entries()
    {
        return _entries;
    }

    private IFormData SetEntry((string Name, string? Value, FilePayload? File) entry)
    {
        bool replaced = false;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Name != entry.Name)
            {
                continue;
            }
            if (!replaced)
            {
                _entries[i] = entry;
                replaced = true;
            }
            else
            {
                _entries.RemoveAt(i--);
            }
        }
        if (!replaced)
        {
            _entries.Add(entry);
        }
        return this;
    }
}
