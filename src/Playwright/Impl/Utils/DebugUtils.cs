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
