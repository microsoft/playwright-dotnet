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

using System.Text;
using Microsoft.Playwright.Tests.Fixtures;
using static Microsoft.Playwright.Tests.Fixtures.Utils;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of <c>locator.drop()</c> that upstream does not have.</summary>
public class PageDropTests : UpstreamPageTest
{
    private const string DropzoneSetup = @"
        <style>#dropzone { width: 300px; height: 200px; border: 2px dashed #888; }</style>
        <div id='dropzone'></div>
        <script>
          window.__dropInfo = null;
          const zone = document.getElementById('dropzone');
          zone.addEventListener('dragenter', e => e.preventDefault());
          zone.addEventListener('dragover', e => e.preventDefault());
          zone.addEventListener('drop', async e => {
            e.preventDefault();
            const files = [];
            for (const file of e.dataTransfer.files)
              files.push({ name: file.name, type: file.type, size: file.size, text: await file.text() });
            const data = {};
            for (const t of e.dataTransfer.types) {
              if (t !== 'Files')
                data[t] = e.dataTransfer.getData(t);
            }
            window.__dropInfo = { files, data };
          });
        </script>";

    [DotNetTest]
    public async Task ShouldThrowWhenFilePathsAreMixedWithFiles()
    {
        await Page.SetContentAsync(DropzoneSetup);
        var exception = await ThrowsAsync<PlaywrightException>(() => Page.Locator("#dropzone").DropAsync(new()
        {
            FilePaths = new[] { Asset("file-to-upload.txt") },
            Files = new[] { new FilePayload { Name = "note.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes("hello") } },
        }));
        Assert.That(exception.Message, Does.Contain("File paths cannot be mixed with buffers"));
    }
}
