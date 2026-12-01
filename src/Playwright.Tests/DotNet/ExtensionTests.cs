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

using System.Text.RegularExpressions;
using Microsoft.Playwright.Impl;
using Microsoft.Playwright.Tests.Fixtures;

namespace Microsoft.Playwright.Tests.DotNet;

/// <summary>Tests of the conversion of a .NET regular expression to its JavaScript source and flags.</summary>
public class ExtensionTests
{
    [DotNetTest]
    public void ShouldSerializeRegexpFlagsCorrectly()
    {
        Assert.That(new Regex("foo", RegexOptions.IgnoreCase).GetSourceAndFlags().Flags, Is.EqualTo("i"));
        Assert.That(new Regex("foo", RegexOptions.Multiline).GetSourceAndFlags().Flags, Is.EqualTo("m"));
        Assert.That(new Regex("foo", RegexOptions.Singleline).GetSourceAndFlags().Flags, Is.EqualTo("s"));
        Assert.That(new Regex("foo", RegexOptions.Compiled).GetSourceAndFlags().Flags, Is.EqualTo(""));
        Assert.That(new Regex("foo", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline).GetSourceAndFlags().Flags, Is.EqualTo("ism"));
        Assert.That(new Regex("foo", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.Compiled).GetSourceAndFlags().Flags, Is.EqualTo("ism"));
        Assert.Throws<ArgumentException>(() => new Regex("foo", RegexOptions.IgnorePatternWhitespace).GetSourceAndFlags());
    }

    [DotNetTest]
    public void ShouldExtractLeadingInlineFlags()
    {
        Assert.That(new Regex("foo").GetSourceAndFlags(), Is.EqualTo(("foo", "")));
        Assert.That(new Regex(@"(?i).+\.css$").GetSourceAndFlags(), Is.EqualTo((".+\\.css$", "i")));
        Assert.That(new Regex("(?im)bar").GetSourceAndFlags(), Is.EqualTo(("bar", "im")));
        Assert.That(new Regex("(?ims)bar").GetSourceAndFlags(), Is.EqualTo(("bar", "ism")));

        // Constructor flags merge with inline flags.
        Assert.That(new Regex("(?i)bar", RegexOptions.Multiline).GetSourceAndFlags(), Is.EqualTo(("bar", "im")));

        // Disable form: (?-i) clears the constructor flag.
        Assert.That(new Regex("(?-i)bar", RegexOptions.IgnoreCase).GetSourceAndFlags(), Is.EqualTo(("bar", "")));
        Assert.That(new Regex("(?i-m)bar", RegexOptions.Multiline).GetSourceAndFlags(), Is.EqualTo(("bar", "i")));

        // Only the leading group is stripped; later groups stay in the source.
        Assert.That(new Regex("(?i)foo(?m)bar").GetSourceAndFlags(), Is.EqualTo(("foo(?m)bar", "i")));

        // Non-modifier groups (e.g., non-capturing) are not touched.
        Assert.That(new Regex("(?:foo)").GetSourceAndFlags(), Is.EqualTo(("(?:foo)", "")));

        // Unsupported inline flags throw.
        Assert.Throws<ArgumentException>(() => new Regex("(?n)foo").GetSourceAndFlags());
        Assert.Throws<ArgumentException>(() => new Regex("(?x)foo").GetSourceAndFlags());
    }
}
