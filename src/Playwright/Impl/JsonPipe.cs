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

using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/jsonPipe.ts.</summary>
internal class JsonPipe : ChannelOwner<channels.JsonPipeChannel, channels.JsonPipeInitializer>
{
    internal static JsonPipe From(channels.JsonPipeChannel jsonPipe)
    {
        return (JsonPipe)jsonPipe._object!;
    }

    internal JsonPipe(ChannelOwner parent, string type, string guid, channels.JsonPipeInitializer initializer) : base(parent, type, guid, initializer)
    {
    }

    internal channels.JsonPipeChannel Channel()
    {
        return _channel;
    }
}
