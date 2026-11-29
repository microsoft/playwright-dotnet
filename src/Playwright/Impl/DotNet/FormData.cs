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

using System.Collections.Generic;

namespace Microsoft.Playwright.Impl;

/// <summary>
/// The value of the Form and Multipart options, which <c>IAPIRequestContext.CreateFormData()</c>
/// makes. Upstream takes the FormData of Node.js there. As in that FormData, a value that is
/// not a file is kept as a string, and <c>Set</c> replaces the first field with the name and
/// removes the other ones.
/// </summary>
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
