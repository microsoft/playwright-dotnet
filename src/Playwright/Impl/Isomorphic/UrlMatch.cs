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

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Microsoft.Playwright.Impl;

// Port of packages/isomorphic/urlMatch.ts.

// .NET: "string | RegExp | ((url: URL) => boolean) | URLPattern" upstream, with one property
// per alternative. The .NET API has no URLPattern, and a predicate takes the url as a string.
internal class URLMatch
{
    public string? Glob { get; set; }

    public Regex? RegExp { get; set; }

    public Func<string, bool>? Function { get; set; }
}

// .NET: without "urlPattern", see URLMatch.
internal class SerializedURLMatch
{
    public string? Glob { get; set; }

    public string? RegexSource { get; set; }

    public string? RegexFlags { get; set; }
}

// .NET: without isHttpUrl() and deserializeURLMatch(), which the client does not reach.
internal static class UrlMatch
{
    // https://developer.mozilla.org/en-US/docs/Web/JavaScript/Guide/Regular_expressions#escaping
    private static readonly HashSet<char> _escapedChars = new() { '$', '^', '+', '.', '*', '(', ')', '|', '\\', '?', '{', '}', '[', ']' };

    // URLs hold these characters percent-encoded, except in opaque paths such as data:.
    private static readonly Regex _encodedChars = new("[ \"<>\u0080-\uFFFF]");

    private static readonly char[] _globMetacharacters = { '*', '?', '{', '}', '\\' };

    private static string LiteralToRegexPattern(string @char)
    {
        if (@char.Length == 1 && _escapedChars.Contains(@char[0]))
        {
            return "\\" + @char;
        }
        // .NET: a code point is well-formed unless it is a single, unpaired surrogate.
        if (_encodedChars.IsMatch(@char) && (@char.Length > 1 || !char.IsSurrogate(@char[0])))
        {
            return $"(?:{@char}|{Uri.EscapeDataString(@char)})";
        }
        return @char;
    }

    // .NET: the escapes of the pattern are valid in a .NET regular expression too.
    internal static string GlobToRegexPattern(string glob)
    {
        var tokens = new List<string> { "^" };
        bool inGroup = false;
        // .NET: [...glob] iterates code points, keeping surrogate pairs together.
        var chars = Regex.Matches(glob, @"[\uD800-\uDBFF][\uDC00-\uDFFF]|[\s\S]").Cast<Match>().Select(match => match.Value).ToArray();
        for (int i = 0; i < chars.Length; ++i)
        {
            string c = chars[i];
            if (c == "\\" && i + 1 < chars.Length)
            {
                tokens.Add(LiteralToRegexPattern(chars[++i]));
                continue;
            }
            if (c == "*")
            {
                string? charBefore = i > 0 ? chars[i - 1] : null;
                int starCount = 1;
                while (i + 1 < chars.Length && chars[i + 1] == "*")
                {
                    starCount++;
                    i++;
                }
                if (starCount > 1)
                {
                    string? charAfter = i + 1 < chars.Length ? chars[i + 1] : null;
                    // Match either /..something../ or /.
                    if (charAfter == "/")
                    {
                        if (charBefore == "/")
                        {
                            tokens.Add("((.+/)|)");
                        }
                        else
                        {
                            tokens.Add("(.*/)");
                        }
                        ++i;
                    }
                    else
                    {
                        tokens.Add("(.*)");
                    }
                }
                else
                {
                    tokens.Add("([^/]*)");
                }
                continue;
            }

            switch (c)
            {
                case "{":
                    if (inGroup)
                    {
                        throw new PlaywrightException($"Invalid glob pattern {StringUtils.JsonStringify(glob)}: nested '{{' is not supported");
                    }
                    inGroup = true;
                    tokens.Add("(");
                    break;
                case "}":
                    if (!inGroup)
                    {
                        throw new PlaywrightException($"Invalid glob pattern {StringUtils.JsonStringify(glob)}: unmatched '}}'");
                    }
                    inGroup = false;
                    tokens.Add(")");
                    break;
                case ",":
                    if (inGroup)
                    {
                        tokens.Add("|");
                        break;
                    }
                    tokens.Add("\\" + c);
                    break;
                default:
                    tokens.Add(LiteralToRegexPattern(c));
                    break;
            }
        }
        if (inGroup)
        {
            throw new PlaywrightException($"Invalid glob pattern {StringUtils.JsonStringify(glob)}: unmatched '{{'");
        }
        tokens.Add("$");
        return string.Join(string.Empty, tokens);
    }

    internal static SerializedURLMatch? SerializeURLMatch(URLMatch match)
    {
        if (match.Glob != null)
        {
            return new() { Glob = match.Glob };
        }
        if (match.RegExp != null)
        {
            var (source, flags) = match.RegExp.GetSourceAndFlags();
            return new() { RegexSource = source, RegexFlags = flags };
        }
        // Functions cannot be serialized
        return null;
    }

    internal static bool UrlMatchesEqual(URLMatch match1, URLMatch match2)
    {
        if (match1.RegExp != null && match2.RegExp != null)
        {
            return match1.RegExp.GetSourceAndFlags() == match2.RegExp.GetSourceAndFlags();
        }
        // .NET: "match1 === match2" for the alternatives of the union: the same glob, or the same function.
        if (match1.Glob != null || match2.Glob != null)
        {
            return match1.Glob == match2.Glob;
        }
        return match1.Function != null && match1.Function == match2.Function;
    }

    internal static bool UrlMatches(string? baseURL, string urlString, URLMatch? match, bool webSocketUrl = false)
    {
        // .NET: a match with no alternative set is "undefined".
        if (match == null || (match.Glob == null && match.RegExp == null && match.Function == null) || match.Glob?.Length == 0)
        {
            return true;
        }
        var regex = match.RegExp;
        if (match.Glob != null)
        {
            regex = new Regex(ResolveGlobToRegexPattern(baseURL, match.Glob, webSocketUrl));
        }
        if (regex != null)
        {
            return regex.IsMatch(urlString);
        }
        // .NET: the predicate takes the url as a string, as it is, where upstream parses it and
        // does not call the predicate for a url that does not parse. No check of the type of the function.
        return match.Function!(urlString);
    }

    internal static string ResolveGlobToRegexPattern(string? baseURL, string glob, bool webSocketUrl = false)
    {
        if (webSocketUrl)
        {
            baseURL = ToWebSocketBaseUrl(baseURL);
        }
        glob = ResolveGlobBase(baseURL, glob);
        return GlobToRegexPattern(glob);
    }

    internal static string? ToWebSocketBaseUrl(string? baseURL)
    {
        // Allow http(s) baseURL to match ws(s) urls. Schemes are case-insensitive,
        // same as elsewhere in this file, so 'HTTP://...' should be rewritten too.
        if (!string.IsNullOrEmpty(baseURL) && Regex.IsMatch(baseURL, "^https?://", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            baseURL = Regex.Replace(baseURL, "^https?", scheme => scheme.Value.ToLowerInvariant() == "https" ? "wss" : "ws", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return baseURL;
    }

    private static string ResolveGlobBase(string? baseURL, string match)
    {
        if (!match.StartsWith("*", StringComparison.Ordinal))
        {
            // .NET: a list, to replace the tokens in the order of their insertion, as a Map gives them.
            var tokenMap = new List<KeyValuePair<string, string>>();
            string MapToken(string original, string replacement)
            {
                if (original.Length == 0)
                {
                    return string.Empty;
                }
                tokenMap.Add(new(replacement, original));
                return replacement;
            }
            // Escaped `\\?` behaves the same as `?` in our glob patterns.
            match = match.Replace("\\\\?", "?");
            // Special case about: URLs as they are not relative to baseURL
            if (match.StartsWith("about:", StringComparison.Ordinal) || match.StartsWith("data:", StringComparison.Ordinal)
              || match.StartsWith("chrome:", StringComparison.Ordinal) || match.StartsWith("edge:", StringComparison.Ordinal)
              || match.StartsWith("file:", StringComparison.Ordinal))
            {
                return match;
            }
            // Glob symbols may be escaped in the URL and some of them such as ? affect resolution,
            // so we replace them with safe components first.
            // .NET: the safe component is "pw_{index}_pw" and not "$_{index}_$". System.Uri does not
            // take "$" in a host, and the token of "http://*.example.com/" is there.
            string[] tokens = match.Split('/');
            for (int index = 0; index < tokens.Length; index++)
            {
                string token = tokens[index];
                if (token == "." || token == ".." || token.Length == 0)
                {
                    continue;
                }
                // Handle special case of http*://, note that the new schema has to be
                // a web schema so that slashes are properly inserted after domain.
                if (index == 0 && token.EndsWith(":", StringComparison.Ordinal))
                {
                    // Replace any pattern with http:
                    if (token.Contains("*") || token.Contains("{"))
                    {
                        tokens[index] = MapToken(token, "http:");
                    }
                    // Preserve explicit schema as is as it may affect trailing slashes after domain.
                    continue;
                }
                // Components without glob metacharacters are literal, so let them round-trip
                // through new URL() to preserve normalization (default ports such as :80/:443,
                // percent-encoding, IDN hosts). Only opaque tokens defeat that normalization.
                if (token.IndexOfAny(_globMetacharacters) == -1)
                {
                    continue;
                }
                int questionIndex = token.IndexOf('?');
                if (questionIndex == -1)
                {
                    tokens[index] = MapToken(token, $"pw_{index.ToJsString()}_pw");
                    continue;
                }
                string newPrefix = MapToken(token.Substring(0, questionIndex), $"pw_{index.ToJsString()}_pw");
                string newSuffix = MapToken(token.Substring(questionIndex), $"?pw_{index.ToJsString()}_pw");
                tokens[index] = newPrefix + newSuffix;
            }
            string relativePath = string.Join("/", tokens);
            var result = ResolveBaseURL(baseURL, relativePath);
            string resolved = result.Resolved;
            foreach (var entry in tokenMap)
            {
                string token = entry.Key;
                string original = entry.Value;
                bool normalize = result.CaseInsensitivePart?.Contains(token) == true;
                string replacement = normalize ? original.ToLowerInvariant() : original;
                // '$$', '$&', '$`' and "$'" are special in String.prototype.replace with a string argument.
                // Instead, use the function argument form that treats the string argument literally.
                int tokenIndex = resolved.IndexOf(token, StringComparison.Ordinal);
                if (tokenIndex != -1)
                {
                    resolved = resolved.Substring(0, tokenIndex) + replacement + resolved.Substring(tokenIndex + token.Length);
                }
            }
            match = resolved;
        }
        return match;
    }

    internal static string ConstructURLBasedOnBaseURL(string? baseURL, string givenURL)
    {
        // .NET: no try, ResolveBaseURL() does not throw.
        return ResolveBaseURL(baseURL, givenURL).Resolved;
    }

    private static (string Resolved, string? CaseInsensitivePart) ResolveBaseURL(string? baseURL, string givenURL)
    {
        if (!TryParseURL(givenURL, baseURL, out string resolved, out string origin))
        {
            return (givenURL, null);
        }
        // Schema and domain are case-insensitive.
        string caseInsensitivePrefix = origin;
        return (resolved, caseInsensitivePrefix);
    }

    // .NET: "new URL(url, base)" with its toString() and its origin, on top of System.Uri.
    // Where System.Uri differs from URL, this method does what URL does:
    // - "/foo" without a base is not an url, for System.Uri it is a file on Unix;
    // - only http, https, ws, wss, ftp and file are special. An url of another scheme is kept
    //   as it is written, with an opaque origin. System.Uri parses it as it parses http:
    //   "foo://Bar" becomes "foo://bar/";
    // - the host of an international domain name is in Punycode, System.Uri keeps Unicode.
    // What is left is in the escaping of a literal part of a glob: System.Uri unescapes an
    // unreserved character ("%41"), escapes "|" in a path and "|", "^", "`", "{" and "}" in a
    // query, and does not escape "'" in a query. It does not take "http:foo" for
    // "http://foo/", and on older runtimes it does not take more than 65519 characters. An
    // url that System.Uri does not take is used as it is written.
    private static bool TryParseURL(string url, string? baseURL, out string href, out string origin)
    {
        const string SchemePattern = "^[a-zA-Z][a-zA-Z0-9+.-]*:";
        href = string.Empty;
        origin = string.Empty;
        Uri? uri;
        var scheme = Regex.Match(url, SchemePattern);
        if (scheme.Success)
        {
            string name = scheme.Value.Substring(0, scheme.Length - 1).ToLowerInvariant();
            if (!IsSpecialScheme(name))
            {
                href = name + url.Substring(name.Length);
                origin = "null";
                return true;
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri))
            {
                return false;
            }
        }
        else
        {
            if (baseURL == null || !Regex.IsMatch(baseURL, SchemePattern) || !Uri.TryCreate(baseURL, UriKind.Absolute, out var baseUri))
            {
                return false;
            }
            if (!Uri.TryCreate(baseUri, url, out uri))
            {
                return false;
            }
        }
        if (!IsSpecialScheme(uri.Scheme) || uri.Scheme == "file")
        {
            href = uri.AbsoluteUri;
            origin = "null";
            return true;
        }
        string host = uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost;
        string port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        string userInfo = uri.UserInfo.Length > 0 ? uri.UserInfo + "@" : string.Empty;
        origin = $"{uri.Scheme}://{host}{port}";
        href = $"{uri.Scheme}://{userInfo}{host}{port}{uri.PathAndQuery}{uri.Fragment}";
        return true;
    }

    private static bool IsSpecialScheme(string scheme)
    {
        return scheme == "http" || scheme == "https" || scheme == "ws" || scheme == "wss" || scheme == "ftp" || scheme == "file";
    }
}
