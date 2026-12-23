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

/// <summary>Port of packages/isomorphic/typedArrays.ts.</summary>
internal static class TypedArrays
{
    // .NET: a typed array is an array of the numbers of its kind. Numeric array arguments
    // are sent as Array, so the JavaScript type detection and base64 codecs have no port.
    internal static Array TypedArrayFromBytes(string kind, byte[] buffer)
    {
        Array Make<T>(int size)
            where T : struct
        {
            var result = new T[buffer.Length / size];
            Buffer.BlockCopy(buffer, 0, result, 0, result.Length * size);
            return result;
        }
        return kind switch
        {
            "i8" => Make<sbyte>(1),
            "ui8" or "ui8c" => Make<byte>(1),
            "i16" => Make<short>(2),
            "ui16" => Make<ushort>(2),
            "i32" => Make<int>(4),
            "ui32" => Make<uint>(4),
            // .NET: netstandard2.0 has no Half. A float holds every Float16Array value.
            "f16" => Float16ToFloat32Array(buffer),
            "f32" => Make<float>(4),
            "f64" => Make<double>(8),
            "bi64" => Make<long>(8),
            "bui64" => Make<ulong>(8),
            _ => throw new PlaywrightException($"Unknown typed array kind \"{kind}\""),
        };
    }

    private static float[] Float16ToFloat32Array(byte[] buffer)
    {
        var source = new ushort[buffer.Length / 2];
        Buffer.BlockCopy(buffer, 0, source, 0, buffer.Length);
        var result = new float[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            var sign = (source[i] & 0x8000) != 0 ? -1 : 1;
            var exponent = (source[i] >> 10) & 0x1f;
            var fraction = source[i] & 0x3ff;
            if (exponent == 0)
            {
                result[i] = (float)(sign * (double)fraction * Math.Pow(2, -24));
            }
            else if (exponent == 0x1f)
            {
                result[i] = fraction != 0 ? float.NaN : sign * float.PositiveInfinity;
            }
            else
            {
                result[i] = (float)(sign * (1 + (fraction / 1024d)) * Math.Pow(2, exponent - 15));
            }
        }
        return result;
    }
}
