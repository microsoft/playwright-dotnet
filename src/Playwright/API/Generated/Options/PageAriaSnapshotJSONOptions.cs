/*
 * MIT License
 *
 * Copyright (c) Microsoft Corporation.
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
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

using System.Text.Json.Serialization;

namespace Microsoft.Playwright;

public class PageAriaSnapshotJSONOptions
{
    public PageAriaSnapshotJSONOptions() { }

    public PageAriaSnapshotJSONOptions(PageAriaSnapshotJSONOptions clone)
    {
        if (clone == null)
        {
            return;
        }

        Boxes = clone.Boxes;
        Depth = clone.Depth;
        Mode = clone.Mode;
        Timeout = clone.Timeout;
    }

    /// <summary>
    /// <para>
    /// When <c>true</c>, includes each element's bounding box as a <c>box</c> property
    /// with <c>x</c>, <c>y</c>, <c>width</c> and <c>height</c>. Coordinates are relative
    /// to the viewport, in CSS pixels, as returned by <a href="https://developer.mozilla.org/en-US/docs/Web/API/Element/getBoundingClientRect"><c>Element.getBoundingClientRect()</c></a>.
    /// Defaults to <c>false</c>.
    /// </para>
    /// </summary>
    [JsonPropertyName("boxes")]
    public bool? Boxes { get; set; }

    /// <summary><para>When specified, limits the depth of the snapshot.</para></summary>
    [JsonPropertyName("depth")]
    public int? Depth { get; set; }

    /// <summary>
    /// <para>
    /// When set to <c>"ai"</c>, returns a snapshot optimized for AI consumption: including
    /// element references like <c>[ref=e2]</c> and snapshots of <c>&lt;iframe&gt;</c>s.
    /// Defaults to <c>"default"</c>.
    /// </para>
    /// </summary>
    [JsonPropertyName("mode")]
    public AriaSnapshotMode? Mode { get; set; }

    /// <summary>
    /// <para>
    /// Maximum time in milliseconds. Defaults to <c>30000</c> (30 seconds). Pass <c>0</c>
    /// to disable timeout. The default value can be changed by using the <see cref="IBrowserContext.SetDefaultTimeout"/>
    /// or <see cref="IPage.SetDefaultTimeout"/> methods.
    /// </para>
    /// </summary>
    [JsonPropertyName("timeout")]
    public float? Timeout { get; set; }
}
