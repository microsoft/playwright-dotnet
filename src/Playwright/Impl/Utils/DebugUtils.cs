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

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/utils/debug.ts and of what the client uses of packages/utils/env.ts.</summary>
internal static class DebugUtils
{
    private static readonly string _debugMode = GetFromENV("PWDEBUG") ?? string.Empty;

    private static readonly bool _isUnderTest = GetAsBooleanFromENV("PWTEST_UNDER_TEST");

    internal static string DebugMode()
    {
        if (_debugMode == "console")
        {
            return "console";
        }
        if (_debugMode == "0" || _debugMode == "false")
        {
            return string.Empty;
        }
        return !string.IsNullOrEmpty(_debugMode) ? "inspector" : string.Empty;
    }

    internal static bool IsUnderTest()
    {
        return _isUnderTest;
    }

    internal static string? GetFromENV(string name)
    {
        return Environment.GetEnvironmentVariable(name);
    }

    internal static bool GetAsBooleanFromENV(string name, bool defaultValue = false)
    {
        string? value = GetFromENV(name);
        if (value == "false" || value == "0")
        {
            return false;
        }
        if (!string.IsNullOrEmpty(value))
        {
            return true;
        }
        return defaultValue;
    }
}
