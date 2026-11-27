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
using System.IO;
using System.Threading.Tasks;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/fileUtils.ts.</summary>
internal static class FileUtils
{
    // Keep in sync with the server.
    internal const int FileUploadSizeLimit = 50 * 1024 * 1024;

    // .NET: there is no asynchronous Directory.CreateDirectory(). The task is complete when
    // the method returns, so the caller stays on its thread.
    internal static Task MkdirIfNeededAsync(string filePath)
    {
        // This will harmlessly throw on windows if the dirname is the root directory.
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        }
        catch (Exception)
        {
        }
        return Task.CompletedTask;
    }
}
