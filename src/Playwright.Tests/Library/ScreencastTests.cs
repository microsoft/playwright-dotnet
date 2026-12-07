/**
 * Copyright Microsoft Corporation. All rights reserved.
 *
 * Licensed under the Apache License, Version 2.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.apache.org/licenses/LICENSE-2.0
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System.Buffers.Binary;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Assertions;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/screencast.spec.ts.</summary>
public class ScreencastTests : UpstreamBrowserTest
{
    [SetUp]
    public void Slow() => Info.Slow();

    [SetUp]
    public void Skip() => Info.Skip(Mode != "default", "screencast is not available in remote mode");

    [SetUp]
    public void Skip2() => Info.Skip(Video == "on", "conflicts with built-in video recording");

    [UpstreamTest("SC-001 screencast.start delivers frames via onFrame callback")]
    public async Task ScreencastStartDeliversFramesViaOnFrameCallback()
    {
        Info.Skip(Trace == "on", "trace=on has different screencast image configuration");
        Info.Fixme(BrowserName == "firefox" && IsMac && !Headless, "wrong frame size in headed Firefox on Mac");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 1000, Height = 400 } });
        var page = await context.NewPageAsync();

        var frames = new List<byte[]>();
        var size = new ScreencastSize { Width = 500, Height = 400 };
        await page.Screencast.StartAsync(new()
        {
            OnFrame = frame =>
            {
                frames.Add(frame.Data);
                return Task.CompletedTask;
            },
            Size = size,
        });
        await page.GotoAsync(Server.EmptyPage);
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();

        Assert.That(frames.Count, Is.GreaterThan(0));
        foreach (var frame in frames)
        {
            // Each frame must be a valid JPEG (starts with FF D8)
            Assert.That(frame[0], Is.EqualTo(0xff));
            Assert.That(frame[1], Is.EqualTo(0xd8));
        }
        // Chromium scales the first frame against the window size it had before the viewport
        // was applied, so only the last frame is reliably scaled down to fit the maximum size.
        var (width, height) = JpegDimensions(frames[frames.Count - 1]);
        Assert.That(width, Is.EqualTo(500));
        Assert.That(height, Is.EqualTo(200));

        await context.CloseAsync();
    }

    [UpstreamTest("SC-002 applies backpressure while async onFrame callback is pending")]
    public async Task AppliesBackpressureWhileAsyncOnFrameCallbackIsPending()
    {
        Info.Skip(Trace == "on", "trace recording acknowledges screencast frames independently");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 500, Height = 400 } });
        var page = await context.NewPageAsync();

        var callbackDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstFrameReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var frameCount = 0;
        long lastFrameTimestamp = 0;
        await page.Screencast.StartAsync(new()
        {
            OnFrame = async _ =>
            {
                ++frameCount;
                lastFrameTimestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                firstFrameReceived.TrySetResult();
                await callbackDone.Task;
            },
        });
        await page.GotoAsync(Server.EmptyPage);
        await page.EvaluateAsync(@"() => {
    const animate = () => {
      document.body.style.backgroundColor = document.body.style.backgroundColor === 'red' ? 'blue' : 'red';
      requestAnimationFrame(animate);
    };
    requestAnimationFrame(animate);
  }");
        await firstFrameReceived.Task;
        await Expect(() => Assert.That(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - lastFrameTimestamp, Is.GreaterThan(1000))).ToPassAsync(new() { Timeout = 30000 });

        var framesWhileBlocked = frameCount;
        await EnsureSomeFrames(page);
        Assert.That(frameCount, Is.EqualTo(framesWhileBlocked));

        callbackDone.TrySetResult();
        await Expect(async () =>
        {
            await page.EvaluateAsync(@"() => {
      document.body.style.backgroundColor = document.body.style.backgroundColor === 'red' ? 'blue' : 'red';
    }");
            await EnsureSomeFrames(page);
            Assert.That(frameCount, Is.GreaterThan(framesWhileBlocked));
        }).ToPassAsync(new() { Timeout = 30000 });

        await page.Screencast.StopAsync();
        await context.CloseAsync();
    }

    [UpstreamTest("SC-003 onFrame receives viewport size")]
    public async Task OnFrameReceivesViewportSize()
    {
        Info.Skip(Trace == "on", "trace=on has different screencast image configuration");
        Info.Fixme(BrowserName == "firefox" && IsMac && !Headless, "wrong frame size in headed Firefox on Mac");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 1000, Height = 400 } });
        var page = await context.NewPageAsync();

        var frames = new List<(float timestamp, int viewportWidth, int viewportHeight)>();
        await page.Screencast.StartAsync(new()
        {
            OnFrame = frame =>
            {
                frames.Add((frame.Timestamp, frame.ViewportWidth, frame.ViewportHeight));
                return Task.CompletedTask;
            },
            Size = new() { Width = 500, Height = 400 },
        });
        await page.GotoAsync(Server.EmptyPage);
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();

        Assert.That(frames.Count, Is.GreaterThan(0));
        foreach (var frame in frames)
        {
            Assert.That(frame.viewportWidth, Is.EqualTo(1000));
            Assert.That(frame.viewportHeight, Is.EqualTo(400));
            Assert.That(frame.timestamp, Is.TypeOf<float>());
        }

        await context.CloseAsync();
    }

    [UpstreamTest("SC-004 start throws if screencast is already started")]
    public async Task StartThrowsIfScreencastIsAlreadyStarted()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 500, Height = 400 } });
        var page = await context.NewPageAsync();

        await page.Screencast.StartAsync(new() { OnFrame = _ => Task.CompletedTask });
        var error = await ThrowsAsync<PlaywrightException>(() => page.Screencast.StartAsync(new() { OnFrame = _ => Task.CompletedTask }));
        Assert.That(error.Message, Does.Contain("Screencast is already started"));

        await page.Screencast.StopAsync();
        await context.CloseAsync();
    }

    [UpstreamTest("SC-005 start allows restart with different options after stop")]
    public async Task StartAllowsRestartWithDifferentOptionsAfterStop()
    {
        Info.Skip(Trace == "on", "trace=on enables screencast with different options");

        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 500, Height = 400 } });
        var page = await context.NewPageAsync();

        await page.Screencast.StartAsync(new() { OnFrame = _ => Task.CompletedTask, Size = new() { Width = 500, Height = 400 } });
        await page.Screencast.StopAsync();
        // Different options should succeed once the previous screencast is stopped.
        await page.Screencast.StartAsync(new() { OnFrame = _ => Task.CompletedTask, Size = new() { Width = 320, Height = 240 } });
        await page.Screencast.StopAsync();
        await context.CloseAsync();
    }

    [UpstreamTest("SC-006 start returns a disposable that stops screencast")]
    public async Task StartReturnsADisposableThatStopsScreencast()
    {
        Info.Skip(Trace == "on", "trace=on has different screencast image configuration");
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 500, Height = 400 } });
        var page = await context.NewPageAsync();

        var frames = new List<byte[]>();
        await page.Screencast.StartAsync(new()
        {
            OnFrame = frame =>
            {
                frames.Add(frame.Data);
                return Task.CompletedTask;
            },
            Size = new() { Width = 500, Height = 400 },
        });
        await page.GotoAsync(Server.EmptyPage);
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();

        var frameCountAfterDispose = frames.Count;
        Assert.That(frameCountAfterDispose, Is.GreaterThan(0));

        // No more frames should arrive after dispose.
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'blue'");
        await EnsureSomeFrames(page);
        Assert.That(frames.Count, Is.EqualTo(frameCountAfterDispose));

        await context.CloseAsync();
    }

    [UpstreamTest("SC-007 start/stop twice without path creates two files in artifactsDir")]
    public async Task StartStopTwiceWithoutPathCreatesTwoFilesInArtifactsDir()
    {
        Info.Slow();
        var artifactsDir = Info.OutputPath("artifacts");
        var browser = await BrowserType.LaunchAsync(new(LaunchOptions()) { ArtifactsDir = artifactsDir });
        var size = new ScreencastSize { Width = 800, Height = 800 };
        var context = await browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = size.Width, Height = size.Height } });
        var page = await context.NewPageAsync();

        await page.Screencast.StartAsync(new() { Path = Info.OutputPath("video1.webm"), Size = size });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();

        await page.Screencast.StartAsync(new() { Path = Info.OutputPath("video2.webm"), Size = size });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'blue'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();

        var videoFiles = Directory.GetFileSystemEntries(artifactsDir).Where(f => f.EndsWith(".webm", StringComparison.Ordinal)).ToArray();
        Assert.That(videoFiles, Has.Length.EqualTo(2));

        await context.CloseAsync();
        await browser.CloseAsync();
    }

    [UpstreamTest("SC-008 start should work when recordVideo is set")]
    public async Task StartShouldWorkWhenRecordVideoIsSet()
    {
        Info.Slow();

        var autoDir = Info.OutputPath("auto");
        var manualDir = Info.OutputPath("manual");
        var context = await Browser.NewContextAsync(new(ContextOptions())
        {
            RecordVideoDir = autoDir,
        });
        var page = await context.NewPageAsync();

        await page.Screencast.StartAsync(new() { Path = Path.Combine(manualDir, "video.webm") });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'blue'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();
        var videoFiles1 = Directory.GetFileSystemEntries(manualDir).Where(f => f.EndsWith(".webm", StringComparison.Ordinal)).ToArray();
        Assert.That(videoFiles1, Has.Length.EqualTo(1));

        await context.CloseAsync();
        var videoFiles2 = Directory.GetFileSystemEntries(autoDir).Where(f => f.EndsWith(".webm", StringComparison.Ordinal)).ToArray();
        Assert.That(videoFiles2, Has.Length.EqualTo(1));
    }

    [UpstreamTest("SC-009 start should record video with the requested fps")]
    public async Task StartShouldRecordVideoWithTheRequestedFps()
    {
        var context = await Browser.NewContextAsync(ContextOptions());
        var page = await context.NewPageAsync();
        var videoPath = Info.OutputPath("video.webm");
        await page.Screencast.StartAsync(new() { Path = videoPath, Fps = 60 });
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();
        Assert.That(new VideoPlayer(videoPath).Fps, Is.EqualTo(60));
        await context.CloseAsync();
    }

    [UpstreamTest("SC-010 start should throw on invalid fps")]
    public async Task StartShouldThrowOnInvalidFps()
    {
        var page = await PageFixture();
        var error = await Catch(() => page.Screencast.StartAsync(new() { Path = Info.OutputPath("video.webm"), Fps = -1 }));
        Assert.That(error.Message, Does.Contain("\"fps\" must be a positive number, got -1"));
    }

    [UpstreamTest("SC-011 start should fail when another recording is in progress")]
    public async Task StartShouldFailWhenAnotherRecordingIsInProgress()
    {
        var page = await PageFixture();
        Info.Skip(Trace == "on", "trace=on has different screencast image configuration");
        await page.Screencast.StartAsync(new() { Path = Info.OutputPath("video.webm") });
        var error = await Catch(() => page.Screencast.StartAsync(new() { Path = Info.OutputPath("video2.webm") }));
        Assert.That(error.Message, Does.Contain("Screencast is already started"));
    }

    [UpstreamTest("SC-012 stop should not fail when no recording is in progress")]
    public async Task StopShouldNotFailWhenNoRecordingIsInProgress()
    {
        var context = await Browser.NewContextAsync(ContextOptions());
        var page = await context.NewPageAsync();
        // stop() is a no-op when screencast is not started.
        await page.Screencast.StopAsync();
        await context.CloseAsync();
    }

    [UpstreamTest("SC-013 start should finish when page is closed")]
    public async Task StartShouldFinishWhenPageIsClosed()
    {
        var context = await Browser.NewContextAsync(ContextOptions());
        var page = await context.NewPageAsync();
        var videoPath = Info.OutputPath("video.webm");
        await page.Screencast.StartAsync(new() { Path = videoPath, Size = new() { Width = 800, Height = 800 } });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.CloseAsync();
        var error = await Catch(() => page.Screencast.StopAsync());
        Assert.That(error.Message, Does.Contain(TargetClosedErrorMessage));
        await context.CloseAsync();
    }

    [UpstreamTest("SC-014 empty video")]
    public async Task EmptyVideo()
    {
        var size = (width: 800, height: 800);
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = size.width, Height = size.height } });
        var page = await context.NewPageAsync();
        var videoPath = Info.OutputPath("empty-video.webm");
        await page.Screencast.StartAsync(new() { Path = videoPath, Size = new() { Width = size.width, Height = size.height } });
        await page.Screencast.StopAsync();
        await context.CloseAsync();
        ExpectFrames(videoPath, size, IsAlmostWhite);
    }

    [UpstreamTest("SC-015 start dispose stops recording")]
    public async Task StartDisposeStopsRecording()
    {
        Info.Slow();
        var size = (width: 800, height: 800);
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = size.width, Height = size.height } });
        var page = await context.NewPageAsync();
        var videoPath = Info.OutputPath("dispose-video.webm");
        var disposable = await page.Screencast.StartAsync(new() { Path = videoPath, Size = new() { Width = size.width, Height = size.height } });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await disposable.DisposeAsync();
        ExpectRedFrames(videoPath, size);
        await context.CloseAsync();
    }

    [UpstreamTest("SC-040 start should record a page opened in the background")]
    public async Task StartShouldRecordAPageOpenedInTheBackground()
    {
        Info.Fixme(BrowserName == "firefox" && !IsBidi, "Firefox records the selected tab, see https://github.com/microsoft/playwright-browsers/issues/2779");
        var size = (width: 800, height: 800);
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = size.width, Height = size.height } });
        await context.NewPageAsync();
        var page = await context.NewPageAsync(new() { Background = true });
        var videoPath = Info.OutputPath("background-video.webm");
        await page.Screencast.StartAsync(new() { Path = videoPath, Size = new() { Width = size.width, Height = size.height } });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();
        ExpectRedFrames(videoPath, size);
        await context.CloseAsync();
    }

    [UpstreamTest("SC-039 start should record mp4 video in Chromium")]
    public async Task StartShouldRecordMp4VideoInChromium()
    {
        var context = await Browser.NewContextAsync(new(ContextOptions()) { ViewportSize = new() { Width = 1000, Height = 400 } });
        var page = await context.NewPageAsync();
        var videoPath = Info.OutputPath("video.mp4");
        if (BrowserName != "chromium" || IsBidi)
        {
            var error = await Catch(() => page.Screencast.StartAsync(new() { Path = videoPath }));
            Assert.That(error.Message, Does.Contain("Recording mp4 video is not supported in this browser"));
            // The failed start does not block the next one.
            await page.Screencast.StartAsync(new() { Path = Info.OutputPath("video.webm") });
            await page.Screencast.StopAsync();
            await context.CloseAsync();
            return;
        }

        // Frames are delivered together with the mp4 recording.
        var frames = new List<byte[]>();
        await page.Screencast.StartAsync(new()
        {
            Path = videoPath,
            Size = new() { Width = 500, Height = 400 },
            OnFrame = frame =>
            {
                frames.Add(frame.Data);
                return Task.CompletedTask;
            },
        });
        await page.EvaluateAsync("() => document.body.style.backgroundColor = 'red'");
        await EnsureSomeFrames(page);
        await page.Screencast.StopAsync();
        Assert.That(frames.Count, Is.GreaterThan(0));

        var data = File.ReadAllBytes(videoPath);
        Assert.That(System.Text.Encoding.UTF8.GetString(data).Contains("av01"), Is.True);
        var video = await page.EvaluateAsync<System.Text.Json.JsonElement>(@"async base64 => {
    const video = document.createElement('video');
    video.src = 'data:video/mp4;base64,' + base64;
    await new Promise((resolve, reject) => {
      video.onloadedmetadata = resolve;
      video.onerror = () => reject(new Error('Failed to load the video'));
    });
    return { width: video.videoWidth, height: video.videoHeight, duration: video.duration };
  }", Convert.ToBase64String(data));
        Assert.That(video.GetProperty("width").GetInt32(), Is.EqualTo(500));
        Assert.That(video.GetProperty("height").GetInt32(), Is.EqualTo(200));
        Assert.That(video.GetProperty("duration").GetDouble(), Is.GreaterThan(0));

        // The second recording works after the first one is stopped.
        var videoPath2 = Info.OutputPath("video2.mp4");
        await page.Screencast.StartAsync(new() { Path = videoPath2 });
        await page.Screencast.StopAsync();
        Assert.That(System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(videoPath2)).Contains("av01"), Is.True);

        await context.CloseAsync();

        // Page close and context close save a recording that was not stopped. As with WebM,
        // the video stays in artifactsDir, it is not copied to the path.
        var artifactsDir = Info.OutputPath("artifacts");
        var browser2 = await BrowserType.LaunchAsync(new(LaunchOptions()) { ArtifactsDir = artifactsDir });
        var context2 = await browser2.NewContextAsync(ContextOptions());
        var page1 = await context2.NewPageAsync();
        var page2 = await context2.NewPageAsync();
        // Read artifactsDir only when no recording runs. The file of a running recording
        // is open for writing, and it gets the video data before the recording stops.
        IEnumerable<string> savedVideos() => Directory.GetFiles(artifactsDir).Where(f => System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)).Contains("av01"));
        await page1.Screencast.StartAsync(new() { Path = Info.OutputPath("video3.mp4") });
        await page1.CloseAsync();
        Assert.That(savedVideos().Count(), Is.EqualTo(1));
        await page2.Screencast.StartAsync(new() { Path = Info.OutputPath("video4.mp4") });
        await context2.CloseAsync();
        Assert.That(savedVideos().Count(), Is.EqualTo(2));
        await browser2.CloseAsync();
    }

    private sealed record Pixel(int r, int g, int b, int alpha);

    private static bool IsAlmostWhite(Pixel pixel)
    {
        var (r, g, b, alpha) = pixel;
        return r > 185 && g > 185 && b > 185 && alpha == 255;
    }

    private static bool IsAlmostRed(Pixel pixel)
    {
        var (r, g, b, alpha) = pixel;
        return r > 185 && g < 70 && b < 70 && alpha == 255;
    }

    private static Pixel FindPixel(byte[] pixels, Func<Pixel, bool> pixelPredicate)
    {
        for (int i = 0, n = pixels.Length; i < n; i += 4)
        {
            var pixel = new Pixel(
              r: pixels[i],
              g: pixels[i + 1],
              b: pixels[i + 2],
              alpha: pixels[i + 3]);
            if (pixelPredicate(pixel))
            {
                return pixel;
            }
        }
        return null;
    }

    private static void ExpectAll(byte[] pixels, Func<Pixel, bool> pixelPredicate)
    {
        var badPixel = FindPixel(pixels, pixel => !pixelPredicate(pixel));
        if (badPixel == null)
        {
            return;
        }
        var rgba = string.Join(", ", new[] { badPixel.r, badPixel.g, badPixel.b, badPixel.alpha });
        throw new Exception(string.Join("\n", new[]
        {
            $"Expected all pixels to satisfy {pixelPredicate.Method.Name}, found bad pixel ({rgba})",
            $"Actual pixels=[{string.Join(",", pixels)}]",
        }));
    }

    private static void ExpectRedFrames(string videoFile, (int width, int height) size)
    {
        ExpectFrames(videoFile, size, IsAlmostRed);
    }

    private static void ExpectFrames(string videoFile, (int width, int height) size, Func<Pixel, bool> pixelPredicate)
    {
        var videoPlayer = new VideoPlayer(videoFile);
        var duration = videoPlayer.Duration;
        Assert.That(duration, Is.GreaterThan(0));

        Assert.That(videoPlayer.VideoWidth, Is.EqualTo(size.width));
        Assert.That(videoPlayer.VideoHeight, Is.EqualTo(size.height));

        {
            var pixels = videoPlayer.SeekLastFrame().Data;
            ExpectAll(pixels, pixelPredicate);
        }
        {
            var pixels = videoPlayer.SeekLastFrame((x: size.width - 20, y: 10)).Data;
            ExpectAll(pixels, pixelPredicate);
        }
    }

    private static (int width, int height) JpegDimensions(byte[] buffer)
    {
        var i = 2; // skip SOI marker (FF D8)
        while (i < buffer.Length - 8)
        {
            if (buffer[i] != 0xFF)
            {
                break;
            }
            var marker = buffer[i + 1];
            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(i + 2));
            // SOF markers: C0 (baseline), C2 (progressive), C1, C3, C5-C7, C9-CB, CD-CF
            if ((marker >= 0xC0 && marker <= 0xC3) || (marker >= 0xC5 && marker <= 0xC7) ||
                (marker >= 0xC9 && marker <= 0xCB) || (marker >= 0xCD && marker <= 0xCF))
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(i + 5));
                var width = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(i + 7));
                return (width, height);
            }
            i += 2 + segmentLength;
        }
        throw new Exception("Could not parse JPEG dimensions");
    }
}
