/**
 * Copyright 2017 Google Inc. All rights reserved.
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

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.Library;

/// <summary>Port of tests/library/pdf.spec.ts.</summary>
public class PdfTests : UpstreamBrowserTest
{
    [UpstreamTest("PD-001 should be able to save file")]
    public async Task ShouldBeAbleToSaveFile()
    {
        Info.Skip(BrowserName != "chromium" && !IsBidi, "Printing to pdf is currently only supported in chromium and BiDi.");
        var context = await ContextFactory();
        var page = await context.NewPageAsync();
        var outputFile = Info.OutputPath("output.pdf");
        await page.PdfAsync(new() { Path = outputFile, Format = "A4" });
        var pdf = File.ReadAllBytes(outputFile);
        Assert.That(pdf.Length, Is.GreaterThan(0));
        var mediaBox = Regex.Match(Encoding.Latin1.GetString(pdf), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
        Assert.That(mediaBox.Success, Is.True);
        Assert.That(double.Parse(mediaBox.Groups[1].Value, CultureInfo.InvariantCulture), Is.EqualTo(595).Within(5));
        Assert.That(double.Parse(mediaBox.Groups[2].Value, CultureInfo.InvariantCulture), Is.EqualTo(842).Within(5));
    }

    [UpstreamTest("PD-002 should be able to generate outline")]
    public async Task ShouldBeAbleToGenerateOutline()
    {
        Info.Skip(BrowserName != "chromium", "Printing to pdf is currently only supported in chromium.");
        var context = await ContextFactory(new()
        {
            BaseURL = Server.Prefix,
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/headings.html");
        var outputFileNoOutline = Info.OutputPath("outputNoOutline.pdf");
        var outputFileOutline = Info.OutputPath("outputOutline.pdf");
        await page.PdfAsync(new() { Path = outputFileNoOutline });
        await page.PdfAsync(new() { Path = outputFileOutline, Tagged = true, Outline = true });
        Assert.That(File.ReadAllBytes(outputFileOutline).Length, Is.GreaterThan(File.ReadAllBytes(outputFileNoOutline).Length));
    }
}
