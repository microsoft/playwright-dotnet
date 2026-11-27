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
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/errors.ts.</summary>
// .NET: the error classes of upstream are exception classes of the API:
// PlaywrightError is PlaywrightException, TimeoutError is System.TimeoutException and
// TargetClosedError is TargetClosedException. "log" and "details" of PlaywrightError are in
// Exception.Data, see Connection.LogDataKey. There is no AbortError: .NET has no cancellation.
internal static class Errors
{
    // .NET: the default message of TargetClosedError.
    internal const string TargetClosedErrorMessage = "Target page, context or browser has been closed";

    internal static bool IsTargetClosedError(Exception error)
    {
        return error is TargetClosedException;
    }

    internal static channels.SerializedError SerializeError(Exception e)
    {
        // .NET: an exception has no "code". Its stack is null until it is thrown.
        return new() { Error = new() { Message = e.Message, Stack = e.StackTrace, Name = e.GetType().Name } };
    }

    // .NET: messageSuffix is the call log, which upstream adds with rewriteErrorMessage()
    // after parsing. The message of an exception can not be changed.
    internal static Exception ParseError(channels.SerializedError error, string messageSuffix = "")
    {
        if (error.Error == null)
        {
            if (error.Value == null)
            {
                throw new PlaywrightException("Serialized error must have either an error or a value");
            }
            // .NET: a thrown value that is not an error is an exception with the value as its message.
            return new PlaywrightException(ValueConverter.ToDisplayString(Serializers.ParseSerializedValue(error.Value, null)) + messageSuffix);
        }
        Exception e;
        if (error.Error.Name == "TimeoutError")
        {
            e = new TimeoutException(error.Error.Message + messageSuffix);
        }
        else if (error.Error.Name == "TargetClosedError")
        {
            e = new TargetClosedException(error.Error.Message + messageSuffix);
        }
        else
        {
            e = new PlaywrightException(error.Error.Message + messageSuffix);
        }
        // .NET: the name, the stack and the code of the error on the server have no place in an exception.
        return e;
    }

    // .NET: rewriteErrorMessage() of packages/utils/stackTrace.ts. The message of an exception
    // can not be changed, so this makes an exception of the same kind with the new message,
    // the old one as its cause, and the same data.
    internal static Exception RewriteErrorMessage(Exception e, string newMessage)
    {
        Exception result = e switch
        {
            TargetClosedException => new TargetClosedException(newMessage, e),
            TimeoutException => new TimeoutException(newMessage, e),
            PlaywrightAssertionException => new PlaywrightAssertionException(newMessage, e),
            _ => new PlaywrightException(newMessage, e),
        };
        foreach (object key in e.Data.Keys)
        {
            result.Data[key] = e.Data[key];
        }
        return result;
    }
}
