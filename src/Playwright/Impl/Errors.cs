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
using channels = Microsoft.Playwright.Protocol;

namespace Microsoft.Playwright.Impl;

/// <summary>Port of packages/playwright-core/src/client/errors.ts.</summary>
// .NET: the error classes of upstream are exception classes: PlaywrightError is
// PlaywrightException of the API, TimeoutError is System.TimeoutException and
// TargetClosedError is TargetClosedException below. "log" and "details" of PlaywrightError are
// in Exception.Data, see Connection.LogDataKey. There is no AbortError: .NET has no cancellation.
internal class TargetClosedException : PlaywrightException
{
    internal TargetClosedException() : base(Errors.TargetClosedErrorMessage)
    {
    }

    internal TargetClosedException(string? message) : base(string.IsNullOrEmpty(message) ? Errors.TargetClosedErrorMessage : message!)
    {
    }

    internal TargetClosedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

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

    // .NET: the classes that RewriteErrorMessage() keeps. An exception of another class, an
    // ArgumentException of a check or an exception of user code, can not get a new message
    // without losing its class.
    internal static bool IsPlaywrightError(Exception e)
    {
        var type = e.GetType();
        return type == typeof(PlaywrightException) || type == typeof(TimeoutException) || type == typeof(TargetClosedException) ||
            type == typeof(PlaywrightAssertionException) || type == typeof(channels.ValidationException);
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
