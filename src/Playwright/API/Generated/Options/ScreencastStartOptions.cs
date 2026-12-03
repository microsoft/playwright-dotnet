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

using System;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Microsoft.Playwright;

public class ScreencastStartOptions
{
    public ScreencastStartOptions() { }

    public ScreencastStartOptions(ScreencastStartOptions clone)
    {
        if (clone == null)
        {
            return;
        }

        Fps = clone.Fps;
        OnFrame = clone.OnFrame;
        Path = clone.Path;
        Quality = clone.Quality;
        Size = clone.Size;
    }

    /// <summary>
    /// <para>
    /// Frame rate of the video recording in frames per second. Only used together with
    /// <see cref="IScreencast.StartAsync"/>. Defaults to <c>25</c>.
    /// </para>
    /// <para>
    /// Higher frame rates make animations and scrolling smoother at the cost of more CPU
    /// spent on encoding. Combine with <see cref="IScreencast.StartAsync"/> to record high
    /// resolution videos. The video can only contain as many distinct frames as the browser
    /// produces; Firefox and WebKit currently capture up to 25 frames per second.
    /// </para>
    /// </summary>
    [JsonPropertyName("fps")]
    public int? Fps { get; set; }

    /// <summary>
    /// <para>
    /// Callback that receives JPEG-encoded frame data along with the page viewport size
    /// at the time of capture.
    /// </para>
    /// </summary>
    [JsonPropertyName("onFrame")]
    public Func<ScreencastFrame, Task>? OnFrame { get; set; }

    /// <summary>
    /// <para>
    /// Path where the video should be saved when the screencast is stopped. When provided,
    /// video recording is started.
    /// </para>
    /// <para>The file extension selects the video format:</para>
    /// <list type="bullet">
    /// <item><description><c>.webm</c> records VP9 video in a WebM file. All browsers support this format.</description></item>
    /// <item><description>
    /// <c>.mp4</c> records AV1 video in an MP4 file with the built-in encoder of the browser.
    /// Only Chromium supports this format, other browsers throw an error. The video keeps
    /// the aspect ratio of the page and fits into <see cref="IScreencast.StartAsync"/>.
    /// <see cref="IScreencast.StartAsync"/> does not apply to it.
    /// </description></item>
    /// </list>
    /// </summary>
    [JsonPropertyName("path")]
    public string? Path { get; set; }

    /// <summary><para>The quality of the image, between 0-100.</para></summary>
    [JsonPropertyName("quality")]
    public int? Quality { get; set; }

    /// <summary>
    /// <para>
    /// Specifies the dimensions of screencast frames. The actual frame is scaled to preserve
    /// the page's aspect ratio and may be smaller than these bounds. If a screencast is
    /// already active (e.g. started by tracing or video recording), the existing configuration
    /// takes precedence and the frame size may exceed these bounds or this option may be
    /// ignored. If not specified the size will be equal to page viewport scaled down to
    /// fit into 800×800.
    /// </para>
    /// </summary>
    [JsonPropertyName("size")]
    public ScreencastSize? Size { get; set; }
}
